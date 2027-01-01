// Actual embedded remote JS, mock DOM/HTTP only; no real audio/PC commands.
const fs=require('fs'),vm=require('vm'),assert=require('assert'),path=require('path');
const html=fs.readFileSync(path.join(__dirname,'../Source/PhoneReceiver.html'),'utf8');
const scripts=[...html.matchAll(/<script>([\s\S]*?)<\/script>/g)].map(x=>x[1]);
assert.equal(scripts.length,2);
const nodes={};
class Option {constructor(text,value){this.text=text;this.value=value;this.disabled=false;}}
for(const m of html.matchAll(/id="([^"]+)"/g)){
  nodes[m[1]]={value:'',textContent:'',disabled:false,open:false,options:[],
    addEventListener(k,fn){this[k]=fn;},replaceChildren(){this.options=[];this.value='';},
    add(option){this.options.push(option);}};
}
nodes.remoteEffect.options=Array.from({length:8},(_,i)=>new Option('Effect '+i,String(i)));
let enabled=false,stopped=false,confirmStop=false,requested=[],intervals=new Map(),seq=0;
let state={pcReady:true,eqAvailable:true,eqTarget:'<speaker>',activePreset:'Flat',bypass:false,directEq:true,
  effectMode:0,effectAmount:15,effectMask:255,sleepMinutes:0,sleepRemaining:0,
  receiver:true,limiter:true,reduction:2.5,masterVolume:43,muted:false,masterOutput:'Default',masterError:'',
  morePresets:0,presets:[{key:'b0',name:'Flat'},{key:'b1',name:'Music'},{key:'cQQ==',name:'<img onerror=alert(1)>'}]};
let holdState=null, failNext=false, role='controller';
const roleHeaders={get:()=>role};
const ctx=vm.createContext({console,AbortController,Option,$:id=>nodes[id],run:null,showRole:(response,r)=>{r.role=response.headers.get('X-SBAB-Role');},stop:()=>{stopped=true;},
  setTimeout:(fn,ms)=>ms===3500?1001:setTimeout(fn,0),clearTimeout:id=>{if(id!==1001)clearTimeout(id);},
  setInterval:(fn,ms)=>{assert.equal(ms,2500);intervals.set(++seq,fn);return seq;},clearInterval:id=>intervals.delete(id),
  document:{hidden:false,addEventListener(){}},window:{confirm:()=>confirmStop,addEventListener(){}},
  fetch:async(url,opts)=>{
    assert.equal(url,'remote');assert.equal(opts.method,'POST');assert.equal(opts.mode,'same-origin');
    assert.equal(opts.redirect,'error');assert.equal(opts.credentials,'omit');assert.equal(opts.referrerPolicy,'same-origin');
    assert.equal(opts.headers['X-SBAB-Remote'],'1');assert.equal(opts.headers['X-SBAB-Receiver'],'a'.repeat(32));assert.equal(opts.headers['Content-Type'],'text/plain');
    requested.push(opts.body);
    if(role==='listener')return {headers:roleHeaders,ok:false,status:403,text:async()=>'Listening only'};
    if(!enabled)return {headers:roleHeaders,ok:false,status:403,text:async()=>'Enable remote control on the PC'};
    if(failNext){failNext=false;return {headers:roleHeaders,ok:false,status:409,text:async()=>'PC busy'};}
    if(opts.body==='state'){
      if(holdState)await holdState;
      return {headers:roleHeaders,ok:true,json:async()=>JSON.parse(JSON.stringify(state))};
    }
    const [kind,a,b]=opts.body.split(' ');
    if(kind==='volume')state.masterVolume=Number(a);
    if(kind==='mute')state.muted=a==='1';
    if(kind==='preset')state.activePreset=state.presets.find(p=>p.key===a).name;
    if(kind==='bypass')state.bypass=a==='1';
    if(kind==='effect'){state.effectMode=Number(a);state.effectAmount=Number(b);}
    if(kind==='sleep'){state.sleepMinutes=Number(a);state.sleepRemaining=Number(a)*60;}
    return {headers:roleHeaders,ok:true,text:async()=>'Accepted '+opts.body};
  }});
