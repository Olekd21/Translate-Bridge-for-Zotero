(() => {
  'use strict';
  const {api,esc,toast,copy,native}=window.readingApp,$=id=>document.getElementById(id);
  let job=null,poll=null,submitting=false,returnToNotes=false,tracking=0;
  const filters=()=>({...window.readingNoteSelection()});
  const feedback=(id,error)=>{$(id).textContent=error.message||String(error);$(id).hidden=false;};
  function busy(){const running=job?.State==='running';$('ai-open').disabled=submitting;$('ai-open').textContent=running?($('ai-workspace').hidden?'查看进度':'解读中…'):submitting?'正在准备…':'AI 解读';$('ai-history').disabled=submitting||running;}
  function openSettings(){returnToNotes=true;document.querySelector('[data-view="settings"]').click();$('ai-settings').scrollIntoView({block:'start'});$('ai-endpoint').focus({preventScroll:true});}
  async function settings(){const s=await api('ai/settings');$('ai-endpoint').value=s.endpoint;$('ai-model').value=s.model;$('ai-key').value='';$('ai-key').placeholder=s.configured?'已保存；留空沿用原 Key':'仅在本机加密保存';$('ai-config-status').textContent=s.configured?'已配置':'未配置';$('ai-access-status').textContent=s.readerEnabled?'本机只读接口已开启':'本机只读接口未开启';return s;}
  addEventListener('reading-view',e=>{if(e.detail==='settings')settings().catch(e=>feedback('ai-config-feedback',e));});
  $('ai-config-form').onsubmit=async e=>{e.preventDefault();const button=e.target.querySelector('button');button.disabled=true;try{await api('ai/settings',{endpoint:$('ai-endpoint').value,model:$('ai-model').value,key:$('ai-key').value});await settings();$('ai-config-feedback').textContent='配置已保存。';if(returnToNotes){returnToNotes=false;window.showNotes();toast('配置已保存，点击 AI 解读即可开始。');}}catch(error){feedback('ai-config-feedback',error);}finally{button.disabled=false;}};
  $('ai-access-create').onclick=async()=>{try{const r=await api('ai/access',{action:'rotate'});$('ai-access-result').hidden=false;$('ai-access-example').value='阅读足迹本机只读 API\n基础地址：'+location.origin+'\n认证头：Authorization: Bearer '+r.key+'\nGET /api/ai/books：读物目录\nPOST /api/ai/notes：JSON {"paperId":"","start":"","end":"","query":"","source":"","offset":0,"limit":50}\n分页：使用返回的 nextOffset 和 revision 继续读取。此密钥不能改写数据或调用 AI。';await settings();}catch(e){feedback('ai-access-status',e);}};
  $('ai-access-disable').onclick=async()=>{try{await api('ai/access',{action:'disable'});$('ai-access-example').value='';$('ai-access-result').hidden=true;await settings();}catch(e){feedback('ai-access-status',e);}};
  $('ai-access-copy').onclick=()=>copy($('ai-access-example').value);
  async function history(){const r=await api('ai/history');$('ai-history').hidden=!r.items.length;$('ai-history').innerHTML='<option value="">历史解读</option>'+r.items.map(x=>'<option value="'+esc(x.Id)+'">'+esc(new Date(x.CreatedAt).toLocaleDateString('zh-CN')+' · '+x.title+' · '+x.count+' 条'+(x.state==='done'?'':' · 未完成'))+'</option>').join('');if(job&&!$('ai-workspace').hidden)$('ai-history').value=job.Id;return r.items;}
  addEventListener('reading-view',async e=>{if(e.detail!=='notes')return;try{const items=await history(),active=items.find(x=>x.state==='running');if(active&&!submitting&&job?.Id!==active.Id){$('ai-workspace').hidden=false;await track(active.Id);}}catch(e){feedback('ai-feedback',e);}});
  $('ai-open').onclick=async()=>{
    if(submitting)return;if(job?.State==='running'){$('ai-workspace').hidden=false;busy();$('ai-workspace').scrollIntoView({block:'nearest'});return;}
    const selection=filters();submitting=true;busy();$('ai-feedback').hidden=true;
    try{
      const config=await api('ai/settings');if(!config.configured){openSettings();return;}
      // 点击时固定本页筛选，预览仅作一致性校验；不增加第二步确认。
      const preview=await api('ai/preview',selection);
      if(JSON.stringify(selection)!==JSON.stringify(filters()))throw Error('筛选已改变，请点击 AI 解读处理新的范围。');
      if(!preview.count)throw Error('当前范围没有笔记，请调整筛选。');
      const r=await api('ai/start',{...selection,fingerprint:preview.fingerprint});
      $('ai-workspace').hidden=false;render(r);await track(r.Id);
    }catch(e){feedback('ai-feedback',e);}finally{submitting=false;busy();}
  };
  $('ai-close').onclick=()=>{$('ai-workspace').hidden=true;$('ai-history').value='';busy();};
  $('ai-cancel').onclick=async()=>{const id=job?.Id;$('ai-cancel').disabled=true;try{await api('ai/cancel',{});if(job?.Id===id)await track(id);}catch(e){feedback('ai-progress',e);$('ai-cancel').disabled=false;}};
  function render(r){const previous=job;job=r;const running=r.State==='running';$('ai-cancel').hidden=!running;if(previous?.Id!==r.Id||!running)$('ai-cancel').disabled=false;busy();$('ai-copy').hidden=!r.Text;$('ai-result').hidden=!r.Text;$('ai-source-help').hidden=!r.Text;
    const titles=[...new Set((r.sources||[]).map(n=>n.Title))],f=r.Filter||{},start=f.Start||'不限',end=f.End||'不限';
    $('ai-scope-label').textContent=(titles.length===1?titles[0]:titles.length+' 本读物')+' · '+r.count+' 条笔记'+(f.Start||f.End?' · '+start+' 至 '+end:'')+(f.Query?' · 关键词：'+f.Query:'');
    $('ai-progress').textContent=running?'已完成 '+r.Completed+' / '+r.Total+' 步 · 可继续阅读，结果会自动保存':r.State==='done'?r.Model+' · '+new Date(r.CreatedAt).toLocaleString('zh-CN'):'未完成 · '+(r.Error||'请稍后重新解读');
    const known=new Map((r.sources||[]).map(n=>[n.reference,n]));
    $('ai-result').innerHTML=esc(r.Text||'').replace(/\[ref:(\d+)\]/g,(label,num)=>known.has(Number(num))?'<button class="ai-citation" data-ref="'+num+'" aria-label="查看出处 '+num+'">'+num+'</button>':'<span class="muted">[出处待核对]</span>');
    $('ai-result').querySelectorAll('[data-ref]').forEach(b=>b.onclick=()=>showSource(known.get(Number(b.dataset.ref))));
  }
  function showSource(n){const d=document.createElement('dialog');d.className='ai-source-dialog';d.innerHTML='<div class="dialog-heading"><h2>'+esc(n.Title)+'</h2><button class="icon-button" aria-label="关闭">×</button></div><p class="wr-fine">生成时的原笔记 · '+esc(n.Chapter||'')+'</p><blockquote>'+esc(n.Quote||'未提供原文划线')+'</blockquote>'+(n.Translation?'<h3>已有译文</h3><p>'+esc(n.Translation)+'</p>':'')+(n.ExternalComment?'<h3>来源中的批注或想法</h3><p>'+esc(n.ExternalComment)+'</p>':'')+(n.Comment?'<h3>我的补充</h3><p>'+esc(n.Comment)+'</p>':'')+'<div class="button-row"><button class="secondary" data-original>打开原文</button><button class="quiet" data-book>查看这本读物的笔记</button></div>';document.body.append(d);d.querySelector('.icon-button').onclick=()=>d.close();d.onclose=()=>d.remove();const original=d.querySelector('[data-original]');original.disabled=!/^https?:\/\//.test(n.Url||'');original.onclick=()=>{if(!native('source:'+n.Url))window.open(n.Url,'_blank','noopener');};d.querySelector('[data-book]').onclick=()=>{d.close();window.showReadingNotes(n.PaperId);};d.showModal();}
  async function track(id){clearTimeout(poll);const serial=++tracking;try{const r=await api('ai/result',{id});if(serial!==tracking)return;render(r);if(r.State==='running')poll=setTimeout(()=>track(id),1500);else await history();}catch(e){if(serial===tracking){feedback('ai-progress',e);if(job?.State==='running')poll=setTimeout(()=>track(id),4000);}}}
  $('ai-history').onchange=()=>{const id=$('ai-history').value;if(id){$('ai-workspace').hidden=false;$('ai-feedback').hidden=true;track(id);}};
  $('ai-copy').onclick=()=>{if(!job)return;const refs=[...new Set([...job.Text.matchAll(/\[ref:(\d+)\]/g)].map(m=>Number(m[1])))];copy('AI 阅读回顾\n'+job.Text+'\n\n出处\n'+refs.map(ref=>{const n=(job.sources||[]).find(n=>n.reference===ref);return n?'['+ref+'] '+n.Title+'\n'+(n.Url||'')+'\n'+n.Quote:'['+ref+'] 出处待核对';}).join('\n\n'));};
})();
