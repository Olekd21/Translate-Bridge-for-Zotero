import {engine} from './engine-client.js';
let pumping=false,next=0,lastRevision=-1,owner='',lastPush=0;
const url='http://127.0.0.1:47831/api/browser/';
async function native(path,token,body={}){const r=await fetch(url+path,{method:'POST',headers:{'Content-Type':'application/json','X-Reading-Token':token},body:JSON.stringify({...body,owner}),signal:AbortSignal.timeout(8000)});const d=await r.json();if(!r.ok)throw Error(d.error||'桌面连接未就绪');return d;}
async function request(req,token){let response;try{response={ok:true,data:await engine(req.route,req.body===null?undefined:req.body)};}catch(e){response={ok:false,error:e.message};}try{await native('reply',token,{id:req.id,response});lastPush=0;}catch{ /* 桌面请求已超时或退出；浏览器中的结果仍保留。 */ }}
export async function pumpDesktop(){if(pumping||Date.now()<next)return;pumping=true;try{
 const legacy=await chrome.storage.local.get('token');if(legacy.token){await engine('desktop/configure',{token:legacy.token});await chrome.storage.local.remove('token');}
 const token=await engine('desktop/token');if(!token)return;
 const status=await engine('desktop/status');owner=status.owner;
 if(!status.imported){const transfer=await native('bootstrap',token);await engine('desktop/import',transfer);await chrome.storage.local.set({siteRules:(await engine('site-rules')).rules});lastRevision=-1;}
 const poll=await native('poll',token,{state:await engine('desktop/live')});await chrome.storage.session.set({desktopConnection:'桌面端已连接'});
 for(const req of poll.requests)void request(req,token);
 const current=await engine('desktop/status');if(current.revision!==lastRevision&&Date.now()-lastPush>4000){const snapshot=await engine('desktop/snapshot');await native('snapshot',token,snapshot);lastRevision=snapshot.revision;lastPush=Date.now();}
 }catch(e){next=Date.now()+15000;await chrome.storage.session.set({desktopConnection:e instanceof TypeError?'桌面软件未运行（不影响插件使用）':e.message});}finally{pumping=false;}}
chrome.runtime.onMessage.addListener((m,sender,reply)=>{if(m.type==='rf:desktop-pump'&&sender.url===chrome.runtime.getURL('engine-host.html')){pumpDesktop().then(()=>reply({ok:true}));return true;}});
chrome.storage.onChanged.addListener((c,area)=>{if(area==='local'&&c.token){next=0;lastRevision=-1;void pumpDesktop();}});

chrome.runtime.onMessage.addListener((m,sender,reply)=>{if(m.type==='rf:desktop-connect'&&sender.url?.startsWith(chrome.runtime.getURL(''))){engine('desktop/configure',{token:m.token}).then(()=>{next=0;lastRevision=-1;void pumpDesktop();reply({ok:true});}).catch(e=>reply({ok:false,error:e.message}));return true;}});
