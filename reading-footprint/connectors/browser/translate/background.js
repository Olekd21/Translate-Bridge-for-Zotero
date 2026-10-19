import {engine} from '../engine-client.js';
import { issueAction, openIssue, issueForTab } from './issue-store.js';

const ZOTERO_BASE_URL = "http://127.0.0.1:23119";
const DEFAULT_HEADERS = {
  "Content-Type": "application/json",
  "Zotero-Allowed-Request": "1",
  "X-Zotero-Connector-API-Version": "3",
};

async function getSettings() {
  return chrome.storage.local.get({
    pairingToken: "",
    outbox: [],
    reviewArchive: [],
  });
}

async function updateOutboxBadge(count) { await chrome.storage.local.set({zoteroPendingCount:count}); }

async function archiveLegacyMatchFailures() {
  const settings = await getSettings();
  const legacyFailures = settings.outbox.filter((entry) =>
    String(entry.reason || "").includes("未找到 DOI 或标题相符的文献条目"),
  );
  if (!legacyFailures.length) return;
  const remaining = settings.outbox.filter(
    (entry) => !legacyFailures.includes(entry),
  );
  await chrome.storage.local.set({
    outbox: remaining,
    reviewArchive: [...settings.reviewArchive, ...legacyFailures].slice(-100),
  });
  await updateOutboxBadge(remaining.length);
}

// 启动清理、手动清理及重试共用队列锁，避免旧快照重新写回已忽略任务。

chrome.runtime.onInstalled.addListener((details) => {
  // 合并安装由阅读足迹统一向导处理。
});

async function callZotero(path, body) {
  const legacy=await chrome.storage.local.get('pairingToken');if(legacy.pairingToken){await engine('zotero/configure',{token:legacy.pairingToken});await chrome.storage.local.remove('pairingToken');}
  return engine('zotero/relay',{endpoint:path.split('/').pop(),payload:body||{}});
}

let outboxWork = Promise.resolve();
export function withOutboxLock(action) {
  const task = outboxWork.then(action, action);
  outboxWork = task.catch(() => {});
  return task;
}
void withOutboxLock(async()=>{await archiveLegacyMatchFailures();await updateOutboxBadge((await getSettings()).outbox.length);});
async function identifiedOutbox() {
  const {outbox} = await getSettings();
  let changed = false;
  for (const entry of outbox) if (!entry.queueID) {entry.queueID = crypto.randomUUID(); changed = true;}
  if (changed) await chrome.storage.local.set({outbox});
  return outbox;
}
async function enqueue(annotation, reason) {
  return withOutboxLock(async () => {
    const outbox = await identifiedOutbox();
    outbox.push({queueID:crypto.randomUUID(), annotation, reason, queuedAt:new Date().toISOString()});
    await chrome.storage.local.set({outbox});
    await updateOutboxBadge(outbox.length);
    return outbox.length;
  });
}
async function manageOutbox(message) {
  return withOutboxLock(async () => {
    let outbox = await identifiedOutbox();
    const saved=await chrome.storage.local.get({dismissedOutbox:[]});let dismissed=saved.dismissedOutbox;
    if (message.removeIDs) {
      const ids = new Set(message.removeIDs);
      dismissed.push(...outbox.filter(entry=>ids.has(entry.queueID)).map(entry=>({...entry,dismissedAt:new Date().toISOString()})));
      outbox = outbox.filter(entry => !ids.has(entry.queueID));
      await chrome.storage.local.set({outbox,dismissedOutbox:dismissed});
    }
    if(message.restoreIDs){const ids=new Set(message.restoreIDs);for(const entry of dismissed.filter(e=>ids.has(e.queueID))){if(!outbox.some(e=>e.queueID===entry.queueID)){const restored={...entry};delete restored.dismissedAt;outbox.push(restored);}}dismissed=dismissed.filter(e=>!ids.has(e.queueID));await chrome.storage.local.set({outbox,dismissedOutbox:dismissed});}
    await updateOutboxBadge(outbox.length);
    return {ok:true, entries:outbox, dismissed};
  });
}

async function syncAnnotation(annotation) {
  try {
    return await callZotero("/paperbridge/annotations", annotation, true);
  } catch (error) {
    if (error?.retryable === false) {
      return {
        ok: false,
        queued: false,
        error: error instanceof Error ? error.message : String(error),
      };
    }
    const queued = await enqueue(
      annotation,
      error instanceof Error ? error.message : String(error),
    );
    return {
      ok: false,
      queued: true,
      outboxCount: queued,
      error: error instanceof Error ? error.message : String(error),
    };
  }
}

