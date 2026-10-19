// 本地提取标题与书目信息；不上传或保存正文。分类为可修改的建议。
(() => {
  const clean = (value, limit = 300) => String(value || '').replace(/\s+/g, ' ').trim().slice(0, limit);
  const list = value => (Array.isArray(value) ? value : [value]).filter(Boolean);
  const names = value => list(value).map(v => clean(typeof v === 'object' ? v.name : v)).filter(Boolean);
  function extract(doc = document, address = location.href) {
    const url = new URL(address), meta = new Map();
    for (const element of doc.querySelectorAll('meta[name],meta[property]')) {
      const key = (element.getAttribute('name') || element.getAttribute('property')).toLowerCase();
      if (!meta.has(key)) meta.set(key, []);
      meta.get(key).push(clean(element.content, 1800));
    }
    const m = (...keys) => keys.map(key => meta.get(key)?.[0]).find(Boolean) || '';
    const nodes = [];
    function visit(value, depth = 0) {
      if (!value || typeof value !== 'object' || depth > 6) return;
      if (Array.isArray(value)) { value.slice(0, 30).forEach(v => visit(v, depth + 1)); return; }
      nodes.push(value);
      // 只沿页面主体展开，不把推荐列表中的一本书误认成正在阅读的书。
      for (const key of ['@graph', 'mainEntity']) visit(value[key], depth + 1);
    }
    for (const script of [...doc.querySelectorAll('script[type="application/ld+json"]')].slice(0, 20)) {
      if (script.textContent.length > 300000) continue;
      try { visit(JSON.parse(script.textContent)); } catch { /* 损坏的站点元数据不阻断其他识别方式。 */ }
    }
    const hasType = (node, expression) => list(node['@type']).some(v => expression.test(String(v)));
    const book = nodes.find(n => hasType(n, /^(Book|Audiobook)$/i));
    const article = nodes.find(n => hasType(n, /^(ScholarlyArticle|NewsArticle|Article|BlogPosting|Report)$/i));
    const node = book || article || {};
    const visible = element => !!element && element.getClientRects().length > 0 && getComputedStyle(element).visibility !== 'hidden';
    const text = selector => clean([...doc.querySelectorAll(selector)].find(visible)?.textContent);
    const weread = url.hostname === 'weread.qq.com';
    const reader = weread && /^\/web\/reader\//.test(url.pathname);
    const title = clean(m('citation_title') || node.headline || node.name || m('og:title', 'dc.title', 'twitter:title') || text('article h1,main h1,h1') || doc.title);
    const rawDoi = m('citation_doi', 'dc.identifier.doi', 'prism.doi', 'doi', 'dc.identifier');
    const doi = rawDoi.replace(/^(?:https?:\/\/(?:dx\.)?doi\.org\/|doi:\s*)/i, '').trim();
    const validDoi = /^10\.\d{4,9}\/\S+$/i.test(doi) ? doi : '';
    const authors = [...new Set([...(meta.get('citation_author') || []), ...names(node.author), ...names(m('author', 'dc.creator'))])].slice(0, 12);
    const keywords = [...new Set([...list(node.keywords).flatMap(v => String(v).split(/[,;，；]/)), ...m('keywords', 'news_keywords').split(/[,;，；]/)].map(v => clean(v, 80)).filter(Boolean))].slice(0, 16);
    const section = clean(node.articleSection || m('article:section', 'prism.section'));
    const description = clean(node.description || m('description', 'og:description', 'dc.description'), 1800);
    const typeHint = m('dc.type', 'citation_article_type');
    const video = /video|视频/i.test(typeHint) || nodes.some(n => hasType(n, /^VideoObject$/i)) && !article;
    const scholarly = hasType(node, /^ScholarlyArticle$/i) || /originalpaper|research article|review article/i.test(typeHint) || Boolean(m('citation_title') && (m('citation_journal_title', 'citation_pmid') || validDoi));
    const structuredArticle = Boolean(article || m('og:type') === 'article');
    const body = doc.querySelector('article,[itemprop="articleBody"]');
    const bodyEnough = !!body && (body.innerText || '').trim().length >= 350 && !!text('article h1,main h1,h1');
    let contentType = video ? '视频' : book || m('og:type') === 'book' ? '图书' : scholarly ? '论文' : structuredArticle ? '文章' : bodyEnough ? '文章' : '未识别';
    const magazine = /(^|\.)quantamagazine\.org$|(^|\.)smithsonianmag\.com$/.test(url.hostname);
    if (contentType === '文章' && magazine) contentType = '杂志文章';
    let eligible = Boolean(title && ['论文', '文章', '杂志文章'].includes(contentType));
    let reason = contentType === '未识别' ? '未找到明确的阅读内容，可手动添加。' : video ? '这是视频页面，不自动计入阅读。' : '已识别，返回前台阅读时计时。';
    if (contentType === '图书') {
      // 书籍简介可识别书名，但只有实际阅读画布出现才自动计时。
      eligible = reader && [...doc.querySelectorAll('.wr_canvasContainer canvas')].some(element => {
        const rect = element.getBoundingClientRect();
        return visible(element) && rect.width > 0 && rect.height > 0 && rect.top < innerHeight && rect.bottom > 0 && rect.left < innerWidth && rect.right > 0;
      });
      reason = eligible ? '已进入微信读书阅读页。' : '已识别书籍；进入正文后再计时。';
    }
    if (weread && !reader) { eligible = false; if (!book) contentType = '未识别'; reason = '书城或书架不计入阅读。'; }
    const blocked = /^(Just a moment|Access denied|Page not found|404|安全验证|访问验证)/i.test(doc.title);
    if (blocked) { eligible = false; contentType = '未识别'; reason = '页面尚未正常打开，暂不识别。'; }
    const siteCategories = weread ? keywords.filter(v => /^(历史|文学|社会|政治|经济|艺术|哲学|心理|科学|医学|计算机)[-—·]/.test(v)) : section && !/originalpaper|article|news/i.test(section) ? [section] : [];
    const topics = [];
    const subjectText = siteCategories.length ? siteCategories.join(' ') : [title, section, ...keywords, description].join(' ');
    const rules = [
      ['心血管', /心血管|心脏|心肌|cardiovasc|\bcardiac\b|\bheart\b/i],
      ['医学', /医学|医疗|疾病|clinical|\bdisease\b|\bmedical\b|coronavirus/i],
      ['生命科学', /生物|神经|基因|cell biology|\bbiology\b|neuro|genom|octop|evolution/i],
      ['历史', /历史|\bhistory\b|\bhistorical\b/i],
      ['文学', /文学|\bliterature\b|\bpoetry\b/i],
      ['科技', /科技|计算机|人工智能|computer|artificial intelligence|quantum/i],
      ['心理学', /心理|psycholog/i],
      ['经济', /经济|金融|econom|finance/i]
    ];
    for (const [label, pattern] of rules) if (pattern.test(subjectText)) topics.push(label);
    const source = weread ? '微信读书' : m('og:site_name', 'citation_journal_title') || clean(node.isPartOf?.name) || url.hostname;
    return {title:contentType === '未识别' ? '' : title, authors, doi:validDoi, isbn:clean(node.isbn, 40), source, contentType, topics:contentType === '未识别' ? [] : topics.slice(0, 3), siteCategories, eligible, reason, evidence:book || article ? '网页结构化信息' : scholarly ? '期刊书目信息' : structuredArticle ? '网页文章标签' : bodyEnough ? '正文结构，建议确认' : '无明确依据', chapter:reader ? text('.readerChapterTitle,.reader_chapter_title') : ''};
  }
  globalThis.ReadingRecognizer = {extract};
})();
