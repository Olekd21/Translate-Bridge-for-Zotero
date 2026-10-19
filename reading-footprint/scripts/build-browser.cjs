// 输入现有蓝白界面，生成扩展内页面；无网络、无依赖安装。
const fs=require('fs'),path=require('path'),root=path.resolve(__dirname,'..'),dest=path.join(root,'connectors/browser/dashboard');fs.mkdirSync(dest,{recursive:true});
for(const name of ['index.html','app.js','style.css','weread-view.js','notes.js','ai.js','weread.js','library.js']){
 let s=fs.readFileSync(path.join(root,'ui',name),'utf8');
 s=s.replaceAll('src="/brand.svg"','src="brand.svg"');
 if(name==='index.html')s=s.replaceAll('href="/','href="').replaceAll('src="/','src="').replace('href=""','href="index.html"').replace('<script src="weread-view.js">','<script src="../dashboard-adapter.js"></script><script src="weread-view.js">').replace('使用 Windows 为当前用户加密保存','加密保存在此浏览器').replace('正在连接本机…','正在读取记录…');
 if(name==='notes.js')s=s.replace('生成 PDF，同时保留可打开的 HTML。','可下载 HTML，或通过打印保存 PDF。');
 fs.writeFileSync(path.join(dest,name),s);
}
fs.copyFileSync(path.join(root,'assets/reading-footprint-blue.svg'),path.join(dest,'brand.svg'));
