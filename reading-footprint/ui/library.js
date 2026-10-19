(() => {
  'use strict';
  const {api,esc,toast,native}=window.readingApp,$=id=>document.getElementById(id);
  let items=[],visible=false,loading=false,lastLoad=0,expanded='',page=0;
  const size=24;
  const duration=s=>s==null?'时长未提供':s<60?(s>0?Math.max(1,Math.floor(s)):0)+' 秒':s<3600?Math.floor(s/60)+' 分钟':Math.floor(s/3600)+' 小时 '+Math.floor(s%3600/60)+' 分钟';
  const stamp=s=>s?new Date(s).toLocaleDateString('zh-CN'):'';
  function render(){
    const q=$('library-search').value.trim().toLowerCase(),source=$('library-source').value,type=$('library-type').value;
    let list=items.filter(p=>(!q||[p.Title,p.Authors,...p.Topics].join(' ').toLowerCase().includes(q))&&(!type||p.Type===type)&&(!source||(source==='weread'?p.Official:source==='paper'?p.Type==='论文':!p.Official&&p.Type!=='论文')));
    if($('library-sort').value==='time')list.sort((a,b)=>(b.Seconds??-1)-(a.Seconds??-1));
    if($('library-sort').value==='notes')list.sort((a,b)=>b.NoteCount-a.NoteCount);
    page=Math.min(page,Math.max(0,Math.ceil(list.length/size)-1));
    $('library-count').textContent=list.length+' 项读物';
    $('library-summary').textContent=items.length+' 项读物 · '+items.filter(p=>p.Official).length+' 本来自微信读书';
    $('library-list').innerHTML=list.length?list.slice(page*size,(page+1)*size).map(p=>{
      const status=p.Official?(p.Finished?'已读完':p.Progress==null?'进度未提供':'读至 '+p.Progress+'%'):p.Sessions.length?p.Sessions.length+' 次本机阅读':'已保存笔记';
      return '<article class="shelf-item"><button class="shelf-head" data-shelf="'+esc(p.Id)+'" aria-expanded="'+(expanded===p.Id)+'"><span class="shelf-cover"><span>'+esc((p.Title||'读').slice(0,1))+'</span>'+(p.Cover&&/^https:\/\/cdn\.weread\.qq\.com\//.test(p.Cover)?'<img loading="lazy" referrerpolicy="no-referrer" src="'+esc(p.Cover)+'" alt="">':'')+'</span><span class="shelf-info"><strong>'+esc(p.Title)+'</strong><span>'+esc([p.Authors,p.Type,p.Site].filter(Boolean).join(' · '))+'</span><small>'+esc(status)+(p.LastRead?' · 最近阅读 '+stamp(p.LastRead):'')+' · '+p.NoteCount+' 条笔记</small>'+(p.Official&&p.Progress!=null?'<progress max="100" value="'+Math.min(100,Math.max(0,p.Progress))+'" aria-label="阅读进度"></progress>':'')+'</span><span class="shelf-time">'+duration(p.Seconds)+'<small>'+(p.Official?'微信读书官方累计':p.Seconds==null?'尚无本机计时':'本机累计')+'</small></span></button><div class="shelf-detail" '+(expanded===p.Id?'':'hidden')+'><p class="wr-fine">'+(p.Official?'时长和进度来自微信读书。本机不重复计时，单本累计时长不代表某个日期范围。':esc((p.Topics||[]).join(' · ')))+'</p><div class="button-row"><button class="secondary" data-shelf-notes="'+esc(p.Id)+'">查看笔记（'+p.NoteCount+'）</button><button class="quiet" data-shelf-report="'+esc(p.Id)+'" '+(p.NoteCount?'':'disabled')+'>导出手记</button><button class="text-button" data-shelf-source="'+esc(p.Id)+'" '+(/^https?:\/\//.test(p.Url||'')?'':'disabled')+'>打开原文 ↗</button></div>'+p.Sessions.slice().reverse().map(r=>'<div class="session"><span>'+esc(r.Date)+' · '+new Date(r.Start).toLocaleTimeString('zh-CN',{hour:'2-digit',minute:'2-digit'})+'</span><span>'+duration(r.Seconds)+'</span></div>').join('')+'</div></article>';
    }).join(''):'<div class="empty"><img src="/brand.svg" alt=""><strong>这里还没有匹配的读物</strong><p>阅读网页、保存摘录或导入微信读书后，都会收进这座书架。</p></div>';
    $('library-list').querySelectorAll('img').forEach(img=>img.onerror=()=>{img.hidden=true;});
    $('library-list').querySelectorAll('[data-shelf]').forEach(b=>b.onclick=()=>{expanded=expanded===b.dataset.shelf?'':b.dataset.shelf;render();});
    $('library-list').querySelectorAll('[data-shelf-notes]').forEach(b=>b.onclick=()=>window.showReadingNotes(b.dataset.shelfNotes));
    $('library-list').querySelectorAll('[data-shelf-report]').forEach(b=>b.onclick=()=>window.openReadingReport(b.dataset.shelfReport));
    $('library-list').querySelectorAll('[data-shelf-source]').forEach(b=>b.onclick=()=>{const p=items.find(x=>x.Id===b.dataset.shelfSource);if(!native('source:'+p.Url))window.open(p.Url,'_blank','noopener');});
    $('library-pages').textContent=list.length?(page+1)+' / '+Math.ceil(list.length/size):'0 / 0';$('library-prev').disabled=page===0;$('library-next').disabled=(page+1)*size>=list.length;
  }
  async function load(force=false){if(!visible||loading||!force&&Date.now()-lastLoad<6000)return;loading=true;try{items=(await api('library')).items;lastLoad=Date.now();render();}catch(e){toast(e.message);}finally{loading=false;}}
  addEventListener('reading-view',e=>{visible=e.detail==='library';if(visible)load(true);});
  addEventListener('reading-state',()=>load());
  for(const id of ['library-search','library-source','library-type','library-sort'])$(id).addEventListener(id==='library-search'?'input':'change',()=>{page=0;render();});
  $('library-prev').onclick=()=>{page--;render();};$('library-next').onclick=()=>{page++;render();};
  $('library-weread').onclick=()=>window.showWeread();
})();
