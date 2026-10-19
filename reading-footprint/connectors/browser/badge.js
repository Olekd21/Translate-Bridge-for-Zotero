// 工具栏只有一个状态汇总，计时刷新不会覆盖待同步数量。
let work=Promise.resolve();
export function refreshBadge(){
  const next=work.then(async()=>{
    const [local,session]=await Promise.all([chrome.storage.local.get(['outbox','noteOutbox']),chrome.storage.session.get(['connection','tracking'])]);
    const pending=(local.outbox||[]).length+(local.noteOutbox||[]).length;
    const offline=Boolean(session.connection&&!['已连接本机','浏览器独立运行'].includes(session.connection));
    // 待同步是保存状态，不是未读消息；数量放到菜单，不长期遮住图标。
    const text=offline?'!':session.tracking?'读':'';
    const details=[session.tracking,session.connection,pending?`${pending} 条记录待同步（点击扩展查看）`:''].filter(Boolean);
    await chrome.action.setBadgeText({text});
    await chrome.action.setBadgeBackgroundColor({color:offline?'#ba5262':'#2874e8'});
    await chrome.action.setTitle({title:['阅读足迹',...details].join('\n')});
  });work=next.catch(()=>{});return next;
}
chrome.storage.onChanged.addListener((c,area)=>{
  if(area==='local'&&(c.outbox||c.noteOutbox)||area==='session'&&(c.connection||c.tracking))void refreshBadge().catch(()=>{});
});
void refreshBadge().catch(()=>{});
