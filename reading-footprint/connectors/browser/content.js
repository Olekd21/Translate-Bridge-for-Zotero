(() => {
  if (location.hostname === '127.0.0.1' || location.hostname === 'localhost') return;
  const version=chrome.runtime.getManifest().version;
  if(globalThis.__readingFootprint?.version===version)return;
  globalThis.__readingFootprint?.dispose();
  let lastActivity=Date.now(),timer;
  const listeners=[];
  function on(target,event,handler){target.addEventListener(event,handler,{passive:true,capture:true});listeners.push(()=>target.removeEventListener(event,handler,true));}
  function dispose(){clearInterval(timer);listeners.forEach(remove=>remove());try{chrome.runtime.onMessage.removeListener(inspect);}catch{}delete globalThis.__readingFootprint;}
  function metadata(){const result=ReadingRecognizer.extract();return {...result,url:location.href,contentVersion:version,panelOpen:document.querySelector("#paper-bridge-panel")?.dataset.open==="true",focused:document.visibilityState==='visible'&&document.hasFocus(),active:result.eligible&&document.visibilityState==='visible'&&document.hasFocus(),activityAge:(Date.now()-lastActivity)/1000};}
  function inspect(message,sender,respond){if(message.type==='inspect-page')respond(metadata());}
  function pulse(){try{if(!chrome.runtime.id){dispose();return;}chrome.runtime.sendMessage({type:'page',data:metadata()}).catch(()=>{if(!chrome.runtime.id)dispose();});}catch{dispose();}}
  for(const event of ['wheel','pointerdown','keydown','touchstart'])on(window,event,e=>{if(e.isTrusted)lastActivity=Date.now();});
  on(window,'focus',()=>{lastActivity=Date.now();pulse();});on(window,'blur',pulse);on(document,'visibilitychange',pulse);
  chrome.runtime.onMessage.addListener(inspect);
  globalThis.__readingFootprint={version,dispose};
  pulse();timer=setInterval(()=>{if(!document.hidden)pulse();},2000);
})();
