// Execute the actual embedded receiver script with deterministic browser/network mocks.
const assert=require('assert'),fs=require('fs'),vm=require('vm'),path=require('path');
const html=fs.readFileSync(path.join(__dirname,'../Source/PhoneReceiver.html'),'utf8');
const script=html.match(/<script>([\s\S]*?)<\/script>/)[1];
const tick=()=>new Promise(r=>setImmediate(r));
function harness(initial){
  const nodes={},storage=new Map(initial?[['sbab-phone-preferences-v1',initial]]:[]);
  for(const [,id] of html.matchAll(/\bid="([^"]+)"/g))nodes[id]={textContent:'',value:id==='volume'?'100':id==='syncTrim'?'0':'0.30',classList:{toggle(){}},addEventListener(n,fn){this[n]=fn;}};
  let clock=0,serial=0,cryptoCount=0,contexts=0,health={raw:'20/0/0',rtt:15,role:'controller'};
  const timers=new Map(),intervals=new Map(),requests=[],responses=[];
  function later(fn,ms){let id=++serial;timers.set(id,{fn,ms});return id;}
  function cancel(id){timers.delete(id);}
  class Audio{
    constructor(){contexts++;this.currentTime=0;this.state='running';this.destination={};}
    resume(){return Promise.resolve();}
    close(){this.state='closed';return Promise.resolve();}
    createGain(){return {gain:{value:0},connect(){}};}
  }
  function stream(token,role='controller'){
    let pending,abort;
    return {response:{ok:true,headers:{get:k=>k==='X-SBAB-Receiver'?token:k==='X-SBAB-Role'?role:null},
      body:{getReader:()=>({read:()=>new Promise((res,rej)=>{pending=res;
        if(abort.aborted)rej(new Error('aborted'));else abort.addEventListener('abort',()=>rej(new Error('aborted')),{once:true});})})}},
      bind(signal){abort=signal;}, end(){pending({done:true});}, data(value){pending({done:false,value});}};
  }
  const ctx=vm.createContext({console,Uint8Array,DataView,AbortController,
    crypto:{getRandomValues(a){a.fill(++cryptoCount);return a;}},
    localStorage:{getItem:k=>storage.get(k)||null,setItem:(k,v)=>storage.set(k,v)},
    setTimeout:later,clearTimeout:cancel,setInterval(fn){let id=++serial;intervals.set(id,fn);return id;},clearInterval:id=>intervals.delete(id),
    performance:{now:()=>clock},window:{AudioContext:Audio,addEventListener(){}},document:{getElementById:id=>nodes[id]},
    fetch:async(p,o)=>{
      if(p==='health'){requests.push({path:p,headers:o.headers});clock+=health.rtt;return {ok:true,headers:{get:()=>health.role},text:async()=>health.raw};}
      assert.equal(p,'audio'); requests.push({path:p,headers:o.headers}); const next=responses.shift();
      if(!next)throw Error('offline');
      if(next.response){next.bind(o.signal);return next.response;}
      return {ok:false,status:next,text:async()=>next===410?'Disconnected by the PC. Tap Start listening to join again.':'Unavailable'};
    }
  });
  vm.runInContext(script,ctx);
  const run=s=>vm.runInContext(s,ctx);
  return {nodes,storage,requests,responses,health,run,stream,contexts:()=>contexts,
    async delay(ms){let match=[...timers].find(([,t])=>t.ms===ms);assert(match,'expected retry '+ms);timers.delete(match[0]);clock+=ms;match[1].fn();await tick();},
    advance(ms){clock+=ms;for(const fn of intervals.values())fn();},timerCount:()=>timers.size,intervalCount:()=>intervals.size};
}
(async()=>{
  const h=harness(JSON.stringify({volume:45,buffer:'sync',trim:-30,receiverToken:'not saved'}));
  assert.equal(h.nodes.volume.value,'45');assert.equal(h.nodes.buffer.value,'sync');assert.equal(h.nodes.syncTrim.value,'-30');
  h.nodes.volume.value='68';h.nodes.volume.change();
  assert.deepEqual(JSON.parse(h.storage.get('sbab-phone-preferences-v1')),{volume:68,buffer:'sync',trim:-30});
  const a=h.stream('a'.repeat(32)),b=h.stream('b'.repeat(32),'listener');h.responses.push(a,b,410);
  const start=h.run('start()');await tick();
  const intent=h.requests[0].headers['X-SBAB-Intent'];assert(/^[a-f0-9]{32}$/.test(intent));
  assert.equal(h.run('run.receiverToken'),'a'.repeat(32));
  a.end();await tick();assert(h.nodes.status.textContent.includes('reconnecting 1/5'));
  assert.equal(h.intervalCount(),0);
  await h.delay(1000);assert.equal(h.contexts(),1);assert.equal(h.run('run.receiverToken'),'b'.repeat(32));
  assert.equal(h.run('run.role'),'listener');assert.equal(h.requests[1].headers['X-SBAB-Intent'],intent);
  await h.run('probeHealth(run)');assert(h.nodes.networkQuality.textContent.includes('Good'));
  assert.equal(h.requests[2].headers['X-SBAB-Receiver'],'b'.repeat(32));
  h.health.rtt=100;h.health.role='controller';await h.run('probeHealth(run)');assert(h.nodes.networkQuality.textContent.includes('Fair'));
  assert.equal(h.run('run.role'),'controller');
  h.health.raw='20/1/0';h.health.rtt=15;await h.run('probeHealth(run)');assert(h.nodes.networkQuality.textContent.includes('Poor'));
  h.health.raw='invalid';await h.run('probeHealth(run)');assert(h.nodes.networkQuality.textContent.includes('unavailable'));
  b.end();await tick();await h.delay(2000);await start;
  assert(h.nodes.status.textContent.includes('Disconnected by the PC'));assert.equal(h.run('run'),null);
  assert.equal(h.timerCount(),0);assert.equal(h.intervalCount(),0);
  const c=h.stream('c'.repeat(32));h.responses.push(c);const manual=h.run('start()');await tick();
  assert.notEqual(h.requests.filter(r=>r.path==='audio').at(-1).headers['X-SBAB-Intent'],intent);
  c.end();await tick();h.run('stop()');await manual;assert.equal(h.nodes.status.textContent,'Stopped');assert.equal(h.timerCount(),0);
  const x=harness(JSON.stringify({volume:-1,buffer:'invalid',trim:151}));assert.equal(x.nodes.volume.value,'100');assert.equal(x.nodes.buffer.value,'0.30');assert.equal(x.nodes.syncTrim.value,'0');
  const fail=x.run('start()');await tick();
  for(const ms of [1000,2000,4000,8000,12000])await x.delay(ms);
  await fail;assert.equal(x.requests.length,6);assert.equal(x.run('run'),null);assert.equal(x.timerCount(),0);
  const y=harness('not JSON');const d=y.stream('d'.repeat(32));y.responses.push(d,410);
  const stalled=y.run('start()');await tick();y.advance(8100);await tick();
  assert(y.nodes.status.textContent.includes('reconnecting'));await y.delay(1000);await stalled;
  const z=harness();z.responses.push(409);await z.run('start()');assert.equal(z.requests.length,1);assert.equal(z.timerCount(),0);
  console.log('PASS: validated receiver preferences, same intent/fresh token and audio context during retry, health thresholds/role, PC kick terminal, manual stop cancels backoff, six attempt cap, stalled stream watchdog, initial full-slot rejection.');
})().catch(e=>{console.error(e);process.exitCode=1;});
