import {engine} from './engine-client.js';
// 仅接收本机安装器保存的旧译桥草稿与待同步列表；不读取或迁移旧凭据。
import {withOutboxLock} from './translate/background.js';
import {issueAction} from './translate/issue-store.js';
let pending;
async function migrate(){
  if(pending)return pending;
  pending=(async()=>{
    let saved=await chrome.storage.local.get(null);const token=saved.token||await engine('desktop/token');if(!token)return;
    const response=await fetch('http://127.0.0.1:47831/api/bridge/migration',{headers:{'X-Reading-Token':token},signal:AbortSignal.timeout(6000)});
    if(!response.ok)throw Error('旧译桥记录暂未读取');const transfer=await response.json();
    if(!transfer.id)return;
    const issueMigration=transfer.id+':issues-v1';
    if(saved.legacyTranslateMigrations?.includes(transfer.id)&&saved.legacyTranslateIssueMigrations?.includes(issueMigration)){await chrome.alarms.clear('legacy-translate-migration');return;}
    const issues=transfer.data?.paperbridgeIssuesV1;
    if(issues&&!saved.legacyTranslateIssueMigrations?.includes(issueMigration)){
      if(issues.schemaVersion!==1||!Array.isArray(issues.records))throw Error('旧问题记录格式异常，原数据已保留');
      await issueAction({action:'import',mergeHistory:true,archive:{...issues,format:'translate-bridge-issues'}});
    }
    await withOutboxLock(async()=>{
    saved=await chrome.storage.local.get(null);
    const patch={},data=transfer.data||{};
    const merge=(a,b)=>{const result=[...a];for(const item of b){const key=item.queueID||JSON.stringify(item);if(!result.some(old=>(old.queueID||JSON.stringify(old))===key))result.push(item);}return result;};
    // 已迁过的旧队列不能因补导问题库再次出现（用户可能已经同步或移除）。
    const importBase=!saved.legacyTranslateImport;
    for(const key of ['outbox','reviewArchive'])if(importBase&&Array.isArray(data[key]))patch[key]=merge(saved[key]||[],data[key]);
    const conflicts={...saved.legacyArticleDrafts};
    for(const [key,value] of Object.entries(data))if(importBase&&key.startsWith('pb.article-note.')){if(saved[key]===undefined)patch[key]=value;else if(JSON.stringify(saved[key])!==JSON.stringify(value))conflicts[key]=value;}
    if(Object.keys(conflicts).length)patch.legacyArticleDrafts=conflicts;
    if(saved.panelWidth===undefined&&Number.isFinite(data.panelWidth))patch.panelWidth=data.panelWidth;
    patch.legacyTranslateMigrations=[...new Set([...(saved.legacyTranslateMigrations||[]),transfer.id])];
    patch.legacyTranslateIssueMigrations=[...new Set([...(saved.legacyTranslateIssueMigrations||[]),issueMigration])];
    if(importBase)patch.legacyTranslateImport={at:new Date().toISOString(),pending:(data.outbox||[]).length,drafts:Object.keys(data).filter(k=>k.startsWith('pb.article-note.')).length};
    patch.legacyTranslateMigrationError='';
    await chrome.storage.local.set(patch);
    });
    await chrome.alarms.clear('legacy-translate-migration');
    // 不重试旧待同步批注；用户可在扩展设置中主动确认重试。
  })().finally(()=>{pending=null;});return pending;
}
const attempt=()=>migrate().catch(e=>chrome.storage.local.set({legacyTranslateMigrationError:e.message}));
chrome.runtime.onInstalled.addListener(attempt);chrome.runtime.onStartup.addListener(attempt);
chrome.storage.onChanged.addListener((changes,area)=>{if(area==='local'&&changes.token)attempt();});
chrome.alarms.create('legacy-translate-migration',{periodInMinutes:1});
chrome.alarms.onAlarm.addListener(a=>{if(a.name==='legacy-translate-migration')attempt();});
attempt();
