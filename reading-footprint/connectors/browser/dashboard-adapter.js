// 同一套界面调用浏览器中的持久化服务，不要求 localhost 或桌面程序。
const originalView=new URLSearchParams(location.search).get('view')||'overview';
window.RfApi=async(route,body)=>{const r=await chrome.runtime.sendMessage({type:'rf:api',route,body});if(!r?.ok)throw Error(r?.error||'浏览器记录服务未就绪');return r.data;};
window.RfBrowser=true;
const download=async(name,content,type)=>{const url=URL.createObjectURL(new Blob([content],{type}));try{await chrome.downloads.download({url,filename:name,saveAs:true});}finally{setTimeout(()=>URL.revokeObjectURL(url),60000);}};
window.RfDownload=async()=>{const data=await window.RfApi('export');await download('阅读足迹-'+new Date().toISOString().slice(0,10)+'.json',JSON.stringify(data,null,2),'application/json');};
window.RfReport=async selection=>{const r=await window.RfApi('report/save',selection);await chrome.tabs.create({url:chrome.runtime.getURL('report.html?id='+r.id)});};
addEventListener('DOMContentLoaded',()=>{
 const $=id=>document.getElementById(id);
 $('browser-status').closest('.settings-block').hidden=true;
 $('widget-visible').closest('label').hidden=true;
 $('ai-access-create').closest('details').hidden=true;
 const hint=document.createElement('p');hint.className='wr-fine';hint.textContent='记录保存在此浏览器。桌面软件可选，用于托盘、小浮窗和本机只读 API；浏览器关闭后暂停记录与自动更新。';$('data-path').before(hint);
 document.querySelector('footer').textContent='关闭此页仍会记录 · 仅在浏览器运行且阅读页处于前台时计时';
 const connection=document.createElement('button');connection.className='quiet';connection.textContent='文献插件与可选桌面连接';connection.onclick=()=>chrome.tabs.create({url:chrome.runtime.getURL('translate/options.html')});$('settings-export').after(connection);
 document.querySelector(`[data-view="${['overview','notes','settings','library','weread'].includes(originalView)?originalView:'overview'}"]`)?.click();
});
