import {engine,openDashboard} from './engine-client.js';
import './site-policy.js';
import {refreshBadge} from './badge.js';
const ENDPOINT='http://127.0.0.1:47831/api/signal';
const pages = new Map();
const attaching=new Map(),retryAfter=new Map();
async function ensurePage(tabId,force=false){
  if(attaching.has(tabId))return attaching.get(tabId);
  if(!force&&(retryAfter.get(tabId)||0)>Date.now())return null;
  const job=(async()=>{
    try{
      let page;try{page=await chrome.tabs.sendMessage(tabId,{type:'inspect-page'});}catch{}
      if(page?.contentVersion!==chrome.runtime.getManifest().version){
        await chrome.scripting.executeScript({target:{tabId},files:['recognizer.js','content.js','notes-ui.js']});
        page=await chrome.tabs.sendMessage(tabId,{type:'inspect-page'});
      }
      if(page){pages.set(tabId,{...page,seen:Date.now()});retryAfter.delete(tabId);}return page;
    }catch{retryAfter.set(tabId,Date.now()+15000);return null;}
  })();attaching.set(tabId,job);try{return await job;}finally{attaching.delete(tabId);}
}
let refreshing=false, pending=false;
const cleanURL = value => {
  try {const url=new URL(value);url.hash='';const params=new URLSearchParams();for(const key of ['id','doi','article','articleId','pii'])if(url.searchParams.has(key))params.set(key,url.searchParams.get(key));url.search=params.toString();return url.href;} catch {return '';}
};
async function refresh() {
  if(refreshing){pending=true;return;}
  refreshing=true;
  try {
    const settings=await chrome.storage.local.get(['token','instance','marked','excluded','siteRules']);
    const [tab]=await chrome.tabs.query({active:true,lastFocusedWindow:true});
    if(tab&&/^https?:/.test(tab.url||'')&&(!pages.has(tab.id)||Date.now()-pages.get(tab.id).seen>5000))await ensurePage(tab.id);

    if(!settings.instance){settings.instance=crypto.randomUUID();await chrome.storage.local.set({instance:settings.instance});}
    const win=tab?await chrome.windows.get(tab.windowId):null;
    const key=tab?cleanURL(tab.url):'';
    const mark=(settings.marked||{})[key];
    const page=tab?pages.get(tab.id):null;
    const validPage=page && cleanURL(page.url)===key && Date.now()-page.seen<6000;
    const state=await engine('desktop/status');
    const idle=await chrome.idle.queryState(state.idleMinutes*60);
    const mode=ReadingSitePolicy.mode(tab?.url,settings.siteRules,validPage?page.source:'');
    let active=Boolean(mode!=='official'&&mode!=='exclude'&&idle==='active' && win?.focused && tab && !settings.excluded?.[key] && (mark || validPage && (page.active||mode==='include'&&page.focused)));
    let selected=mark || (validPage?page:{});
    if(active&&!selected.title)selected={...selected,title:tab.title||ReadingSitePolicy.host(tab.url)};
    const signal={clientId:'browser:'+settings.instance,kind:'browser',panelOpen:Boolean(win?.focused&&validPage&&page.panelOpen),app:navigator.userAgent.includes('Edg/')?'msedge':'chrome',key:active?key:'',title:active?selected.title||'':'',doi:active?selected.doi||'':'',url:active?key:'',contentType:selected.contentType||"其他",topics:selected.topics||[],site:selected.source||(validPage?page.source:"")||"",authors:(selected.authors||(validPage?page.authors:[])||[]).join(" / "),active,manual:Boolean(mark),activityAge:mark?0:validPage?page.activityAge+(Date.now()-page.seen)/1000:999999};
    const result=await engine('signal',signal);
    await chrome.storage.session.set({connection:'浏览器独立运行',tracking:result.state==='正在阅读'?selected.title:''});
    await refreshBadge();
  } catch {await chrome.storage.session.set({connection:'记录服务暂时不可用',tracking:''});await refreshBadge();}
  finally {refreshing=false;if(pending){pending=false;refresh();}}
}
chrome.runtime.onMessage.addListener((message,sender,respond)=>{
  if(message.type==='pair' && sender.url && new URL(sender.url).origin==='http://127.0.0.1:47831' && new URL(sender.url).pathname==='/connect'){
    (async()=>{const response=await fetch('http://127.0.0.1:47831/pair',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({ticket:message.ticket}),signal:AbortSignal.timeout(4000)});const result=await response.json();if(!response.ok)throw Error(result.error);await engine('desktop/configure',{token:result.token});await refresh();respond({ok:true});})().catch(e=>respond({ok:false,error:e.message}));return true;
  }
  if(message.type==='show' && sender.url?.startsWith(chrome.runtime.getURL(''))){
    openDashboard(message.view).then(respond).catch(e=>respond({ok:false,error:e.message}));return true;
  }
  if(message.type==='inspect' && sender.url?.startsWith(chrome.runtime.getURL(''))){
    (async()=>{
      const tab=await chrome.tabs.get(message.tabId);
      const page=await ensurePage(tab.id,true);
      const settings=await chrome.storage.local.get(['marked','excluded','siteRules','token']);const key=cleanURL(tab.url);
      settings.siteRules=(await engine('site-rules')).rules;await chrome.storage.local.set({siteRules:settings.siteRules});
      respond({page,mark:settings.marked?.[key]||null,excluded:Boolean(settings.excluded?.[key]),key,siteRules:settings.siteRules||ReadingSitePolicy.defaults,siteMode:ReadingSitePolicy.mode(tab.url,settings.siteRules,page?.source),siteHost:ReadingSitePolicy.ruleHost(tab.url)});
    })().catch(()=>respond({page:null}));return true;
  }
  if(message.type==='site-rule'&&sender.url?.startsWith(chrome.runtime.getURL(''))){
    (async()=>{const result=await engine('site-rules',{host:message.host,mode:message.mode});await chrome.storage.local.set({siteRules:result.rules});await refresh();respond({ok:true,rules:result.rules});})().catch(e=>respond({ok:false,error:e.message}));return true;
  }
  if(message.type==='page' && sender.tab){pages.set(sender.tab.id,{...message.data,url:sender.tab.url,seen:Date.now()});refresh();}
  if(message.type==='refresh'){refresh().then(()=>respond({ok:true}));return true;}
});
chrome.tabs.onActivated.addListener(()=>refresh());
chrome.tabs.onUpdated.addListener((id,change)=>{if(change.url)pages.delete(id);refresh();});
chrome.tabs.onRemoved.addListener(id=>{pages.delete(id);retryAfter.delete(id);refresh();});
chrome.windows.onFocusChanged.addListener(()=>refresh());
chrome.storage.onChanged.addListener((changes,area)=>{if(area==='local'&&['token','marked','excluded'].some(k=>changes[k])){refresh();flushNotes();}});
chrome.alarms.create('reading-heartbeat',{periodInMinutes:0.5});
chrome.alarms.create('weread-update',{periodInMinutes:120});
chrome.alarms.onAlarm.addListener(a=>{if(a.name==='weread-update')engine('schedule').catch(()=>{});else if(a.name==='reading-heartbeat'){refresh();flushNotes();engine('schedule').catch(()=>{});}});
chrome.idle.onStateChanged.addListener(()=>refresh());
// 后台文档每 2 秒采集前台信号；浏览器锁屏或空闲时立即停止。
refresh();

