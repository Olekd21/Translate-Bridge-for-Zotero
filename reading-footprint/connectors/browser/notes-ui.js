(() => {
  if(globalThis.__readingNotesUI)return;
  globalThis.__readingNotesUI=true;
  let host;
  const ask=message=>chrome.runtime.sendMessage(message);
  chrome.runtime.onMessage.addListener((message,sender,respond)=>{
    if(message.type!=='note-feedback')return;
    host?.remove();host=document.createElement('div');host.style.cssText='all:initial;position:fixed;right:24px;bottom:24px;z-index:2147483647';
    const root=host.attachShadow({mode:'closed'}),box=document.createElement('section');
    const style=document.createElement('style');style.textContent='*{box-sizing:border-box}section{width:340px;max-width:calc(100vw - 48px);padding:18px 20px;border:1px solid #dfE8f5;border-radius:12px;background:#fff;color:#20304a;box-shadow:0 8px 32px #20304a20;font:13px/1.7 "Microsoft YaHei UI",sans-serif}header{display:flex;align-items:center;gap:9px}header strong{flex:1;font-weight:500}i{font-style:normal;color:#2874e8}p{font-size:12px;color:#7a879b;margin:7px 0 10px}button{font:inherit;cursor:pointer;border:0;background:#edf4ff;color:#2874e8;border-radius:6px;padding:6px 10px;margin-right:6px}button:disabled{opacity:.5}button.close{background:none;margin:0;color:#7a879b;padding:0 4px;font-size:20px}textarea{display:block;width:100%;height:100px;resize:vertical;border:1px solid #dce4ef;border-radius:6px;padding:9px;margin:10px 0;color:#20304a;font:inherit}textarea:focus{outline:2px solid #dceaff}';
    const header=document.createElement('header'),mark=document.createElement('i'),title=document.createElement('strong'),close=document.createElement('button');mark.textContent='✓';title.textContent=message.ok?(message.pending?'摘录已保存在浏览器':'摘录已保存'):'未能保存摘录';close.textContent='×';close.className='close';close.setAttribute('aria-label','关闭');close.onclick=()=>host.remove();header.append(mark,title,close);
    const detail=document.createElement('p');detail.textContent=message.error||(message.pending?'连接托盘后自动同步；请保留此扩展。':'原文与来源已记下，可以继续阅读。');box.append(header,detail);
    if(message.ok){
      const undo=document.createElement('button'),comment=document.createElement('button');undo.textContent='撤销';comment.textContent='写想法';
      undo.onclick=async()=>{try{undo.disabled=true;const r=await ask({type:'note-delete',id:message.id});if(!r.ok)throw Error(r.error);title.textContent='已撤销摘录';detail.textContent=r.pending?'撤销将在连接后同步。':'这条摘录已移除。';undo.remove();comment.remove();}catch(e){detail.textContent=e.message;undo.disabled=false;}};
      comment.onclick=()=>{comment.disabled=true;const input=document.createElement('textarea'),save=document.createElement('button');input.placeholder='这一段，让你想到什么？';input.maxLength=20000;input.setAttribute('aria-label','我的想法');save.textContent='保存想法';box.append(input,save);input.focus();save.onclick=async()=>{try{save.disabled=true;const r=await ask({type:'note-comment',id:message.id,comment:input.value});if(!r.ok)throw Error(r.error);title.textContent='想法已保存';detail.textContent=r.pending?'连接托盘后自动同步。':'与原文分开保存，方便以后回顾。';input.remove();save.remove();}catch(e){detail.textContent=e.message;save.disabled=false;}};};
      box.append(undo,comment);
    }
    root.append(style,box);document.documentElement.append(host);respond({ok:true});
  });
})();
