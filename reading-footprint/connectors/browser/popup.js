(async()=>{
  const $=id=>document.getElementById(id);
  const [tab]=await chrome.tabs.query({active:true,currentWindow:true});
  const supported=/^https?:\/\//.test(tab?.url||'');
  $('open-panel').disabled=!supported;$('open-panel').onclick=async()=>{const r=await chrome.runtime.sendMessage({type:'reading:open-panel',tabId:tab.id});if(r?.ok)window.close();else $('message').textContent=r?.error||'请刷新页面后重试';};
  let inspected={page:null,key:''};
  if(supported)try{inspected=await chrome.runtime.sendMessage({type:'inspect',tabId:tab.id});}catch{}
  $('token').value='';
  const page=inspected.page||{};
  function render(){
    const chosen=inspected.mark||page;
    $('reading-title').textContent=chosen.title||'尚未识别到阅读内容';
    $('type').textContent=chosen.contentType||'未识别';
    $('source').textContent=page.source||(supported?new URL(tab.url).hostname:'浏览器内部页面');
    $('recognition').textContent=inspected.mark?'已手动确认':page.title?'自动识别':'';
    $('author').textContent=(page.authors||[]).join(' / ');
    $('topics').replaceChildren(...(chosen.topics||[]).map(text=>{const tag=document.createElement('span');tag.textContent= text;return tag;}));
    $('category-note').textContent=page.siteCategories?.length?'网站分类：'+page.siteCategories.join('、'):chosen.topics?.length?'主题为本地规则建议，可在下方修改。':page.title?'主题待确认，可在下方补充。':'';
    $('site-host').textContent=inspected.siteHost||'';
    const mode=inspected.siteMode||'auto';$('site-mode').value=mode;$('site-mode').disabled=!supported||!inspected.siteHost||mode==='official';
    for(const id of ['mark','unmark','exclude'])$(id).disabled=!supported||!inspected.key||mode==='official'||mode==='exclude';
    $('reason').textContent=mode==='official'?'已识别微信读书。本机不计时，统一采用官方导入的时长；摘录仍可保存。':mode==='exclude'?'此网站不计入阅读。原记录和笔记保留，时长从统计中排除。':mode==='include'?'此网站已计入阅读；仅在前台、未超时且此页未排除时计时。':!inspected.page&&!inspected.mark?'浏览器暂不允许读取此页面。普通网页会自动重试；PDF 可手动标记。':inspected.excluded?'已排除此页，不记录阅读时间。':inspected.mark?'已手动标记；回到此前台页面后可计时。':page.reason||'可手动填写标题；浏览器 PDF 暂需手动添加。';
    $('exclude').textContent=inspected.excluded?'恢复记录这个页面':'不记录这个页面';
    $('title').value=chosen.title||tab?.title||'';$('doi').value=chosen.doi||'';
    $('content-type').value=['论文','图书','杂志文章','文章'].includes(chosen.contentType)?chosen.contentType:'文章';
    $('topic-input').value=(chosen.topics||[]).join('，');
  }
  async function status(){
    await chrome.runtime.sendMessage({type:'refresh'});
    const data=await chrome.storage.session.get(['connection','desktopConnection']);$('desktop-status').textContent=data.desktopConnection||'未连接桌面软件，不影响插件使用';const {token}=await chrome.storage.local.get('token');
    $('status').textContent=data.connection||'正在准备阅读记录';
  }
  $('site-mode').onchange=async()=>{const mode=$('site-mode').value;$('site-mode').disabled=true;try{const r=await chrome.runtime.sendMessage({type:'site-rule',host:inspected.siteHost,mode});if(!r?.ok)throw Error(r?.error||'记录服务未就绪，请重试。');inspected.siteRules=r.rules;inspected.siteMode=ReadingSitePolicy.mode(tab.url,r.rules,page.source);$('site-feedback').textContent='已保存，覆盖此网站及子域名；可随时修改。';}catch(e){$('site-feedback').textContent=e.message;}finally{render();}};
  $('configure').onclick=()=>{$('connection-settings').open=true;$('token').focus();};
  $('connect').onclick=async()=>{const token=$('token').value.trim();if(!/^[a-f0-9]{64}$/i.test(token)){$('message').textContent='请粘贴完整的64位连接密钥。';return;}const r=await chrome.runtime.sendMessage({type:'rf:desktop-connect',token});$('token').value='';$('message').textContent=r.ok?'桌面连接已保存':r.error;await status();};
  $('mark').onclick=async()=>{
    if(!supported||!inspected.key)return;
    if(!$('title').value.trim()){$('message').textContent='请填写标题。';return;}
    const data=await chrome.storage.local.get(['marked','excluded']);const marked=data.marked||{},excluded=data.excluded||{};
    inspected.mark={title:$('title').value.trim(),doi:$('doi').value.trim(),contentType:$('content-type').value,topics:$('topic-input').value.split(/[,，;；]/).map(v=>v.trim()).filter(Boolean).slice(0,5)};
    marked[inspected.key]=inspected.mark;delete excluded[inspected.key];inspected.excluded=false;
    await chrome.storage.local.set({marked,excluded});render();$('editing').open=false;$('message').textContent='已保存；仅在此前台页面计时。';
  };
  $('unmark').onclick=async()=>{const data=await chrome.storage.local.get('marked');const marked=data.marked||{};delete marked[inspected.key];await chrome.storage.local.set({marked});inspected.mark=null;render();$('message').textContent='已恢复自动识别。';};
  $('exclude').onclick=async()=>{const data=await chrome.storage.local.get('excluded');const excluded=data.excluded||{};inspected.excluded=!inspected.excluded;if(inspected.excluded)excluded[inspected.key]=true;else delete excluded[inspected.key];await chrome.storage.local.set({excluded});render();};
  for(const id of ['mark','unmark','exclude'])$(id).disabled=!supported||!inspected.key;
  $('open-records').onclick=async()=>{const r=await chrome.runtime.sendMessage({type:'show'});if(!r?.ok)$('message').textContent='暂时无法打开记录，请重新加载扩展。';};
  $('open-notes').onclick=async()=>{const r=await chrome.runtime.sendMessage({type:'show',view:'notes'});if(!r?.ok)$('message').textContent='暂时无法打开记录，请重新加载扩展。';};
  const outbox=await chrome.storage.local.get(['noteOutbox','lastNoteStatus','outbox']);
  const pending=outbox.outbox?.length||0;
  $('zotero-pending').hidden=$('manage-pending').hidden=!pending;
  $('zotero-pending').textContent=`${pending} 条旧同步任务未完成，可查看原因或清除提醒；不是新消息。`;
  $('manage-pending').onclick=()=>chrome.tabs.create({url:chrome.runtime.getURL('translate/options.html#pending-section')});
  $('note-status').textContent=outbox.noteOutbox?.length?'有 '+outbox.noteOutbox.length+' 项笔记操作待同步。恢复后会自动重试保存。':outbox.lastNoteStatus||'选中文字，右键“记到阅读足迹”。';
  render();await status();
})().catch(()=>{document.getElementById('message').textContent='页面连接已变化，请回到阅读页面后重新打开扩展。';});
