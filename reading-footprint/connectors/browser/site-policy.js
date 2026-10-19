// 与本机规则使用相同的域名边界：example.com 覆盖其子域，不匹配 notexample.com。
globalThis.ReadingSitePolicy = {
  defaults: {'xiaohongshu.com':'exclude','xhslink.com':'exclude'},
  host(value) { try { const u=new URL(value); return /^https?:$/.test(u.protocol)?u.hostname.toLowerCase().replace(/\.$/,''):''; } catch { return ''; } },
  mode(url,rules,site='') {
    const host=this.host(url),matches=d=>host===d||host.endsWith('.'+d);
    if(site==='微信读书'||matches('weread.qq.com'))return 'official';
    const key=Object.keys(rules||this.defaults).filter(matches).sort((a,b)=>b.length-a.length)[0];
    return key?(rules||this.defaults)[key]:'auto';
  },
  ruleHost(url) { const host=this.host(url);return host.replace(/^www\./,''); }
};
