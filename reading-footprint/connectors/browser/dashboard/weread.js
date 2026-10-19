(() => {
  'use strict';
  const {api,esc,toast,error,editor,native}=window.readingApp,$=id=>document.getElementById(id);
  const W=WereadView; $('wr-date').value=W.date(new Date());
  let state,visible=false,polling=false,signature='',page=0,lastConfigured;
  const duration=s=>s==null?'时长未提供':s===0?'0 分钟':s<60?`${Math.floor(s)} 秒`:`${Math.floor(s/3600)} 小时 ${Math.floor(s%3600/60)} 分钟`;
  const day=s=>s?new Date(s).toLocaleDateString('zh-CN'):'未提供';
  function open(url){if(/^https:\/\//.test(url)&&!native('source:'+url))window.open(url,'_blank','noopener');}
  $('wr-authorize').onclick=()=>open('https://weread.qq.com/r/weread-skills');
  const year=new Date().getFullYear();
  for(let y=year;y>=2015;y--){const o=document.createElement('option');o.value=y;o.textContent=y+' 年';$('wr-year').append(o);}
  $('wr-key-form').onsubmit=async e=>{e.preventDefault();const key=$('wr-key').value.trim();$('wr-save').disabled=true;try{await api('weread/config',{key});$('wr-auth').open=false;toast('授权已加密保存');await load();}catch(e){error(e.message);}finally{$('wr-key').value='';$('wr-save').disabled=false;}};
  $('wr-disconnect').onclick=()=>editor('移除微信读书授权？','<p class="dialog-message">停止读取账号数据，已导入的时长、书目和笔记会保留。重新连接时请使用同一个微信读书账号。</p>',async()=>{await api('weread/disconnect',{});await load();},'移除授权');
  $('wr-start').onclick=async()=>{try{await api('weread/start',{year:$('wr-year').value==='recent'?0:+$('wr-year').value,mode:$('wr-year').value==='recent'?'recent':'history'});await load();}catch(e){error(e.message);}};
  $('wr-cancel').onclick=async()=>{try{await api('weread/cancel',{});await load();}catch(e){error(e.message);}};
  $('wr-commit').onclick=async()=>{if(!state?.job.id)return;$('wr-commit').disabled=true;try{await api('weread/commit',{id:state.job.id});toast('微信读书数据已导入');signature='';await load();window.readingApp.refresh();}catch(e){error(e.message);}finally{$('wr-commit').disabled=false;}};
  $('wr-auto').onchange=async()=>{try{await api('weread/schedule',{enabled:$('wr-auto').checked});await load();}catch(e){error(e.message);}};
  $('wr-sort').onchange=()=>{page=0;renderBooks();};
  $('wr-search').oninput=()=>{page=0;renderBooks();};$('wr-book-filter').onchange=()=>{page=0;renderBooks();};
  $('wr-prev').onclick=()=>{page=Math.max(0,page-1);renderBooks();};$('wr-next').onclick=()=>{page++;renderBooks();};
  for(const id of ['wr-period','wr-date'])$(id).onchange=()=>{if(!$('wr-date').value)return;page=0;renderSummary();renderBooks();W.ensure($('wr-period').value,$('wr-date').value,api);};
  function renderBooks(){
    if(!state)return;const q=$('wr-search').value.trim().toLowerCase(),filter=$('wr-book-filter').value;
    const mode=$('wr-period').value,value=$('wr-date').value;
    const books=W.books(state.data,mode,value).filter(b=>(!q||[b.Title,b.Author,b.Category].join(' ').toLowerCase().includes(q))&&(!filter||(filter==='finished'?b.Finished:!b.Finished)));
    const sort=$('wr-sort').value;
    books.sort((a,b)=>(sort==='time'?(b.Seconds??-1)-(a.Seconds??-1):sort==='recent'?(b.LastRead||'').localeCompare(a.LastRead||''):sort==='progress'?(b.Progress??-1)-(a.Progress??-1):a.Title.localeCompare(b.Title,'zh-CN'))||a.Title.localeCompare(b.Title,'zh-CN'));
    page=Math.min(page,Math.max(0,Math.ceil(books.length/30)-1));const list=books.slice(page*30,page*30+30);
    $('wr-books-title').textContent=mode==='all'?'我的微信读书书架':'这段时间读得最多的书';$('wr-books-unit').textContent=mode==='all'?'累计阅读 / 收听时长':'所选周期阅读 / 收听时长';$('wr-rank-note').textContent=W.message(state.data,mode,value)+(sort==='recent'?' 最近阅读按该书最新已知日期排列。':'');
    $('wr-book-count').textContent=mode==='day'?'':books.length+' 本';$('wr-pages').textContent=(page+1)+' / '+Math.max(1,Math.ceil(books.length/30));$('wr-prev').disabled=page===0;$('wr-next').disabled=(page+1)*30>=books.length;
    $('wr-books').innerHTML=list.length?list.map(b=>`<article class="wr-book"><div class="wr-cover"><span>${esc(b.Title.slice(0,1))}</span>${b.Cover?`<img src="${esc(b.Cover)}" alt="" loading="lazy" referrerpolicy="no-referrer">`:``}</div><div class="wr-book-info"><h3>${esc(b.Title)}</h3><p>${esc([b.Author,b.Category].filter(Boolean).join(' · '))}</p><div class="wr-book-meta"><span>${b.Finished?'已读完':b.Progress==null?'进度未提供':'读至 '+b.Progress+'%'}</span><span>最近阅读 ${day(b.LastRead)}</span></div>${b.Progress!=null?`<div class="wr-progress-track" aria-label="阅读进度 ${b.Progress}%"><span data-wr-progress="${b.Progress}"></span></div>`:''}</div><div class="wr-book-actions"><span>${duration(b.Seconds)}</span><button class="text-button" data-wr-report="${esc(b.Id)}">导出本书手记</button>${b.Url?`<button class="text-button" data-wr-open="${esc(b.Id)}">打开书籍 ↗</button>`:''}</div></article>`).join(''):'<p class="wr-empty">'+(q||filter?'没有符合条件的书籍。':'该范围暂无可显示的书目；你也可以切换到累计书架。')+'</p>';
    document.querySelectorAll('[data-wr-progress]').forEach(el=>el.style.width=el.dataset.wrProgress+'%');
    document.querySelectorAll('.wr-cover img').forEach(img=>{img.addEventListener('error',()=>img.hidden=true);if(img.complete&&!img.naturalWidth)img.hidden=true;});
    document.querySelectorAll('[data-wr-report]').forEach(b=>b.onclick=()=>window.openReadingReport('weread:'+b.dataset.wrReport));
    document.querySelectorAll('[data-wr-open]').forEach(b=>b.onclick=()=>open(books.find(v=>v.Id===b.dataset.wrOpen).Url));
  }
  function renderSummary(){
    if(!state)return;const mode=$('wr-period').value,value=$('wr-date').value,[start,end]=W.range(mode,value),periods=state.data.Periods,p=W.selected(state.data,mode,value),daily=W.days(periods),total=mode==='day'?W.total(periods,start,end):null;
    $('wr-date').disabled=mode==='all';$('wr-range').textContent=mode==='all'?'全部已导入历史':start===end?start:start+' — '+end;
    $('wr-total').textContent=mode==='day'?(total.complete?duration(total.seconds):'明细未提供'):p?duration(p.Seconds):'等待数据';
    $('wr-scope-label').textContent=mode==='all'?'微信读书累计阅读 / 收听':'所选'+({day:'日',week:'周',month:'月',year:'年'}[mode])+'阅读 / 收听';
    $('wr-split').textContent=p?.ReadSeconds!=null&&p?.ListenSeconds!=null?'文字阅读 '+duration(p.ReadSeconds)+' · 听书 '+duration(p.ListenSeconds):'按微信读书官方口径统计，可能包含听书。';
    $('wr-metrics').innerHTML=W.stats(p,esc);
    const categories=(p?.Categories||[]).sort((a,b)=>b.Seconds-a.Seconds).slice(0,5),maxCategory=Math.max(1,...categories.map(c=>c.Seconds));
    $('wr-categories').innerHTML=categories.length?'<p class="wr-fine">官方阅读偏好</p>'+categories.map(c=>`<div class="wr-category"><span>${esc(c.Title)}</span><meter min="0" max="${maxCategory}" value="${c.Seconds}"></meter><small>${W.duration(c.Seconds)}</small></div>`).join(''):'';
    let bins=[];
    if(mode==='all')bins=periods.filter(p=>p.Mode==='annually').sort((a,b)=>a.Start.localeCompare(b.Start)).map(p=>({label:p.Start.slice(0,4),value:p.Seconds}));
    else if(mode==='year')for(let m=0;m<12;m++){const a=W.date(new Date(+start.slice(0,4),m,1)),b=W.date(new Date(+start.slice(0,4),m+1,0)),t=W.total(periods,a,b);bins.push({label:(m+1)+'月',value:a<=W.date(new Date())&&t.complete?t.seconds:null});}
    else for(let d=new Date(start+'T00:00:00');W.date(d)<=end;d.setDate(d.getDate()+1))bins.push({label:String(d.getDate()),value:daily[W.date(d)]??null});
    const max=Math.max(1,...bins.map(b=>b.value||0));$('wr-chart').replaceChildren();
    bins.forEach(b=>{const el=document.createElement('div');el.className='wr-chart-column';el.title=b.label+' · '+(b.value==null?'明细未提供':duration(b.value));const bar=document.createElement('i');bar.style.height=Math.max(2,(b.value||0)/max*95)+'px';if(b.value==null)bar.className='missing';const label=document.createElement('span');label.textContent=b.label;el.append(bar,label);$('wr-chart').append(el);});
    $('wr-chart-caption').textContent=(mode==='all'?'按年':mode==='year'?'按月':'按日')+'展示阅读 / 收听时长；缺少明细的位置留空。';
  }
  function render(){
    const {configured,data,job}=state,running=job.state==='running',ready=job.state==='ready';
    $('wr-connection').textContent=configured?'授权已保存':'尚未连接';$('wr-disconnect').hidden=!configured;if(lastConfigured!==configured){$('wr-auth').open=!configured;lastConfigured=configured;}
    $('wr-start').disabled=!configured||running;$('wr-year').disabled=running;$('wr-save').disabled=running;$('wr-key').disabled=running;
    $('wr-auto').checked=state.autoUpdate;$('wr-next-update').textContent=state.autoUpdate?(window.RfBrowser?'浏览器运行时':'托盘运行时')+'生效，失败保留原记录':'已关闭自动更新';
    $('wr-start').textContent=data.ImportedAt?'更新阅读数据':'读取我的微信读书';$('wr-cancel').hidden=!running&&!ready;
    $('wr-job').hidden=!job.message&&!job.error;$('wr-job-message').textContent=job.error||job.message;$('wr-job').classList.toggle('is-error',Boolean(job.error));
    $('wr-preview').hidden=!ready;
    if(ready){$('wr-preview-counts').textContent=`${job.scope}的时长 · ${job.books} 本书 · ${job.notes} 条划线与想法`; $('wr-preview-detail').textContent=`所选年份阅读 / 收听 ${duration(job.seconds)}。预计新增 ${job.newNotes} 条笔记；已有内容更新，已删除的笔记不恢复。`; $('wr-warnings').textContent=job.warnings.join('\n');}
    $('wr-imported').textContent=data.ImportedAt?'最近导入 '+new Date(data.ImportedAt).toLocaleString('zh-CN'):'尚未导入';$('wr-data').hidden=!data.ImportedAt;
    if(visible&&data.ImportedAt)W.ensure($('wr-period').value,$('wr-date').value,api);
    const sig=JSON.stringify([data,state.periodJobs]);if(sig!==signature){signature=sig;renderSummary();renderBooks();}

  }
  async function load(){if(polling)return;polling=true;try{state=await api('weread/state');render();}catch(e){error(e.message);}finally{polling=false;}}
  addEventListener('reading-view',e=>{visible=e.detail==='weread';if(visible)load();});
  setInterval(()=>{if(visible&&!document.hidden)load();},2000);
})();
