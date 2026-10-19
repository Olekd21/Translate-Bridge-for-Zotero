# 阅读足迹 · 译桥（Reading Footprint / Translate Bridge）

**记录网页阅读，把划线、想法和 Zotero 文献批注放在一起。Chrome 可独立运行，桌面托盘可选。**

[下载最新版本](https://github.com/Olekd21/Translate-Bridge-for-Zotero/releases/latest) · [安装与使用](reading-footprint/README.md) · [1.6.0 更新说明](docs/RELEASE-1.6.0.md) · [反馈问题](https://github.com/Olekd21/Translate-Bridge-for-Zotero/issues)

## 当前版本：1.6.0

- 前台网页阅读计时、读物归档、选中文字右键摘录、笔记筛选及设计手记导出。
- Google 整页翻译阅读与 Zotero PDF 定位、高亮、译文、文章笔记集成。
- 微信读书官方记录、书架和划线导入，近期增量同步；微信读书网页不重复计时。
- AI 解读一个按钮，使用当前筛选；1500 字以内，按信息量决定篇幅，保留出处。
- Windows 桌面软件可选，提供托盘、浮窗和本机只读 HTTP API。
- 修复网页样式覆盖造成的空白放大窗，统一侧栏版本显示。

## 安装

下载 Release 中的 Chrome ZIP，解压后在 `chrome://extensions` 开启开发者模式并加载。点击图标 →「查看我的阅读」。需要 Zotero 批注时，再安装随附 XPI 并完成本机配对；需要托盘时再安装 Windows EXE。

已有扩展请覆盖原目录并重新加载，不要直接卸载。更新后刷新已经打开的网页。详情与数据备份说明见[使用说明](reading-footprint/README.md)。

## 源码

`reading-footprint/` 是 1.6.0 合并版的完整源码及构建入口，含浏览器、Zotero 和可选 Windows 桌面程序。该目录可独立构建，不依赖开发者电脑的项目目录。原 `packages/`、`scripts/` 和旧文档保留供历史版本维护。

```powershell
cd reading-footprint
npm ci
npm run build:browser
npm run build:zotero
./scripts/build.ps1 -Tag 1.6.0
./scripts/build-setup.ps1 -Tag 1.6.0
```

需要 Windows、Node.js 22+、Python 3 和 WebView2 Runtime。默认在本机保存数据；没有阅读足迹账号、好友或跨设备云同步。AI 只有在主动点击后才向所配置的 API 发送筛选后的笔记。
