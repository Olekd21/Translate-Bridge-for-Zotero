const tokenInput = document.querySelector("#pairing-token");
const saveButton = document.querySelector("#save");
const retryButton = document.querySelector("#retry");
const statusNode = document.querySelector("#status");
const versionNode = document.querySelector("#version");

function setStatus(text, tone = "neutral") {
  statusNode.textContent = text;
  statusNode.dataset.tone = tone;
}

const recordIssueButton = document.querySelector('#record-issue');
recordIssueButton.onclick = async () => {
  recordIssueButton.disabled = true;
  try {
    const response = await chrome.runtime.sendMessage({type:'paperbridge:record-issue',issue:{
      version:chrome.runtime.getManifest().version,category:'settings',code:'settings-error',message:statusNode.textContent,
      document:{title:'扩展设置'},selector:{},diagnostic:{stage:'settings',message:statusNode.textContent,tone:statusNode.dataset.tone},
    }});
    if (!response?.ok) throw Error(response?.error || '无法写入问题记录');
    document.querySelector('#issue-capture-status').textContent = `已记入本机问题库（累计 ${response.occurrences} 次）`;
  } catch (error) {
    document.querySelector('#issue-capture-status').textContent = `问题未保存：${error.message}`;
  } finally {recordIssueButton.disabled = false;}
};

async function load() {
  const { pairingToken = "", outbox = [] } = await chrome.storage.local.get({
    pairingToken: "",
    outbox: [],
  });
  tokenInput.value = pairingToken;
  versionNode.textContent = `版本 ${chrome.runtime.getManifest().version}`;
  setStatus(
    outbox.length ? `有 ${outbox.length} 条笔记等待同步` : "尚未测试连接",
    outbox.length ? "warn" : "neutral",
  );
}

saveButton.addEventListener("click", async () => {
  const pairingToken = tokenInput.value.trim();
  if (!pairingToken) {
    setStatus("请先粘贴 Zotero 中复制的配对码。", "warn");
    tokenInput.focus();
    return;
  }
  saveButton.disabled = true;
  try {
    const configured=await chrome.runtime.sendMessage({type:'paperbridge:configure',token:pairingToken});if(!configured?.ok)throw Error(configured?.error||'保存连接失败');tokenInput.value='';
    setStatus("正在连接 Zotero……");
    const response = await chrome.runtime.sendMessage({
      type: "paperbridge:ping",
    });
    const needsUpdate = response?.ok && !response.capabilities?.fullDocumentGeometry;
    const needsCompatibilityUpdate = response?.ok && Number.parseInt(response.zoteroVersion || '0', 10) >= 10 && !response.capabilities?.pdfProtocol;
    setStatus(
      response?.ok
        ? (needsCompatibilityUpdate
          ? `连接成功，但 PDF 接口不兼容 Zotero ${response.zoteroVersion}。请更新译桥 Zotero 插件。`
          : needsUpdate
          ? `连接成功，但 Zotero 端仍为 ${response.version}，仅支持前 5 页。请安装 Translate Bridge for Zotero 1.6.0，并重启 Zotero。`
          : `连接成功：译桥 ${response.version}${response.zoteroVersion ? ` · Zotero ${response.zoteroVersion}` : ''} · PDF 全文定位${response.capabilities?.isolatedPdfWorker ? ' · 独立读取' : '（建议更新译桥以支持 Zotero 10）'}`)
        : `连接失败：${response?.error || "未知错误"}`,
      response?.ok && !needsUpdate && !needsCompatibilityUpdate ? "good" : "warn",
    );
  } catch (error) {
    setStatus(
      /Extension context invalidated/i.test(String(error))
        ? "扩展刚刚更新，请刷新本设置页后重试。"
        : `连接失败：${error instanceof Error ? error.message : String(error)}`,
      "warn",
    );
  } finally {
    saveButton.disabled = false;
  }
});

retryButton.addEventListener("click", async () => {
  retryButton.disabled = true;
  try {
    setStatus("正在重试……");
    const response = await chrome.runtime.sendMessage({
      type: "paperbridge:retry-outbox",
    });
    if (!response || response.error) throw new Error(response?.error || '重试没有返回结果');
    setStatus(
      `已同步 ${response.synced || 0} 条，仍有 ${response.remaining || 0} 条等待`,
      response.remaining ? "warn" : "good",
    );
  } catch (error) {
    setStatus(
      `重试失败：${error instanceof Error ? error.message : String(error)}`,
      "warn",
    );
  } finally {
    retryButton.disabled = false;
  }
});

void load();

