window.addEventListener('message',event=>{
if(event.source!==window||event.origin!=='http://127.0.0.1:47831'||event.data?.type!=='reading-footprint-connect'||!/^([a-f0-9]{48})$/.test(event.data.ticket||''))return;
chrome.runtime.sendMessage({type:'pair',ticket:event.data.ticket}).then(result=>window.postMessage({type:'reading-footprint-connected',ok:!!result?.ok,error:result?.error},location.origin)).catch(()=>window.postMessage({type:'reading-footprint-connected',ok:false,error:'扩展已更新，请从阅读足迹重新连接。'},location.origin));
});
