// Node test for the embedded JS; DOM, network, timers and Web Audio are mocked.
const fs=require('fs'),vm=require('vm'),assert=require('assert');
const html=fs.readFileSync(require('path').join(__dirname,'../Source/PhoneReceiver.html'),'utf8');
const nodes={};
for(const id of ['syncOptions','syncTrim','syncTrimValue','syncInfo','receiverRole','status','dot','play','format','levels','peakL','peakR','stats','networkQuality','volume','buffer','latency','latencyResult'])nodes[id]={
  textContent:'',value:id==='volume'?'100':id==='syncTrim'?'0':'0.30',classList:{toggle(){}},
  addEventListener(name,fn){this[name]=fn;}
};
let lastContext,buffers=[],sources=[],pendingRead;
let fakeNow=0,probes=0,reportPath=null,refuseProbe=false;
const rtts=[12,8,20,10,9];
class MockAudio{
  constructor(){this.state='running';this.currentTime=1;this.baseLatency=.010;this.outputLatency=.040;this.destination={};lastContext=this;}
  resume(){return Promise.resolve();}
  close(){this.state='closed';return Promise.resolve();}
  createGain(){return {gain:{value:0},connect(){}};}
  createBuffer(c,n,rate){const a=Array.from({length:c},()=>new Float32Array(n));const b={n,rate,getChannelData:i=>a[i]};buffers.push(b);return b;}
  createBufferSource(){const s={playbackRate:{value:1},connect(){},disconnect(){},start(t){this.t=t;},stop(){this.stopped=true;}};sources.push(s);return s;}
}
const context=vm.createContext({console,Uint8Array,DataView,AbortController,setInterval:()=>1,clearInterval:()=>{},setTimeout,clearTimeout,performance:{now:()=>fakeNow},
window:{AudioContext:MockAudio,addEventListener(){}},document:{getElementById:id=>nodes[id]},
fetch:async(path,opts)=>{
  if(path==='latency'){
    assert.equal(opts.headers['X-SBAB-Receiver'],'a'.repeat(32));
    if(refuseProbe)return {ok:false};
    fakeNow+=rtts[probes++%rtts.length];
    return {ok:true,text:async()=>'42'};
  }
  if(path.startsWith('latency/report/')){assert.equal(opts.headers['X-SBAB-Receiver'],'a'.repeat(32));reportPath=path;return {ok:true,text:async()=>'Recorded'};}
  assert.equal(path,'audio');
  return {ok:true,headers:{get:k=>k==='X-SBAB-Receiver'?'a'.repeat(32):k==='X-SBAB-Timing'?'1':'controller'},body:{getReader:()=>({read:()=>new Promise(resolve=>pendingRead=resolve)})}};
}});
vm.runInContext(html.match(/<script>([\s\S]*?)<\/script>/)[1],context);
const evaluate=source=>vm.runInContext(source,context);
const PcmReader=evaluate('PcmReader'),rate=48000,size=rate/50*4;
const head=Buffer.alloc(4);head.writeUInt32LE(rate);
const block=Buffer.alloc(size);for(let i=0;i<size;i+=4){block.writeInt16LE(16384,i);block.writeInt16LE(-16384,i+2);}
const rawPacket=n=>Buffer.concat(Array(n).fill(block));
const payload=Buffer.concat([head,rawPacket(3)]);
let stamp=10000;const timedBlock=b=>{const t=Buffer.alloc(8);t.writeDoubleLE(stamp);stamp+=20;return Buffer.concat([t,b]);};
const packet=n=>Buffer.concat(Array.from({length:n},()=>timedBlock(block)));
let rates=[],data=[];
const p=new PcmReader(r=>rates.push(r),b=>data.push(Buffer.from(b)));
for(let i=0;i<payload.length;){const n=(i%71)+1;p.push(payload.subarray(i,i+n));i+=n;}
assert.deepEqual(rates,[rate]);assert.equal(data.length,3);assert(data.every(b=>b.equals(block)));assert.equal(p.pending.length,0);
let n=0;new PcmReader(()=>{},()=>n++).push(Buffer.concat([head,rawPacket(30)]));assert.equal(n,30,'parser must not discard bursts');
assert.throws(()=>new PcmReader(()=>{},()=>{}).push(Buffer.from([0,0,0,0])),/Unsupported/);
const tick=()=>new Promise(r=>setImmediate(r));
async function feed(value){pendingRead({value,done:false});await tick();}
function advance(t){lastContext.currentTime=t;evaluate('pump(run)');}
function checkContiguous(){
  for(let i=1;i<sources.length;i++)assert(Math.abs(sources[i].t-(sources[i-1].t+sources[i-1].buffer.n/rate))<1e-8,'playback timeline must remain contiguous');
}
(async()=>{
  await evaluate('testLatency()');assert.equal(probes,0);
  assert(nodes.latencyResult.textContent.includes('Start listening'));
  let task=evaluate('start()');await tick();
  assert(nodes.receiverRole.textContent.includes('Controller'));
  await feed(Buffer.concat([head,packet(3)]));
  assert.equal(buffers.length,0,'do not start until buffer fills');
  await feed(packet(12));assert.equal(nodes.status.textContent,'Connected · playing PC audio');
  assert.equal(buffers[0].rate,rate);assert.equal(buffers[0].n,3840);
  assert.equal(buffers[0].getChannelData(0)[0],0.5);assert.equal(buffers[0].getChannelData(1)[0],-0.5);
  assert(Math.abs(sources[0].t-1.025)<1e-6);
  assert.equal(nodes.levels.textContent,'Received L -6 dBFS  ·  R -6 dBFS');
  const expectedQueue=Math.round(evaluate('buffered(run)')*1000), initialSources=sources.length;
  await evaluate('testLatency()');
  assert.equal(probes,5);
  assert.equal(reportPath,'latency/report/42/8/10/20/'+expectedQueue+'/10/40');
  assert(nodes.latencyResult.textContent.includes('HTTP RTT 10 ms'));
  assert.equal(sources.length,initialSources);assert(!nodes.latency.disabled);
  delete lastContext.outputLatency;
  await evaluate('testLatency()');assert(reportPath.endsWith('/10/-1'));assert.equal(probes,10);
  refuseProbe=true;
  await evaluate('testLatency()');assert(nodes.latencyResult.textContent.includes('unavailable'));assert(!nodes.latency.disabled);
  refuseProbe=false;
  // 60 s simulated network bursts, including repeated 180 ms gaps.
  let outstanding=0;
  for(let i=1;i<=3000;i++){
    advance(1+i*.02);outstanding++;
    if(i%100>=20&&i%100<28)continue;
    if(i%3===0||i%100===28){await feed(packet(outstanding));outstanding=0;}
  }
  assert.equal(evaluate('run.underruns'),0);assert.equal(evaluate('run.dropped'),0);
  assert(sources.every(s=>!s.stopped),'bursts must never cancel scheduled audio');
  checkContiguous();
  // Genuine starvation re-enters buffering and restarts only after the selected target.
  advance(62);assert.equal(evaluate('run.underruns'),1);
  assert(nodes.status.textContent.includes('Rebuffering'));
  await feed(packet(7));assert.equal(evaluate('run.started'),false);
  await feed(packet(8));assert.equal(evaluate('run.started'),true);
  assert(Math.abs(sources[sources.length-1].t-62.245)<.081);
  // A pathological burst is bounded, counted and does not cancel playback.
  await feed(packet(150));assert(evaluate('run.dropped')>=50);assert(evaluate('run.queue.length')<=100);
  // Manual buffer changes intentionally rebuffer.
  nodes.buffer.value='0.60';nodes.buffer.change();assert.equal(evaluate('run.started'),false);
  await feed(packet(29));assert.equal(evaluate('run.started'),false);
  await feed(packet(1));assert.equal(evaluate('run.started'),true);
  evaluate('stop()');pendingRead({done:true});await task;
  assert.equal(lastContext.state,'closed');assert.equal(nodes.status.textContent,'Stopped');assert.equal(nodes.levels.textContent,'');
  task=evaluate('start()');await tick();
  const leftOnly=Buffer.from(block);for(let i=0;i<size;i+=4)leftOnly.writeInt16LE(0,i+2);
  await feed(Buffer.concat([head,...Array.from({length:30},()=>timedBlock(leftOnly))]));
  assert.equal(nodes.levels.textContent,'Received L -6 dBFS  ·  R −∞ dBFS');
  assert.equal(evaluate('run.started'),true);pendingRead({done:true});await task;
  assert(nodes.status.textContent.includes('PC stream ended'));
  console.log('PASS: fragmented PCM, stereo decoding, burst preservation, 60s jitter simulation, continuous scheduling, rebuffer, bounded overflow, buffer changes, stop/reconnect/EOF, received stereo peak readouts, five RTT samples, median/min/max report, unknown output delay, failed probe and unchanged scheduler.');
})().catch(e=>{console.error(e);process.exitCode=1;});