let displayedQueue = [];
async function refreshOutbox() {
  const result = await chrome.runtime.sendMessage({type:"paperbridge:manage-outbox"});
  if (!result?.ok) throw Error(result?.error || '无法读取待同步记录');
  displayedQueue = result.entries;
  const list = document.querySelector('#outbox-list'); list.replaceChildren();
  document.querySelector('#clear-outbox').disabled = !displayedQueue.length;
  const archive=document.querySelector('#dismissed-list');archive.replaceChildren();document.querySelector('#dismissed-count').textContent=result.dismissed?.length||0;
  for(const entry of result.dismissed||[]){const row=document.createElement('article'),text=document.createElement('p'),restore=document.createElement('button');text.textContent=`${entry.annotation?.document?.title||'论文'} · ${entry.reason||'已忽略'}`;restore.textContent='恢复任务';restore.onclick=async()=>{try{const r=await chrome.runtime.sendMessage({type:'paperbridge:manage-outbox',restoreIDs:[entry.queueID]});if(!r?.ok)throw Error(r?.error||'恢复失败');await refreshOutbox();setStatus('已恢复到待处理列表，尚未发送','good');}catch(e){setStatus(e.message,'warn');}};row.append(text,restore);archive.append(row);}
  if (!displayedQueue.length) list.textContent = '没有待同步记录';
  for (const entry of displayedQueue) {
    const row = document.createElement('article');
    const text = document.createElement('p'); text.textContent = `${entry.annotation?.document?.title || '论文'}：${entry.reason || '等待同步'}`;
    const quote = document.createElement('p'); quote.textContent = entry.annotation?.selector?.exact || '';
    const remove = document.createElement('button'); remove.textContent = '清除此条提醒';
    remove.onclick = () => removeOutbox([entry.queueID]); row.append(text,quote,remove); list.append(row);
  }
}
async function removeOutbox(removeIDs) {
  try {
    const result = await chrome.runtime.sendMessage({type:'paperbridge:manage-outbox',removeIDs});
    if (!result?.ok) throw Error(result?.error || '清理失败');
    await refreshOutbox(); setStatus('已清除提醒，原始摘录保留在“已忽略任务”，可随时恢复。','good');
  } catch(error) {setStatus(error.message,'warn');}
}
document.querySelector('#clear-outbox').onclick = () => removeOutbox(displayedQueue.map(entry=>entry.queueID));
chrome.storage.onChanged.addListener(changes => {if(changes.outbox) void refreshOutbox().catch(error=>setStatus(error.message,'warn'));});
void refreshOutbox().catch(error=>setStatus(error.message,'warn'));

async function refreshLegacyDrafts(){
  const saved=await chrome.storage.local.get(null),list=document.querySelector('#legacy-drafts');list.replaceChildren();
  const entries=Object.entries(saved.legacyArticleDrafts||{});
  if(!entries.length)list.textContent='没有需要单独核对的旧版草稿。';
  for(const [key,value] of entries){
    const row=document.createElement('details'),label=document.createElement('summary');
    label.textContent=value?.title||'旧版文章草稿';row.append(label);
    const identity=document.createElement('p');identity.className='field-help';identity.textContent=key;row.append(identity);
    const body=document.createElement('textarea');body.readOnly=true;body.rows=8;body.value=typeof value==='string'?value:value?.text||JSON.stringify(value,null,2);row.append(body);
    const actions=document.createElement('div');actions.className='actions';
    const copy=document.createElement('button');copy.textContent='复制正文';copy.onclick=async()=>{try{await navigator.clipboard.writeText(body.value);copy.textContent='已复制';}catch{setStatus('复制失败，可以直接选中上方正文复制。','warn');}};
    const download=document.createElement('button');download.textContent='下载完整草稿';download.onclick=()=>{
      const url=URL.createObjectURL(new Blob([JSON.stringify({key,draft:value},null,2)],{type:'application/json'}));
      const a=document.createElement('a');a.href=url;a.download='阅读足迹-旧版草稿.json';a.click();setTimeout(()=>URL.revokeObjectURL(url),1000);
    };actions.append(copy,download);row.append(actions);list.append(row);
  }
  document.querySelector('#migration-status').textContent=saved.legacyTranslateMigrationError?'旧记录迁移尚未完成：'+saved.legacyTranslateMigrationError:saved.legacyTranslateImport?'旧版待同步记录与草稿已迁入；原扩展中的资料仍保留。':'';
}
chrome.storage.onChanged.addListener(c=>{if(c.legacyArticleDrafts||c.legacyTranslateImport||c.legacyTranslateMigrationError)void refreshLegacyDrafts().catch(e=>setStatus(e.message,'warn'));});
void refreshLegacyDrafts().catch(e=>setStatus(e.message,'warn'));
