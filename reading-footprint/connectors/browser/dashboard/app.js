(() => {
'use strict';
const $=id=>document.getElementById(id), token=location.hash.slice(1)||sessionStorage.getItem('reading-token')||'';
if(token)sessionStorage.setItem('reading-token',token);
if(!window.RfBrowser)history.replaceState(null,'','/');
const esc=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const date=d=>[d.getFullYear(),String(d.getMonth()+1).padStart(2,'0'),String(d.getDate()).padStart(2,'0')].join('-');
const time=s=>s<60?Math.floor(s)+' 秒':Math.round(s/60*10)/10+' 分钟';
const types=['论文','图书','杂志文章','文章','其他'];
let snapshot,period='day',view='overview',expanded='',signature='',busy=false,toastTimer;
$('date').value=date(new Date());$('key').value=token;
function error(s){$('error').textContent=s;$('error').hidden=!s;}
function toast(s){$('toast').textContent=s;$('toast').hidden=false;clearTimeout(toastTimer);toastTimer=setTimeout(()=>$('toast').hidden=true,2800);}
async function api(path,data){if(window.RfApi)return window.RfApi(path,data);const r=await fetch('/api/'+path,{method:data===undefined?'GET':'POST',headers:{'X-Reading-Token':token,'Content-Type':'application/json'},...(data===undefined?{}:{body:JSON.stringify(data)})});const j=await r.json();if(!r.ok)throw Error(j.error||'暂时无法完成，请重试');return j;}
function range(){return WereadView.range(period,$('date').value);}
function changeView(v){view=v;document.querySelectorAll('[data-view]').forEach(b=>b.classList.toggle('selected',b.dataset.view===v));$('reading-view').hidden=v!=='overview';$('library-view').hidden=v!=='library';$('weread-view').hidden=v!=='weread';$('notes-view').hidden=v!=='notes';$('export').hidden=v==='notes'||v==='settings';$('eyebrow').hidden=v==='overview'||v==='notes';$('settings-view').hidden=v!=='settings';$('overview-content').hidden=v==='library';$('page-title').textContent={overview:'阅读概览',library:'我的读物',settings:'设置与连接',notes:'我的笔记',weread:'微信读书'}[v];$('eyebrow').textContent={overview:'阅读概览',library:'阅读记录',settings:'偏好设置',notes:'摘录与想法',weread:'微信读书的阅读与思考'}[v];draw();window.dispatchEvent(new CustomEvent('reading-view',{detail:v}));}
function officialRange(start,end){return WereadView.total(snapshot.wereadPeriods||[],start,end);}
function drawWeread(start,end,localSeconds,official){
 const W=WereadView,data={Periods:snapshot.wereadPeriods||[],Books:snapshot.wereadBooks||[]},has=!!snapshot.wereadImportedAt;
 $('overview-sources').innerHTML='<div><span>本机网页与论文</span><strong>'+W.duration(localSeconds)+'</strong></div>'+(has?'<div><span>微信读书 · 官方阅读 / 收听</span><strong>'+(official.complete||official.covered.size?W.duration(official.seconds)+(official.complete?'':' <small>已知时长</small>'):'明细未提供')+'</strong></div>':'');
 $('overview-weread').hidden=!has;if(!has)return;
 W.ensure(period,$('date').value,api);const p=W.selected(data,period,$('date').value),list=W.sortBooks(W.books(data,period,$('date').value),'time');
 $('overview-wr-stats').innerHTML=W.stats(p,esc);
 $('overview-wr-caption').textContent=W.message(data,period,$('date').value);
 $('overview-wr-books').innerHTML=list.map(b=>'<article class="overview-wr-book"><span>'+esc(b.Title)+'</span><strong>'+W.duration(b.Seconds)+'</strong></article>').join('');
 $('overview-wr-open').onclick=()=>changeView('weread');
}
function draw(){
 if(!snapshot)return;const[start,end]=range(),official=snapshot.wereadDays||{},officialRangeData=officialRange(start,end),isWeread=s=>s.Site==='微信读书'||/^https?:\/\/weread\.qq\.com(?:\/|$)/.test(s.Url||''),records=(snapshot.readingSessions||snapshot.sessions.filter(s=>!isWeread(s))).filter(s=>s.Date>=start&&s.Date<=end&&s.Seconds>0),officialTotal=officialRangeData.seconds;
 if(view==='overview'&&snapshot.wereadImportedAt)WereadView.ensure(period,$('date').value,api);
 const sig=JSON.stringify([snapshot.wereadPeriods,snapshot.wereadPeriodJobs,records,official,officialTotal,period,start,expanded,$('search').value,$('type-filter').value,$('topic-filter').value]);
 if(sig===signature)return;signature=sig;
 const map=new Map();
 records.forEach(r=>{if(!map.has(r.PaperId))map.set(r.PaperId,{id:r.PaperId,title:r.Title,type:r.ContentType|| (r.Doi?'论文':'其他'),topics:r.Topics||[],site:r.Site||'网页',authors:r.Authors||'',doi:r.Doi,seconds:0,records:[]});const p=map.get(r.PaperId);p.seconds+=r.Seconds;p.records.push(r);});
 const all=[...map.values()].sort((a,b)=>b.seconds-a.seconds),total=officialTotal+records.reduce((n,s)=>n+s.Seconds,0),m=Math.floor(total/60);
 drawWeread(start,end,records.reduce((n,s)=>n+s.Seconds,0),officialRangeData);
 $('total').innerHTML=m>=60?Math.floor(m/60)+'<span>小时</span>'+m%60+'<span>分钟</span>':m+'<span>分钟</span>';
 $('range-label').textContent=(period==='day'?(start===date(new Date())?'今日':start):start+' — '+end)+'阅读时长';
 $('official-time-note').hidden=!snapshot.wereadImportedAt;$('official-time-note').textContent='已计入微信读书 '+time(officialTotal)+'（官方阅读 / 收听）。'+(officialRangeData.complete?'':'部分日期明细未提供，总量仅包含已知时长。')+(period==='day'?'下方小时分布仅含本机可定位的阅读时段。':'日期分布只展示已提供的明细。');$('paper-count').textContent=all.length;$('session-count').textContent=records.length;
 const selected=$('topic-filter').value,topics=[...new Set(all.flatMap(p=>p.topics.length?p.topics:['待分类']))].sort();
 $('topic-filter').innerHTML='<option value="">全部主题</option>'+topics.map(t=>'<option>'+esc(t)+'</option>').join('');$('topic-filter').value=topics.includes(selected)?selected:'';
 const query=$('search').value.toLowerCase().trim();
 const list=all.filter(p=>(!query||[p.title,p.authors,...p.topics].join(' ').toLowerCase().includes(query))&&(!$('type-filter').value||p.type===$('type-filter').value)&&(!$('topic-filter').value||(p.topics.length?p.topics:['待分类']).includes($('topic-filter').value)));
 $('result-count').textContent=list.length+' 项内容';
 if(!list.length){$('papers').innerHTML='<div class="empty"><img src="brand.svg" alt=""><strong>'+(!all.length?(snapshot.wereadImportedAt?'这段时间没有本机阅读记录':'下一页，留下你的足迹'):'没有找到这项内容')+'</strong><p>'+(!all.length?(snapshot.wereadImportedAt?'微信读书的阅读已显示在上方。':'打开浏览器中的文章或图书，阅读时长会在这里慢慢积累。'):'换个关键词，或试试其他分类。')+'</p>'+(!all.length&&!snapshot.wereadImportedAt?'<button class="secondary" id="empty-connect">连接浏览器</button>':'')+'</div>';if($('empty-connect'))$('empty-connect').onclick=()=>changeView('settings');}
 else {
 $('papers').innerHTML=list.map((p,i)=>'<article class="paper"><button class="paper-head" data-open="'+i+'" aria-expanded="'+(expanded===p.id)+'"><span class="type-icon">'+esc(p.type.slice(0,1))+'</span><span class="paper-info"><span class="paper-title">'+esc(p.title)+'</span><span class="paper-sub">'+esc([p.type,p.site,...p.topics].join(' · '))+' · '+p.records.length+' 次阅读</span></span><span class="paper-time">'+(p.seconds<60?Math.floor(p.seconds):Math.round(p.seconds/60))+'<small>'+(p.seconds<60?'秒':'分钟')+'</small></span></button><div class="paper-detail" '+(expanded===p.id?'':'hidden')+'><div class="detail-heading"><span>'+esc(p.authors||'阅读片段')+'</span><button class="text-button" data-label="'+i+'">编辑标题与分类</button></div>'+p.records.map(r=>'<div class="session"><span class="session-time">'+(period==='day'?'':r.Date.slice(5)+' · ')+new Date(r.Start).toLocaleTimeString('zh-CN',{hour:'2-digit',minute:'2-digit'})+' — '+new Date(r.End).toLocaleTimeString('zh-CN',{hour:'2-digit',minute:'2-digit'})+(r.Edited?' · 已修正':'')+'</span><span class="session-min">'+time(r.Seconds)+'</span><span class="record-tools"><button class="text-button" data-edit="'+esc(r.Id)+'">修正</button><button class="text-button" data-delete="'+esc(r.Id)+'">删除</button></span></div>').join('')+'</div></article>').join('');
 document.querySelectorAll('[data-open]').forEach(b=>b.onclick=()=>{const id=list[+b.dataset.open].id;expanded=expanded===id?'':id;draw();});
 document.querySelectorAll('[data-label]').forEach(b=>b.onclick=()=>{const p=list[+b.dataset.label];editor('整理这项阅读','<label>标题<input id="edit-title" maxlength="2000" value="'+esc(p.title)+'"></label><label>内容类型<select id="edit-type">'+types.map(t=>'<option '+(t===p.type?'selected':'')+'>'+t+'</option>').join('')+'</select></label><label>主题标签<input id="edit-topics" value="'+esc(p.topics.join('，'))+'" placeholder="例如：医学，历史"></label><p class="dialog-message">同一读物的已有记录与后续阅读会使用这组分类。</p>',async()=>{const title=$('edit-title').value.trim();if(!title)throw Error('请填写标题');await api('paper/edit',{paperId:p.id,title,contentType:$('edit-type').value,topics:$('edit-topics').value.split(/[,，]/).map(t=>t.trim()).filter(Boolean)});});});
 document.querySelectorAll('[data-edit]').forEach(b=>b.onclick=()=>{const r=records.find(s=>s.Id===b.dataset.edit);editor('修正阅读时长','<label>本次阅读（分钟）<input id="edit-minutes" type="number" min="0" max="1440" step="0.01" value="'+Math.round(r.Seconds/60*100)/100+'"></label>',async()=>{const v=$('edit-minutes').value,n=Number(v);if(!v||!Number.isFinite(n)||n<0||n>1440)throw Error('请输入 0 至 1440 分钟');await api('session/edit',{id:r.Id,seconds:n*60});});});
 document.querySelectorAll('[data-delete]').forEach(b=>b.onclick=()=>editor('删除这次阅读？','<p class="dialog-message">仅删除这一段记录，读物的其他阅读片段会保留。</p>',()=>api('session/delete',{id:b.dataset.delete}),'删除记录'));
 }
 const bars=[];
 if(period==='day'){
  for(let h=0;h<24;h++){let seconds=0;records.forEach(r=>{const a=new Date(r.Start).getTime(),b=new Date(r.End).getTime(),x=new Date(start+'T'+String(h).padStart(2,'0')+':00:00').getTime();seconds+=b>a?Math.max(0,Math.min(b,x+3600000)-Math.max(a,x))/(b-a)*r.Seconds:0;});bars.push({label:h%4===0?h+'时':'',title:h+':00',seconds});}
 }else if(period==='year'){for(let month=0;month<12;month++){const a=WereadView.date(new Date(+start.slice(0,4),month,1)),b=WereadView.date(new Date(+start.slice(0,4),month+1,0));bars.push({label:(month+1)+'月',title:a.slice(0,7),seconds:officialRange(a,b).seconds+records.filter(r=>r.Date>=a&&r.Date<=b).reduce((n,r)=>n+r.Seconds,0)});}}else{let d=new Date(start+'T00:00:00');while(date(d)<=end){const v=date(d);bars.push({label:d.getDate(),title:v,seconds:(official[v]||0)+records.filter(r=>r.Date===v).reduce((s,r)=>s+r.Seconds,0)});d.setDate(d.getDate()+1);}}
 $('chart-title').textContent=period==='day'?'一天里的阅读时刻':'阅读的日常';$('daily').replaceChildren();
 const max=Math.max(1,...bars.map(b=>b.seconds));bars.forEach(b=>{const button=document.createElement('button');button.className='day-column';button.title=b.title+' · '+time(b.seconds);button.setAttribute('aria-label',button.title);const bar=document.createElement('span');bar.className='day-bar';bar.style.height=Math.max(2,b.seconds/max*92)+'px';if(!b.seconds)bar.style.background='#e5ecf6';const label=document.createElement('span');label.className='day-label';label.textContent=b.label;button.append(bar,label);button.onclick=()=>$('day-detail').textContent=button.title;$('daily').append(button);});
}
function editor(title,html,save,label='保存修改'){$('dialog-title').textContent=title;$('dialog-fields').innerHTML=html;$('dialog-error').textContent='';$('dialog-save').textContent=label;$('dialog-save').disabled=false;$('dialog-save').onclick=async()=>{try{$('dialog-save').disabled=true;await save();$('editor').close();signature='';await refresh();toast(view==='notes'?'已更新笔记':'已更新阅读记录');}catch(e){$('dialog-error').textContent=e.message;}finally{$('dialog-save').disabled=false;}};$('editor').showModal();}
async function refresh(){if(busy)return;busy=true;try{snapshot=await api('state');$('status').textContent=snapshot.state;$('status-dot').classList.toggle('live',snapshot.state==='正在阅读');$('current').textContent=snapshot.title||'好内容，值得慢慢读';$('pause').textContent=snapshot.paused?'继续计时':'暂停计时';if(document.activeElement!==$('idle'))$('idle').value=snapshot.idleMinutes;$('widget-visible').checked=snapshot.widgetVisible;$('data-path').textContent=snapshot.dataDirectory;const connected=snapshot.clients.some(c=>c.kind==='browser'&&Date.now()-Date.parse(c.seen)<45000);$('browser-status').textContent=connected?'已连接':'等待连接';$('browser-status').classList.toggle('connected',connected);window.dispatchEvent(new CustomEvent('reading-state',{detail:snapshot}));error(snapshot.saveError?'保存失败，计时已暂停。请检查数据目录的可用空间。':'');draw();}catch(e){$('status').textContent=window.RfBrowser?'记录服务暂不可用':'等待本地程序';$('status-dot').classList.remove('live');error(window.RfBrowser?e.message:token?'暂时无法连接，请确认右下角托盘中的阅读足迹正在运行。':'请从阅读足迹托盘打开，或在浏览器连接完成后重试。');}finally{busy=false;}}
async function mutate(path,data){try{await api(path,data);await refresh();}catch(e){error(e.message);}}
async function copy(s){try{await navigator.clipboard.writeText(s);toast('已复制');}catch{error('未能复制，请手动选中内容后复制。');}}
function native(message){if(window.chrome?.webview){window.chrome.webview.postMessage(message);return true;}return false;}
async function exportRecords(){try{if(window.RfBrowser){await window.RfDownload();return;}const r=await api('export/save',{});$('export-dialog').querySelector('h2').textContent='记录已导出';$('export-dialog').querySelector('.muted').textContent='已保存全部阅读记录与笔记，包含分类和修正后的时长。';$('export-path').textContent=r.path;$('copy-export').onclick=()=>copy(r.path);$('export-dialog').showModal();}catch(e){error(e.message);}}
document.querySelectorAll('[data-view]').forEach(b=>b.onclick=()=>changeView(b.dataset.view));
document.querySelectorAll('[data-period]').forEach(b=>b.onclick=()=>{period=b.dataset.period;document.querySelectorAll('[data-period]').forEach(x=>x.setAttribute('aria-pressed',String(x===b)));$('day-detail').textContent='';draw();});
$('date').onchange=()=>{if($('date').value)draw();};$('today').onclick=()=>{$('date').value=date(new Date());draw();};
['search','type-filter','topic-filter'].forEach(id=>$(id).addEventListener(id==='search'?'input':'change',draw));
$('pause').onclick=()=>snapshot&&mutate('pause',{paused:!snapshot.paused});$('idle').onchange=()=>mutate('settings',{idleMinutes:+$('idle').value});$('widget-visible').onchange=()=>mutate('widget',{visible:$('widget-visible').checked});
$('copy-key').onclick=()=>copy(token);$('copy-folder').onclick=()=>snapshot&&copy(snapshot.extensionDirectory);
$('open-extensions').onclick=()=>{if(!native('extensions')){copy('chrome://extensions/');toast('已复制扩展管理地址，请粘贴到地址栏打开');}};
$('pair').onclick=async()=>{try{const r=await api('pair/start',{});if(!native('open:'+r.url))window.open(r.url,'_blank','noopener');}catch(e){error(e.message);}};
$('export').onclick=()=>view==='notes'?window.openReadingReport():exportRecords();$('settings-export').onclick=exportRecords;$('close-export').onclick=()=>$('export-dialog').close();$('open-export-folder').onclick=()=>{if(!native('exports')&&snapshot)copy(snapshot.dataDirectory+'\\exports');};
window.readingApp={api,esc,toast,error,editor,native,copy,refresh};window.showNotes=()=>changeView('notes');window.showLibrary=()=>changeView('library');window.showWeread=()=>changeView('weread');
refresh();setInterval(()=>{if(!document.hidden)refresh();},2000);document.addEventListener('visibilitychange',()=>{if(!document.hidden)refresh();});
})();


