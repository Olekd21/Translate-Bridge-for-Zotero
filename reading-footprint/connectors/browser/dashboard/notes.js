(() => {
  const {api,esc,toast,error,editor,native,copy}=window.readingApp,$=id=>document.getElementById(id);
  let notes=[],revision=-1,visible=false,loading=false,selectedBook="",page=0;
  function render(){
    const q=$('note-search').value.trim().toLowerCase();
    const books=[...new Map(notes.map(n=>[n.PaperId,n.Title])).entries()].sort((a,b)=>a[1].localeCompare(b[1],'zh-CN'));
    $('note-book').innerHTML='<option value="">全部读物</option>'+books.map(([id,title])=>'<option value="'+esc(id)+'">'+esc(title)+'</option>').join('');$('note-book').value=selectedBook;
    const filter=window.readingNoteSelection();
    const list=notes.filter(n=>(!n.SourceDeletedAt||filter.includeArchived)&&(!selectedBook||n.PaperId===selectedBook)&&(!filter.source||(n.Source||'web')===filter.source)&&(!(filter.start||filter.end)||(n.CreatedAt&&(!filter.start||date(new Date(n.CreatedAt))>=filter.start)&&(!filter.end||date(new Date(n.CreatedAt))<=filter.end)))&&[n.Title,n.Quote,n.Translation,n.Comment,n.ExternalComment,n.Chapter].join(' ').toLowerCase().includes(q));
    $('note-count').textContent=list.length+' 条笔记';$('note-more').hidden=!notes.some(n=>n.SourceDeletedAt);
    page=Math.min(page,Math.max(0,Math.ceil(list.length/30)-1));$('note-pages').textContent=(page+1)+' / '+Math.max(1,Math.ceil(list.length/30));$('note-prev').disabled=page===0;$('note-next').disabled=(page+1)*30>=list.length;
    window.dispatchEvent(new CustomEvent('reading-note-filter',{detail:{filter,count:list.length}}));
    $('notes-list').innerHTML=list.length?list.slice(page*30,(page+1)*30).map(n=>'<article class="note-card"><header><span class="note-kind">'+esc(n.Source==='weread'?(n.NoteKind==='thought'?'微信读书 · 想法':'微信读书 · 划线'):(n.Source==='zotero'?(n.NoteKind==='article'?'论文 · 文章笔记':'论文 · Zotero 批注'):n.ContentType||'摘录'))+'</span><span class="note-date">'+(n.CreatedAt?new Date(n.CreatedAt).toLocaleString('zh-CN',{year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit'}):'时间未提供')+'</span></header><h3>'+esc(n.Title)+'</h3>'+(n.SourceDeletedAt?'<p class="wr-fine">Zotero 原记录已删除 · 本地内容和想法已保留</p>':'')+(n.Chapter?'<p class="wr-fine">'+esc(n.Chapter)+'</p>':'')+(n.Quote?'<blockquote>'+esc(n.Quote)+'</blockquote>':'')+(n.Translation?'<div class="note-thought"><span>中文译文</span><p>'+esc(n.Translation)+'</p></div>':'')+(n.ExternalComment?'<div class="note-thought wr-original-thought"><span>'+(n.Source==='zotero'?'Zotero 原批注':'微信读书中的想法')+'</span><p>'+esc(n.ExternalComment)+'</p></div>':'')+(n.Comment?'<div class="note-thought"><span>'+(n.Source==='weread'?'本地补充':'我的想法')+'</span><p>'+esc(n.Comment)+'</p></div>':'')+'<div class="note-bottom"><span>'+esc(n.Site||'网页')+'</span><div><button class="text-button" data-note-source="'+esc(n.Id)+'" '+(n.Url?'':'disabled')+'>原文 ↗</button>'+(n.ZoteroKey&&!n.SourceDeletedAt?'<button class="text-button" data-note-zotero="'+esc(n.Id)+'">PDF 批注 ↗</button>':'')+'<button class="text-button" data-note-edit="'+esc(n.Id)+'">'+(n.Comment?'编辑想法':'写想法')+'</button><button class="text-button" data-note-copy="'+esc(n.Id)+'">复制</button><button class="text-button note-delete" data-note-delete="'+esc(n.Id)+'">删除</button></div></div></article>').join(''):'<div class="empty"><img src="brand.svg" alt=""><strong>'+(q?'没有找到这段文字':'读到喜欢的句子，就把它留下')+'</strong><p>'+(q?'试试读物标题，或想法中的关键词。':'在网页中选中文字，右键选择“记到阅读足迹”。')+'</p></div>';
    const find=id=>notes.find(n=>n.Id===id);
    document.querySelectorAll('[data-note-zotero]').forEach(b=>b.onclick=async()=>{b.disabled=true;try{const n=find(b.dataset.noteZotero);const r=await api('zotero/relay',{endpoint:'open',payload:{attachmentID:Number(n.ZoteroAttachment),annotationKey:n.ZoteroKey}});if(!r.ok)throw Error(r.error||'无法打开批注');}catch(e){toast(e.message);}finally{b.disabled=false;}});
    document.querySelectorAll('[data-note-source]').forEach(b=>b.onclick=()=>{const url=find(b.dataset.noteSource).Url;if(/^https?:\/\//.test(url)&&!native('source:'+url))window.open(url,'_blank','noopener');});
    document.querySelectorAll('[data-note-copy]').forEach(b=>b.onclick=()=>{const n=find(b.dataset.noteCopy);copy(n.Title+'\n\n'+n.Quote+(n.Translation?'\n\n中文译文\n'+n.Translation:'')+(n.ExternalComment?'\n\n'+(n.Source==='zotero'?'Zotero 原批注':'微信读书中的想法')+'\n'+n.ExternalComment:'')+(n.Comment?'\n\n我的想法\n'+n.Comment:'')+'\n\n'+n.Url);});
    document.querySelectorAll('[data-note-edit]').forEach(b=>b.onclick=()=>{const n=find(b.dataset.noteEdit);editor('这一段，让你想到什么？','<p class="note-preview">'+esc((n.Quote||n.ExternalComment||'').slice(0,180))+(n.Quote.length>180?'…':'')+'</p><label>我的想法<textarea id="note-comment" maxlength="20000" rows="6" placeholder="原文会保留在上方，想法单独记在这里。">'+esc(n.Comment)+'</textarea></label>',async()=>{await api('notes/edit',{id:n.Id,comment:$('note-comment').value});await load(true);});});
    document.querySelectorAll('[data-note-delete]').forEach(b=>b.onclick=()=>editor('删除这条笔记？','<p class="dialog-message">仅删除本机的这条笔记，不修改微信读书或 Zotero 原批注。再次导入也不会恢复；阅读时长不受影响。</p>',async()=>{await api('notes/delete',{id:b.dataset.noteDelete});await load(true);},'删除笔记'));
  }
  async function load(force=false){if(loading||(!visible&&!force))return;loading=true;try{const r=await api('notes');notes=r.notes.sort((a,b)=>(b.CreatedAt||'').localeCompare(a.CreatedAt||''));revision=r.revision;render();}catch(e){error(e.message);}finally{loading=false;}}
  addEventListener('reading-view',e=>{visible=e.detail==='notes';if(visible)load();});
  addEventListener('reading-state',e=>{if(visible&&revision!==e.detail.notesRevision)load();});
  window.readingNoteSelection=()=>({paperId:selectedBook,query:$('note-search').value.trim(),source:$('note-source').value,start:$('note-start').value,end:$('note-end').value,includeArchived:$('note-archived').checked});
  const refilter=()=>{page=0;render();};$('note-search').oninput=refilter;$('note-book').onchange=()=>{selectedBook=$('note-book').value;refilter();};
  for(const id of ['note-start','note-end','note-source','note-archived'])$(id).onchange=refilter;
  const reset=()=>{selectedBook='';$('note-archived').checked=false;for(const id of ['note-start','note-end','note-source','note-search'])$(id).value='';page=0;};
  $('note-reset').onclick=()=>{reset();render();};$('note-prev').onclick=()=>{page--;render();};$('note-next').onclick=()=>{page++;render();$('notes-list').scrollIntoView({block:'start'});};
  window.showReadingNotes=id=>{reset();selectedBook=id||'';window.showNotes();};
  const date=d=>[d.getFullYear(),String(d.getMonth()+1).padStart(2,'0'),String(d.getDate()).padStart(2,'0')].join('-');
  window.openReadingReport=async requestedPaper=>{
    try{notes=(await api('notes')).notes.filter(n=>!n.SourceDeletedAt);}catch(e){error(e.message);return;}
    const selectedPaper=typeof requestedPaper==='string'?requestedPaper:'';
    if(selectedPaper&&!notes.some(n=>n.PaperId===selectedPaper)){toast('这本书尚无划线或想法可导出。');return;}
    const books=[...new Map(notes.map(n=>[n.PaperId,n.Title])).entries()].sort((a,b)=>a[1].localeCompare(b[1],'zh-CN'));
    const options=books.map(([id,title])=>'<option value="'+esc(id)+'" '+(id===selectedPaper?'selected':'')+'>'+esc(title)+'</option>').join('');
    const now=new Date(),year=now.getFullYear();
    editor('导出阅读手记','<div class="report-cover"><span>READING FOOTPRINT</span><strong>'+year+'<br>阅读手记</strong><p>读过的文字，留下的想法。</p></div><p class="dialog-message">蓝白封面、阅读概览，以及按读物整理的摘录与想法。可下载 HTML，或通过打印保存 PDF。可选一本书、一个时间段，或同时筛选。不限时间时也包含日期未知的笔记。</p><label>读物<select id="report-book"><option value="">全部读物</option>'+options+'</select></label><label>时间范围<select id="report-range"><option value="all">不限时间</option><option value="year">今年</option><option value="month">本月</option><option value="custom">自选日期</option></select></label><div class="report-dates"><label>从<input id="report-start" type="date" value="'+year+'-01-01"></label><label>至<input id="report-end" type="date" value="'+date(now)+'"></label></div><p id="report-match" class="wr-fine" role="status"></p><p id="report-progress" class="muted" role="status"></p>',async()=>{
      if(!$('report-start').value||!$('report-end').value)throw Error('请选择起止日期');
      $('report-progress').textContent='正在排版，请稍候…';
      const selection={start:$('report-start').value,end:$('report-end').value,paperId:$('report-book').value,allTime:$('report-range').value==='all'};
      if(window.RfBrowser){await window.RfReport(selection);return;}
      const job=await api('report/create',selection);
      let r=job;
      for(let i=0;i<90&&r.State==='正在排版';i++){await new Promise(resolve=>setTimeout(resolve,1000));r=await api('report/status',{id:job.Id});}
      if(r.State!=='已完成')throw Error(r.Error||'手记仍在生成。请稍后查看数据目录中的 exports 文件夹。');
      $('export-dialog').querySelector('h2').textContent='阅读手记已导出';$('export-dialog').querySelector('.muted').textContent='PDF 可保存与打印，HTML 可直接打开。原文链接均已保留。';
      $('export-path').textContent=r.PdfPath+'\n\n'+r.HtmlPath;$('copy-export').onclick=()=>copy(r.PdfPath);
      setTimeout(()=>$('export-dialog').showModal(),0);
    },'生成手记');
    function preview(){const all=$('report-range').value==='all',id=$('report-book').value,start=$('report-start').value,end=$('report-end').value;const matching=notes.filter(n=>(!id||n.PaperId===id)&&(all||n.CreatedAt&&date(new Date(n.CreatedAt))>=start&&date(new Date(n.CreatedAt))<=end));$('report-match').textContent='将导出 '+matching.length+' 条摘录与想法'+(all?' · 包含日期未知的笔记':' · 按笔记创建日期筛选');for(const field of ['report-start','report-end'])$(field).disabled=all;}
    $('report-range').value=selectedPaper?'all':'year';$('report-book').onchange=preview;
    $('report-range').onchange=()=>{const v=$('report-range').value;if(v==='year')$('report-start').value=year+'-01-01';if(v==='month')$('report-start').value=date(new Date(year,now.getMonth(),1));if(v!=='custom')$('report-end').value=date(now);preview();};
    for(const id of ['report-start','report-end'])$(id).onchange=()=>{$('report-range').value='custom';preview();};preview();
  };
  $('report-open').onclick=window.openReadingReport;
})();