async function retryOutbox() {
  const snapshot = await withOutboxLock(identifiedOutbox);
  let synced = 0;
  for (const entry of snapshot) {
    // Check membership and commit each result under the same queue lock. Newly
    // enqueued entries are never overwritten by an old retry snapshot.
    await withOutboxLock(async () => {
      const current = await identifiedOutbox();
      const live = current.find(item => item.queueID === entry.queueID);
      if (!live) return;
      try {
        await callZotero("/paperbridge/annotations", live.annotation, true);
        current.splice(current.indexOf(live),1); synced++;
      } catch (error) { live.reason = error.message || String(error); }
      await chrome.storage.local.set({outbox:current});
      await updateOutboxBadge(current.length);
    });
  }
  const remaining = (await withOutboxLock(identifiedOutbox)).length;
  return {ok:remaining===0,synced,remaining};
}

chrome.action.onClicked.addListener(async (tab) => {
  if (!tab.id) return;
  try {
    await chrome.tabs.sendMessage(tab.id, { type: "paperbridge:toggle" });
  } catch {
    if (!/^https?:/i.test(tab.url || "")) return;
    try {
      await chrome.scripting.insertCSS({
        target: { tabId: tab.id },
        files: ["translate/content.css"],
      });
      await chrome.scripting.executeScript({
        target: { tabId: tab.id },
        files: ["translate/content.js"],
      });
      await chrome.tabs.sendMessage(tab.id, { type: "paperbridge:toggle" });
    } catch {
      await chrome.action.setTitle({
        tabId: tab.id,
        title: "当前页面无法载入 Translate Bridge for Zotero，请刷新普通论文网页后重试",
      });
    }
  }
});

chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
  if(!String(message?.type||'').startsWith('paperbridge:'))return;
  const dispatch = async () => {
    switch (message?.type) {
      case 'paperbridge:configure': {
        if(!_sender.url?.startsWith(chrome.runtime.getURL('')))throw Error('请从扩展设置操作');
        await engine('zotero/configure',{token:message.token});await chrome.storage.local.remove('pairingToken');return {ok:true};
      }
      case "paperbridge:record-issue":
        return issueAction({action:'record',issue:message.issue});
      case "paperbridge:issue-page":
        await chrome.tabs.create({url:chrome.runtime.getURL('translate/issues.html')}); return {ok:true};
      case "paperbridge:issue-pending":
        return issueForTab(_sender);
      case "paperbridge:issue-review": {
        const {record}=await issueForTab(_sender);
        if (!record || record.id!==message.id) throw Error('当前网页没有对应的复核记录');
        return issueAction({action:'update',id:record.id,patch:message.patch});
      }
      case "paperbridge:issues": {
        if (!_sender.url?.startsWith(chrome.runtime.getURL(''))) throw Error('请从插件的问题记录页面操作');
        return message.action==='open'?openIssue(message.id):issueAction(message);
      }
      case "paperbridge:sync":
        return syncAnnotation(message.annotation);
      case "paperbridge:import-document":
        return callZotero("/paperbridge/import-document", message.payload, true);
      case "paperbridge:web-selection":
        return callZotero("/paperbridge/web-selection", message.payload, true);
      case "paperbridge:manage-outbox":
        return manageOutbox(message);
      case "paperbridge:settings":
        await chrome.runtime.openOptionsPage(); return {ok:true};
      case "paperbridge:mutate-annotation":
        return callZotero("/paperbridge/mutate-annotation", message.payload, true);
      case "paperbridge:list-annotations":
        return callZotero("/paperbridge/list-annotations", message.locator, true);
      case "paperbridge:article-notes":
        return callZotero("/paperbridge/article-notes", message.payload, true);
      case "paperbridge:ping":
        return callZotero("/paperbridge/ping", {}, true);
      case "paperbridge:retry-outbox":
        return retryOutbox();
      case "paperbridge:open-annotation":
        return callZotero("/paperbridge/open", message.target, true);
      case "paperbridge:open-document":
        return callZotero("/paperbridge/open-document", message.locator, true);
      case "paperbridge:open-selection":
        return callZotero(
          "/paperbridge/open-selection",
          message.annotation,
          true,
        );
      default:
        return { ok: false, error: "未知消息" };
    }
  };

  dispatch()
    .then(sendResponse)
    .catch((error) => {
      sendResponse({
        ok: false,
        error: error instanceof Error ? error.message : String(error),
      });
    });
  return true;
});

chrome.tabs?.onRemoved?.addListener(tabId => {
  void chrome.storage.session.remove(`paperbridgeIssueTab:${tabId}`);
});