// 先写入本地恢复队列，再提交 IndexedDB；失败时保留队列。
let noteChain=Promise.resolve();
function serialNote(fn){const next=noteChain.then(fn,fn);noteChain=next.catch(()=>{});return next;}
async function drainNotes(){
  const {noteOutbox=[]}=await chrome.storage.local.get('noteOutbox');
  while(noteOutbox.length){try{const job=noteOutbox[0];await engine('notes/'+job.action,job.data);noteOutbox.shift();await chrome.storage.local.set({noteOutbox,lastNoteStatus:'笔记已保存'});}catch{break;}}
  return noteOutbox.length;
}
function flushNotes(){return serialNote(drainNotes);}
function queueNote(action,data){return serialNote(async()=>{const {noteOutbox=[]}=await chrome.storage.local.get('noteOutbox');noteOutbox.push({action,data});await chrome.storage.local.set({noteOutbox,lastNoteStatus:'笔记已保存在浏览器，等待重试保存'});return {ok:true,id:data.id,pending:Boolean(await drainNotes())};});}
async function feedback(tabId,result){await chrome.storage.local.set({lastNoteStatus:result.ok?(result.pending?'摘录已保存在浏览器，等待重试保存':'摘录已保存'):result.error});try{await chrome.tabs.sendMessage(tabId,{type:'note-feedback',...result});}catch{await refreshBadge();}}
async function captureNote(info,tab){
  try{
    const quote=(info.selectionText||'').trim();if(!quote)return;
    if(quote.length>20000)throw Error('这段摘录超过 20,000 字，请分段记录。');
    const page=await ensurePage(tab.id,true)||{},url=info.frameUrl||info.pageUrl||tab.url;
    const settings=await chrome.storage.local.get('marked'),mark=settings.marked?.[cleanURL(tab.url)];
    const source=mark||page,title=source.title||tab.title||new URL(url).hostname;
    const result=await queueNote('save',{id:crypto.randomUUID(),quote,comment:'',title,doi:source.doi||'',url,key:cleanURL(tab.url),createdAt:new Date().toISOString(),contentType:source.contentType||'其他',site:page.source||new URL(url).hostname,authors:(page.authors||[]).join(' / '),topics:source.topics||[]});
    await feedback(tab.id,result);
  }catch(e){await feedback(tab.id,{ok:false,error:e.message});}
}
chrome.contextMenus.onClicked.addListener((info,tab)=>{if(info.menuItemId==='reading-note'&&tab)captureNote(info,tab);});
async function registerMenu(){await chrome.contextMenus.removeAll();chrome.contextMenus.create({id:'reading-note',title:'记到阅读足迹',contexts:['selection'],documentUrlPatterns:['http://*/*','https://*/*']},()=>{void chrome.runtime.lastError;});}
chrome.runtime.onInstalled.addListener(()=>{registerMenu();refresh();});
chrome.runtime.onStartup.addListener(()=>{refresh();flushNotes();});
chrome.runtime.onMessage.addListener((message,sender,respond)=>{
  if(!sender.tab&&!sender.url?.startsWith(chrome.runtime.getURL('')))return;
  if(message.type==='note-delete'||message.type==='note-comment'){
    const data={id:message.id};if(message.type==='note-comment')data.comment=String(message.comment||'');
    queueNote(message.type==='note-delete'?'delete':'edit',data).then(respond).catch(e=>respond({ok:false,error:e.message}));return true;
  }
});
flushNotes();

