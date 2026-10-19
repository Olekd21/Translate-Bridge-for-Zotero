// 后台文档只管理 Web Worker，不读取网页，也不展示窗口。
const worker=new Worker('engine.js',{type:'module'}),pending=new Map();
worker.onmessage=e=>{const p=pending.get(e.data.id);if(p){pending.delete(e.data.id);p(e.data.response);}};
chrome.runtime.onMessage.addListener((m,sender,reply)=>{if(m.target!=='rf-engine'||sender.id!==chrome.runtime.id||sender.tab)return;const id=crypto.randomUUID();pending.set(id,reply);worker.postMessage({id,route:m.route,body:m.body});return true;});
setInterval(()=>{chrome.runtime.sendMessage({type:'refresh'}).catch(()=>{});chrome.runtime.sendMessage({type:'rf:desktop-pump'}).catch(()=>{});},2000);
worker.onerror=()=>{for(const reply of pending.values())reply({ok:false,error:'记录服务异常，请重新加载扩展；已保存的数据保留。',retryable:false});pending.clear();};
