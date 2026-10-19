import './background.js';
import './translate/background.js';
import './migration.js';
import './desktop-link.js';
import {engine} from './engine-client.js';
// 只有扩展自己的页面能管理阅读数据库；内容脚本不能调用迁移或读取凭据。
const allowed=/^(state|notes(?:\/(save|edit|delete))?|library|pause|settings|site-rules|paper\/edit|session\/(edit|delete)|export|report\/(selection|save|get)|ai\/(settings|preview|start|result|cancel|history|books|notes)|weread\/(state|config|disconnect|start|cancel|commit|schedule|period)|zotero\/(status|configure|relay))$/;
chrome.runtime.onMessage.addListener((m,sender,reply)=>{
 if(m.type!=='rf:api')return;
 if(!sender.url?.startsWith(chrome.runtime.getURL(''))||!allowed.test(m.route||'')){reply({ok:false,error:'此页面无权访问阅读数据'});return;}
 engine(m.route,m.body).then(async data=>{if(m.route==='site-rules'&&data.rules)await chrome.storage.local.set({siteRules:data.rules});reply({ok:true,data});}).catch(e=>reply({ok:false,error:e.message,retryable:e.retryable}));return true;
});