vm.runInContext(scripts[1],ctx);
const run=s=>vm.runInContext(s,ctx);
const tick=()=>new Promise(resolve=>setTimeout(resolve,15));
async function action(command){await run('remoteAction('+JSON.stringify(command)+')');await tick();assert(requested.includes(command));}
(async()=>{
  await run('refreshRemote()');assert.equal(requested.length,0);
  nodes.remotePanel.open=true;await run('refreshRemote()');
  assert.equal(requested.length,0);assert(nodes.remoteControls.disabled);
  ctx.run={receiverToken:'a'.repeat(32)};await run('refreshRemote()');
  assert(nodes.remoteControls.disabled);assert(nodes.remoteStatus.textContent.includes('Enable remote'));
  enabled=true;role='listener';await run('refreshRemote()');assert(nodes.remoteControls.disabled);
  const listenerCount=requested.length;await run('remoteAction("stop")');assert.equal(requested.length,listenerCount);
  role='controller';await run('refreshRemote()');
  assert(!nodes.remoteControls.disabled);assert.equal(nodes.remoteVolume.value,'43');
  assert(nodes.remoteLimiter.textContent.includes('2.5 dB'));assert.equal(nodes.remotePreset.options[3].text,'<img onerror=alert(1)>');
  await action('previous');await action('playpause');await action('next');
  await action('volume 62');assert.equal(state.masterVolume,62);assert.equal(nodes.remoteVolume.value,'62');
  await action('mute 1');assert.equal(nodes.remoteMute.textContent,'Unmute PC');
  await action('preset b1');assert.equal(state.activePreset,'Music');
  await action('bypass 1');assert.equal(nodes.remoteBypass.textContent,'Enable EQ');
  nodes.remoteEffect.value='4';nodes.remoteEffect.change();nodes.remoteAmount.value='55';nodes.remoteAmount.input();
  await run('refreshRemote()');assert.equal(nodes.remoteEffect.value,'4');assert.equal(nodes.remoteAmount.value,'55');
  await action('effect 4 55');assert.equal(state.effectMode,4);
  await action('sleep 15');assert(nodes.remoteCountdown.textContent.includes('15m'));
  state.eqAvailable=false;state.masterVolume=null;await run('refreshRemote()');
  assert(nodes.remoteBypass.disabled&&nodes.remoteVolume.disabled&&!nodes.remotePlay.disabled);
  state.eqAvailable=true;state.masterVolume=62;await run('refreshRemote()');
  failNext=true;await run('remoteAction("next")');assert(nodes.remoteResult.textContent.includes('PC busy'));
  await tick();enabled=false;await run('refreshRemote()');assert(nodes.remoteControls.disabled);
  const before=requested.length;await run('remoteAction("volume 100")');assert.equal(requested.length,before);
  enabled=true;await run('refreshRemote()');
  let release;holdState=new Promise(r=>release=r);
  const poll=run('refreshRemote()');const tap=run('remoteAction("playpause")');
  release();holdState=null;await poll;await tap;await tick();
  assert.equal(nodes.remoteResult.textContent,'Accepted playpause');
  // A state request for a retired receiver must not authorize a replacement.
  let releaseOld;holdState=new Promise(r=>releaseOld=r);
  const stalePoll=run('refreshRemote()');
  ctx.run={receiverToken:'a'.repeat(32)};
  run('remoteReceiverChanged()');
  releaseOld();holdState=null;await stalePoll;
  assert(nodes.remoteControls.disabled);
  await run('refreshRemote()');assert(!nodes.remoteControls.disabled);
  nodes.remotePanel.open=false;run('remoteToggle()');await tick();const closed=requested.length;
  await run('refreshRemote()');assert.equal(requested.length,closed);
  nodes.remotePanel.open=true;run('remoteToggle()');await tick();assert.equal(intervals.size,1);
  const prior=requested.length;nodes.remoteStop.click();await tick();assert.equal(requested.length,prior);
  confirmStop=true;nodes.remoteStop.click();await tick();assert(stopped);assert(nodes.remoteControls.disabled);
  nodes.remotePanel.open=false;run('remoteToggle()');assert.equal(intervals.size,0);
  console.log('PASS: actual remote JS, opt-in, all eight control groups, readback, effect edits, busy/revoke, single-flight, follower denial, promotion, stale response rejection, no closed polling, stop confirmation.');
})().catch(e=>{console.error(e);process.exitCode=1;});
