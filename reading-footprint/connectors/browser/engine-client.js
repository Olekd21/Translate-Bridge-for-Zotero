let creating;
export async function engine(route,body){
 const contexts=await chrome.runtime.getContexts({contextTypes:['OFFSCREEN_DOCUMENT']});
 if(!contexts.length){if(!creating)creating=chrome.offscreen.createDocument({url:'engine-host.html',reasons:['WORKERS'],justification:'Run the reading database and cancellable WeRead/AI jobs in a dedicated worker, independently of the desktop application.'}).finally(()=>creating=null);await creating;}
 const r=await chrome.runtime.sendMessage({target:'rf-engine',route,body});if(!r?.ok)throw Object.assign(Error(r?.error||'浏览器记录服务未能返回结果'),{retryable:r?.retryable});return r.data;
}
export async function openDashboard(view='overview'){await chrome.tabs.create({url:chrome.runtime.getURL('dashboard/index.html?view='+encodeURIComponent(view||'overview'))});return {ok:true};}
