// 真实 Chromium + 隔离网页，复现宿主网站的 dialog 样式覆盖，不连接用户文库。
const fs=require('fs'),path=require('path'),assert=require('assert/strict');
const {chromium}=require('playwright');
const root=path.resolve(__dirname,'..'),out=path.join(root,'output/playwright/reader-visibility-160-'+Date.now());
fs.mkdirSync(out,{recursive:true});process.env.TEMP=process.env.TMP=out;
const probe=process.argv.includes('--probe'),checks=[],errors=[];
(async()=>{const browser=await chromium.launch({headless:true});try{
 const page=await browser.newPage({viewport:{width:1366,height:768},reducedMotion:'reduce'});page.on('pageerror',e=>errors.push(e.message));
 await page.route('https://reader-fixture.example/**',r=>r.fulfill({contentType:'text/html',body:'<!doctype html><title>Reading dialog visibility</title><style>body{font:20px/1.8 Arial;padding:48px;max-width:640px}</style><p id="quote">Careful reading connects evidence with the questions that matter to us.</p>'}));
 await page.goto('https://reader-fixture.example/article');
 await page.evaluate(()=>{const storage={},listeners=[];globalThis.chrome={storage:{local:{get:async defaults=>({...defaults,...storage}),set:async d=>Object.assign(storage,d)}},runtime:{id:'fixture',getManifest:()=>({version:'1.6.0'}),onMessage:{addListener:fn=>listeners.push(fn)},sendMessage:async m=>m.type==='paperbridge:list-annotations'?{ok:true,annotations:[]}:{ok:true}}};});
 await page.addStyleTag({path:path.join(root,'connectors/browser/translate/content.css')});
 await page.addScriptTag({path:path.join(root,'connectors/browser/translate/content.js')});
 const reader=page.locator('.pb-reader');
 assert.equal(await reader.isVisible(),false);checks.push('closed reader is hidden on an ordinary page');
 // 一些网站的全局 HTML 元素重置覆盖浏览器默认 dialog 隐藏样式。
 await page.addStyleTag({content:'dialog {display:block}'});
 const observation=await reader.evaluate(el=>({open:el.open,display:getComputedStyle(el).display,title:el.querySelector('h2').textContent,content:el.querySelector('.pb-reader-content').textContent,visible:!!el.getClientRects().length}));
 if(probe){await page.screenshot({path:path.join(out,'before.png')});fs.writeFileSync(path.join(out,'probe.json'),JSON.stringify(observation,null,2));console.log(JSON.stringify({out,observation}));return;}
 assert.equal(observation.visible,false,JSON.stringify(observation));checks.push('host dialog display reset cannot expose a closed empty reader');
 await page.addStyleTag({content:'dialog {display:flex!important}'});
 assert.equal(await reader.isVisible(),false);checks.push('host important display reset cannot expose closed reader');
 await page.locator('#quote').evaluate(el=>{const r=document.createRange();r.selectNodeContents(el);getSelection().removeAllRanges();getSelection().addRange(r);el.dispatchEvent(new MouseEvent('mouseup',{bubbles:true}));});
 await page.locator('.pb-selection-button').click();await page.locator('.pb-note').fill('保留这段未保存的草稿');
 assert((await page.locator('.pb-kicker').innerText()).includes('1.6.0'));checks.push('sidebar reports the installed manifest version');
 await page.locator('[aria-label="放大我的笔记"]').click();
 assert.equal(await reader.evaluate(el=>el.open),true);assert.equal(await reader.locator('h2').innerText(),'我的笔记');
 assert.equal(await reader.locator('.pb-note').inputValue(),'保留这段未保存的草稿');
 await reader.locator('.pb-note').fill('放大后修改，收起仍保留');await page.screenshot({path:path.join(out,'expanded.png')});
 await reader.locator('.pb-reader-close').click();assert.equal(await reader.isVisible(),false);assert.equal(await page.locator('.pb-dock .pb-note').inputValue(),'放大后修改，收起仍保留');checks.push('enlarge shows content and close restores the same editor and draft');
 await page.locator('[aria-label="放大原文"]').click();assert(await reader.locator('.pb-source').isVisible());await page.keyboard.press('Escape');assert.equal(await reader.isVisible(),false);checks.push('source enlargement and Escape leave no white overlay');
 await page.screenshot({path:path.join(out,'closed.png')});assert.deepEqual(errors,[]);
 fs.writeFileSync(path.join(out,'result.json'),JSON.stringify({checks,errors},null,2));console.log(JSON.stringify({passed:checks.length,out}));
}finally{await browser.close();}})().catch(e=>{console.error(e);process.exitCode=1;});
