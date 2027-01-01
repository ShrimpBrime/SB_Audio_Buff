// Exercise the actual embedded receiver JS with two independent simulated
// clocks, output delays, network jitter, stalls and a shared timed PCM stream.
// This is scheduling simulation, not an acoustic/physical device measurement.
const fs=require('fs'),vm=require('vm'),assert=require('assert');
const html=fs.readFileSync(require('path').join(__dirname,'../Source/PhoneReceiver.html'),'utf8');
const script=html.match(/<script>([\s\S]*?)<\/script>/)[1];
const rate=48000, blockFrames=rate/50, blockBytes=blockFrames*4;
let world=1000000;
const base=world;
const head=Buffer.alloc(4);head.writeUInt32LE(rate);
function pcm(id){const b=Buffer.alloc(blockBytes);for(let i=0;i<b.length;i+=4){b.writeInt16LE(id,i);b.writeInt16LE(-id,i+2);}return b;}
function timed(id,stamp){const t=Buffer.alloc(8);t.writeDoubleLE(stamp);return Buffer.concat([t,pcm(id)]);}
function device({origin,drift,delay,reported,rtts}){
  const nodes={};
  for(const m of html.matchAll(/id="([^"]+)"/g))nodes[m[1]]={
    value:'0',textContent:'',hidden:false,classList:{toggle(){}},addEventListener(name,fn){this[name]=fn;}
  };
  nodes.buffer.value='sync';
  const offset=origin, scale=1+drift, scheduled=new Map(), sources=[];
  let probes=0, refuse=false, abortWait=null;
  const audio={
    get currentTime(){return 2+(world-base)*scale/1000;},
    state:'running',baseLatency:.010,outputLatency:delay-.010,
    createBuffer(c,n,r){const arrays=Array.from({length:c},()=>new Float32Array(n));return {n,r,getChannelData:i=>arrays[i]};},
    createBufferSource(){
      const source={playbackRate:{value:1},connect(){},disconnect(){},stop(){this.stopped=true;},start(when){
        assert(when>=audio.currentTime+.003,'source scheduled in past');
        assert(this.playbackRate.value>=.9925&&this.playbackRate.value<=1.0075);
        this.when=when;this.end=when+this.buffer.n/rate/this.playbackRate.value;
        if(sources.length&&sources[sources.length-1].end>=audio.currentTime&&!sources[sources.length-1].stopped)
          assert(when>=sources[sources.length-1].end-1e-7,'overlapping scheduled buffers');
        sources.push(this);
        for(let i=0;i<this.buffer.n;i+=blockFrames){
          const id=Math.round(this.buffer.getChannelData(0)[i]*32768);
          const outputAt=base+1000*(when+delay-2+i/rate/this.playbackRate.value)/scale;
          scheduled.set(id,outputAt);
        }
      }};
      return source;
    }
  };
  if(reported)audio.getOutputTimestamp=()=>({contextTime:audio.currentTime-delay,performanceTime:world-offset});
  const ctx=vm.createContext({console,Uint8Array,DataView,AbortController,setInterval:()=>1,clearInterval(){},setTimeout,clearTimeout,
    performance:{now:()=>world-offset},window:{addEventListener(){}},document:{getElementById:id=>nodes[id]},
    fetch:async (path,opts)=>{
      assert.equal(path,'clock');assert.equal(opts.headers['X-SBAB-Receiver'],'a'.repeat(32));
      const rtt=rtts[probes++%rtts.length];
      const time=world+rtt/2;
      if(abortWait)await abortWait;
      world+=rtt;
      if(refuse)return {ok:false};
      return {ok:true,text:async()=>time.toFixed(3)};
    },audio});
  vm.runInContext(script,ctx);
  function ev(s){return vm.runInContext(s,ctx);}
  ev("run={ctx:audio,receiverToken:'a'.repeat(32),timed:true,rate:48000,blockDuration:.02,queue:[],sources:new Set(),gain:{},next:0,started:false,dropped:0,underruns:0}");
  const parser=ev('new PcmReader(()=>{},(b,t)=>enqueue(run,b,t),true)');
  parser.push(head);
  return {nodes,ctx,ev,parser,scheduled,sources,audio,get probes(){return probes;},set refuse(v){refuse=v;},set abortWait(v){abortWait=v;},
    pump(){for(const s of sources)if(!s.finished&&s.end<audio.currentTime){s.finished=true;s.onended();}ev('pump(run)');},
    push(blocks){parser.push(Buffer.concat(blocks));}};
}
(async()=>{
  const A=device({origin:700000,drift:.00035,delay:.035,reported:true,rtts:[60,12,9,30,15]});
  const B=device({origin:950000,drift:-.00038,delay:.095,reported:false,rtts:[35,17,15,24,50]});
  // 5 probes and best-RTT clock estimate, not the browser's wall clock.
  await A.ev('syncClock(run)');await B.ev('syncClock(run)');
  assert.equal(A.probes,5);assert.equal(B.probes,5);
  assert.equal(A.ev('run.clockOffset'),700000);assert.equal(B.ev('run.clockOffset'),950000);
  assert.equal(A.ev('run.clockRtt'),9);assert.equal(B.ev('run.clockRtt'),15);
  // Keep automatic clock refresh in a separate test to avoid mutating the
  // shared simulation time during a synchronous pump. PCM runs 100 seconds.
  A.ev('run.clockNext=Infinity');B.ev('run.clockNext=Infinity');
  const start=world+100;
  const pendingA=[], pendingB=[];
  let id=1, skipped=0;
  for(let step=0;step<10000;step++){
    world=start+step*10;
    if(step%2===0){
      // Simulate an idle/restart capture gap using timestamps, no invented
      // blocks. All receivers see the same gap.
      if(step>=3800&&step<3820){skipped++;}else{
        const stamp=world, item=timed(id++,stamp);
        const jitterA=8+(step*13%95), jitterB=25+(step*17%155);
        pendingA.push({due:stamp+jitterA,item});
        // One receiver has a genuine network stall of ~1 s.
        pendingB.push({due:Math.max(stamp+jitterB,step>=6000&&step<6100?start+6100*10:0),item});
      }
    }
    for(const [D,pending] of [[A,pendingA],[B,pendingB]]){
      const ready=[];
      // Model TCP order, including burst delivery on recovery.
      while(pending.length&&pending[0].due<=world)ready.push(pending.shift().item);
      if(ready.length)D.push(ready);
      D.pump();
    }
  }
  assert(skipped>0);
  assert(A.scheduled.size>4800 && B.scheduled.size>4700);
  assert(A.ev('run.dropped')===0,'healthy receiver loses no blocks');
  assert(B.ev('run.dropped')>0,'expired stalled packets are discarded');
  assert(A.ev('run.queue.length')<100 && B.ev('run.queue.length')<100);
  const differences=[];
  for(const [sample,t] of A.scheduled){
    if(B.scheduled.has(sample))differences.push(Math.abs(t-B.scheduled.get(sample)));
  }
  differences.sort((a,b)=>a-b);
  const p99=differences[Math.floor(differences.length*.99)];
  const maximum=differences[differences.length-1];
  assert(p99<12,'shared output p99 drift '+p99);
  assert(maximum<22,'worst modeled shared output skew '+maximum);
  assert(A.nodes.syncInfo.textContent.includes('output clock'));
  assert(B.nodes.syncInfo.textContent.includes('estimated output timing'));
  assert(Math.abs(A.scheduled.get(id-40)-B.scheduled.get(id-40))<12,'recovered alignment');
  // One periodic probe batch is 3 requests. Bad probes keep a previously
  // usable offset, and retry at a bounded interval.
  await A.ev('syncClock(run)');assert.equal(A.probes,8);
  const prior=A.ev('run.clockOffset');A.refuse=true;await A.ev('syncClock(run)');
  assert.equal(A.ev('run.clockOffset'),prior);assert(A.ev('run.clockNext')>A.ev('performance.now()'));
  // A fresh receiver must back off when the clock is unavailable.
  B.ev('run.clockOffset=null');B.refuse=true;await B.ev('syncClock(run)');
  assert(B.ev('run.clockOffset')===null && B.ev('run.clockNext')>B.ev('performance.now()'));
  // Fragmented timestamp framing, manual trim and stale asynchronous sample.
  const PcmReader=A.ev('PcmReader');const timestamps=[],sizes=[];
  const reader=new PcmReader(()=>{},(b,t)=>{timestamps.push(t);sizes.push(b.length);},true);
  const packet=Buffer.concat([head,timed(123,12345.125),timed(124,12365.125)]);
  for(let i=0;i<packet.length;i+=13)reader.push(packet.subarray(i,i+13));
  assert.deepEqual(timestamps,[12345.125,12365.125]);assert.deepEqual(sizes,[blockBytes,blockBytes]);
  const invalid=Buffer.from(timed(123,NaN));assert.throws(()=>reader.push(invalid),/Invalid shared/);
  const before=A.ev("syncDesired(run,{timeMs:performance.now()+run.clockOffset},syncMapping(run))");
  A.nodes.syncTrim.value='50';A.nodes.syncTrim.input();A.nodes.syncTrim.change();
  const after=A.ev("syncDesired(run,{timeMs:performance.now()+run.clockOffset},syncMapping(run))");
  assert(Math.abs(after-before-.05)<1e-8);
  let release;A.abortWait=new Promise(r=>release=r);A.refuse=false;
  const stale=A.ev('syncClock(run)');A.nodes.buffer.value='0.30';A.nodes.buffer.change();release();await stale;
  assert(A.ev('run.clockOffset')===null && A.nodes.syncOptions.hidden);
  console.log('PASS: timed framing, initial/periodic clock samples, 100s two-device drift/jitter, shared gap, isolated 1s stall/recovery, bounded correction, manual trim, failed/stale probes. Modeled skew p99 '+p99.toFixed(2)+' ms, max '+maximum.toFixed(2)+' ms (not acoustic measurement).');
})().catch(e=>{console.error(e);process.exitCode=1;});
