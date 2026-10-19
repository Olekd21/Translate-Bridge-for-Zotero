import {data,auth,ready,update,secrets,note,tick,snapshot,library,select,now,stableId} from './engine-data.js';
import {aiApi} from './engine-ai.js';
import {wereadApi,scheduledWeread} from './engine-weread.js';
import {callZotero,configureZotero} from './engine-zotero.js';
import {buildReport} from './report-model.js';
async function api(route,d){await ready;
 if(route==='state')return snapshot();
 if(route==='signal')return tick(d);
 if(route==='schedule'){await scheduledWeread();return {ok:true};}
 if(route==='notes')return {notes:data.Notes,revision:data.NotesRevision};
 if(route.startsWith('notes/'))return note(route.slice(6),d);
 if(route==='library')return {items:library()};
 if(route.startsWith('ai/'))return aiApi(route.slice(3),d);
 if(route.startsWith('weread/'))return wereadApi(route.slice(7),d||{});
 if(route==='zotero/status')return {configured:!!auth.zotero};
 if(route==='zotero/configure')return configureZotero(d.token);
 if(route==='zotero/relay')return callZotero(d.endpoint,d.payload);
 if(route==='pause'){await update(db=>db.Paused=!!d.paused);return {ok:true};}
 if(route==='settings'){if(![2,5,10,15,30].includes(d.idleMinutes))throw Error('暂停时限无效');await update(db=>db.IdleMinutes=d.idleMinutes);return {ok:true};}
 if(route==='site-rules'){if(d){let host;try{host=new URL(d.host.includes('://')?d.host:'https://'+d.host).hostname.toLowerCase().replace(/\.$/,'');}catch{throw Error('域名无效');}if(!/^(?:[a-z\d](?:[a-z\d-]{0,61}[a-z\d])?\.)+[a-z]{2,63}$/.test(host)||!['remove','auto','include','exclude'].includes(d.mode))throw Error('请填写有效域名和规则');await update(db=>{if(d.mode==='remove')delete db.SiteRules[host];else db.SiteRules[host]=d.mode;});}return {rules:data.SiteRules};}
 if(route==='paper/edit'){if(!d.title?.trim())throw Error('标题不能为空');await update(db=>{db.Labels[d.paperId]={Title:d.title,ContentType:d.contentType,Topics:d.topics||[]};for(const s of db.Sessions.filter(x=>x.PaperId===d.paperId))Object.assign(s,db.Labels[d.paperId]);});return {ok:true};}
 if(route==='session/edit'||route==='session/delete'){await update(db=>{const s=db.Sessions.find(s=>s.Id===d.id);if(!s)throw Error('记录不存在');if(route==='session/delete')db.Sessions=db.Sessions.filter(s=>s.Id!==d.id);else{if(!Number.isFinite(d.seconds)||d.seconds<0||d.seconds>86400)throw Error('时长无效');s.Seconds=d.seconds;s.Edited=true;}});return {ok:true};}
 if(route==='export')return {version:2,exportedAt:now(),sessions:data.Sessions,notes:data.Notes,weread:data.Weread,siteRules:data.SiteRules,deletedNoteIds:data.DeletedNoteIds,labels:data.Labels,summaries:data.Summaries,localTimingPolicy:'weread-official-only'};
 if(route==='report/selection')return {notes:select({paperId:d.paperId,start:d.allTime?'':d.start,end:d.allTime?'':d.end}),sessions:data.Sessions,periods:data.Weread.Periods};
 if(route==='report/save'){const report=buildReport(d),id=crypto.randomUUID();await update(db=>{db.Reports=[...(db.Reports||[]).slice(-4),{id,...report}];});return {id};}
 if(route==='report/get'){const r=data.Reports?.find(r=>r.id===d.id);if(!r)throw Error('这份临时手记已过期，请重新导出');return r;}
 if(route==='desktop/live'){const s=snapshot();return {state:s.state,title:s.title,currentSeconds:s.currentSeconds,panelOpen:s.panelOpen,app:s.app,paused:s.paused};}
 if(route==='desktop/token')return auth.desktop||'';
 if(route==='desktop/configure'){if(!/^[a-f0-9]{64}$/i.test(d.token||''))throw Error('连接密钥无效');await secrets({desktop:d.token});return {ok:true};}
 if(route==='desktop/status')return {owner:data.BrowserId,idleMinutes:data.IdleMinutes,imported:data.ImportedDesktop,revision:data.Revision,paused:data.Paused,wrState:data.WrJob.state,aiRunning:data.Summaries.some(j=>j.State==='running')};
 if(route==='desktop/snapshot')return {database:{Version:6,Notes:data.Notes,Sessions:data.Sessions,DeletedNoteIds:data.DeletedNoteIds,NotesRevision:data.NotesRevision,Labels:data.Labels,IdleMinutes:data.IdleMinutes,SiteRules:data.SiteRules,Weread:{...data.Weread,AutoUpdate:false}},state:snapshot(),revision:data.Revision};
 if(route==='desktop/import'){
  if(data.ImportedDesktop)return {ok:true};const source=d.database;if(!source||!Array.isArray(source.Notes)||!Array.isArray(source.Sessions))throw Error('迁移来源无效');
  // 写入一个浏览器事务，重复导入不重复；凭据不进入阅读记录或导出。
  await secrets({...(d.credentials?.ai?.key?{ai:d.credentials.ai}:{}),...(d.credentials?.weread?{weread:d.credentials.weread}:{}),...(d.credentials?.zotero?{zotero:d.credentials.zotero}:{})});
  await update(db=>{const noteMap=new Map(source.Notes.map(n=>[n.Id,n]));for(const n of db.Notes)noteMap.set(n.Id,n);db.DeletedNoteIds=[...new Set([...(source.DeletedNoteIds||[]),...db.DeletedNoteIds])];db.Notes=[...noteMap.values()].filter(n=>!db.DeletedNoteIds.includes(n.Id));db.Sessions=[...new Map([...source.Sessions,...db.Sessions].map(s=>[s.Id,s])).values()];if(!db.Weread.ImportedAt)db.Weread={...db.Weread,...source.Weread};db.Labels={...source.Labels,...db.Labels};db.SiteRules={...db.SiteRules,...source.SiteRules};db.IdleMinutes=source.IdleMinutes||5;for(const j of d.summaries||[]){if(!db.Summaries.some(x=>x.Id===j.Id)){const notes=j.Notes||[];db.Summaries.push({...j,Notes:undefined,sources:notes.map((n,i)=>({...n,reference:i+1})),State:j.State==='running'?'interrupted':j.State});}}db.NotesRevision++;db.ImportedDesktop=true;});return {ok:true,notes:data.Notes.length};
 }
 throw Error('不支持的操作：'+route);
}
self.onmessage=async e=>{const {id,route,body}=e.data;try{self.postMessage({id,response:{ok:true,data:await api(route,body)}});}catch(error){self.postMessage({id,response:{ok:false,error:error.message||String(error),retryable:error.retryable}});}};