export { queueNote };
chrome.runtime.onMessage.addListener((message,sender,respond)=>{
  if(!sender.tab&&!sender.url?.startsWith(chrome.runtime.getURL('')))return;
  if(message.type==='reading:save-selection'){
    const data=message.data;
    if(!data||typeof data.quote!=='string'||data.quote.length>20000||typeof data.id!=='string'){respond({ok:false,error:'摘录格式无效'});return;}
    queueNote('bridge',data).then(respond).catch(e=>respond({ok:false,error:e.message}));return true;
  }
  if(message.type==='reading:open-panel'&&sender.url?.startsWith(chrome.runtime.getURL(''))){
    (async()=>{const tab=await chrome.tabs.get(message.tabId);if(!/^https?:/.test(tab.url))throw Error('请在普通网页打开');
      let ready;try{ready=await chrome.tabs.sendMessage(tab.id,{type:'reading:panel-ready'});}catch{}
      if(!ready?.ready){await chrome.scripting.insertCSS({target:{tabId:tab.id},files:['translate/content.css']});await chrome.scripting.executeScript({target:{tabId:tab.id},files:['translate/content.js']});}
      await chrome.tabs.sendMessage(tab.id,{type:'paperbridge:toggle'});respond({ok:true});
    })().catch(e=>respond({ok:false,error:e.message}));return true;
  }
});
