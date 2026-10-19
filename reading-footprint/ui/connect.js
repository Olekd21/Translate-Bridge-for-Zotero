(() => {
const ticket=location.hash.slice(1);history.replaceState(null,'','/connect');
const button=document.getElementById('confirm'),result=document.getElementById('result');let timer;
if(!ticket){button.disabled=true;result.textContent='请在阅读足迹的设置或托盘菜单中重新点击“连接浏览器”。';}
button.onclick=()=>{button.disabled=true;result.textContent='正在连接…';window.postMessage({type:'reading-footprint-connect',ticket},location.origin);timer=setTimeout(()=>{result.textContent='尚未找到扩展。请先安装扩展，再刷新连接链接。';button.disabled=false;},6000);};
window.addEventListener('message',e=>{if(e.source!==window||e.origin!==location.origin||e.data?.type!=='reading-footprint-connected')return;clearTimeout(timer);result.textContent=e.data.ok?'连接成功，打开文章就能开始记录。可以关闭此页了。':e.data.error||'连接失败，请从阅读足迹重新连接。';button.textContent=e.data.ok?'已连接':'重新尝试';button.disabled=!!e.data.ok;});
})();