(() => {
  const {api,esc,toast,refresh}=window.readingApp,$=id=>document.getElementById(id);
  const names={auto:'自动识别正文',include:'始终计入阅读',exclude:'不计入阅读'};let sig='';
  function render(rules){const next=JSON.stringify(rules);if(next===sig)return;sig=next;
    $('site-rules').innerHTML=Object.entries(rules).sort(([a],[b])=>a.localeCompare(b)).map(([host,mode])=>'<div class="site-rule-row"><strong>'+esc(host)+'</strong><span class="wr-fine">'+names[mode]+'</span><button class="text-button" data-site-edit="'+esc(host)+'">修改</button><button class="text-button" data-site-remove="'+esc(host)+'">移除</button></div>').join('');
    document.querySelectorAll('[data-site-edit]').forEach(b=>b.onclick=()=>{$('site-domain').value=b.dataset.siteEdit;$('site-mode').value=rules[b.dataset.siteEdit];$('site-domain').focus();});
    document.querySelectorAll('[data-site-remove]').forEach(b=>b.onclick=async()=>{try{const r=await api('site-rules',{host:b.dataset.siteRemove,mode:'remove'});render(r.rules);await refresh();toast('已移除，恢复上级网站规则或自动识别');}catch(e){$('site-rule-feedback').textContent=e.message;}});
  }
  addEventListener('reading-state',e=>render(e.detail.siteRules||{}));
  $('site-rule-form').onsubmit=async e=>{e.preventDefault();const button=e.submitter;button.disabled=true;try{const r=await api('site-rules',{host:$('site-domain').value,mode:$('site-mode').value});render(r.rules);$('site-domain').value='';$('site-rule-feedback').textContent='规则已保存。前台计时和阅读统计立即按新规则生效，原记录与笔记保留。';await refresh();}catch(e){$('site-rule-feedback').textContent=e.message;}finally{button.disabled=false;}};
})();
// Zotero 的连接单独检查；读取 PDF 的等待不会阻塞日常计时。
(() => {
  const {api}=window.readingApp,$=id=>document.getElementById(id);
  async function status(){try{const r=await api('zotero/status');$('zotero-status').textContent=r.configured?'已保存连接':'尚未连接';}catch{}}
  $('zotero-test').onclick=async()=>{const b=$('zotero-test');b.disabled=true;$('zotero-feedback').textContent='正在检查…';try{const r=await api('zotero/relay',{endpoint:'ping',payload:{}});if(!r.ok)throw Error(r.error);$('zotero-status').textContent='已连接';$('zotero-feedback').textContent='已连接 Zotero '+(r.zoteroVersion||'')+'，文献定位与批注可用。';}catch(e){$('zotero-feedback').textContent=e.message;}finally{b.disabled=false;}};
  $('zotero-pair-form').onsubmit=async e=>{e.preventDefault();try{await api('zotero/configure',{token:$('zotero-key').value.trim()});$('zotero-key').value='';await status();$('zotero-test').click();}catch(error){$('zotero-feedback').textContent=error.message;}};
  addEventListener('reading-view',e=>{if(e.detail==='settings')status();});
})();
