using System;
using System.Linq;
using System.Text;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;
using Microsoft.Win32;

namespace ReadingFootprint {
    public static class Runtime {
        public static int Port=47831;
        public static string Origin { get { return "http://127.0.0.1:"+Port; } }
        public static string Name(string name) { return "Local\\ReadingFootprint"+name+(Port==47831?"":"-"+Port); }
    }
    public static class Native {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput data);
        [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll")] static extern bool SwitchDesktop(IntPtr desktop);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Time; }
        public static string ForegroundProcess() {
            try { uint id; GetWindowThreadProcessId(GetForegroundWindow(), out id); return Process.GetProcessById((int)id).ProcessName.ToLowerInvariant(); }
            catch { return ""; }
        }
        public static double IdleSeconds() {
            var info = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
            return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.Time) / 1000.0 : 999999;
        }
        public static bool DesktopLocked() {
            IntPtr desktop = OpenInputDesktop(0, false, 0x0100);
            if (desktop == IntPtr.Zero) return true;
            try { return !SwitchDesktop(desktop); } finally { CloseDesktop(desktop); }
        }
    }
    public class LocalServer : IDisposable {
        TcpListener listener;
        readonly Func<string, string, string, Tuple<int, string, byte[]>> handler;
        readonly string token;
        readonly Func<string,string,string,bool> readerAuthorization;
        volatile bool running = true;
        public LocalServer(string token, Func<string, string, string, Tuple<int, string, byte[]>> handler, Func<string,string,string,bool> readerAuthorization=null) {
            this.token = token; this.handler = handler; this.readerAuthorization=readerAuthorization;
            listener = new TcpListener(IPAddress.Loopback, Runtime.Port);
            listener.Start(16);
            var thread = new Thread(Accept) { IsBackground = true }; thread.Start();
        }
        void Accept() {
            while (running) {
                try { var client = listener.AcceptTcpClient(); ThreadPool.QueueUserWorkItem(delegate { Serve(client); }); }
                catch { if (running) Thread.Sleep(100); }
            }
        }
        void Serve(TcpClient client) {
            using (client) {
                client.ReceiveTimeout = 4000; client.SendTimeout = 4000;
                try {
                    using (var stream = client.GetStream()) {
                        var bytes = new List<byte>();
                        while (bytes.Count < 16384) {
                            int value = stream.ReadByte(); if (value < 0) return; bytes.Add((byte)value);
                            int n = bytes.Count;
                            if (n >= 4 && bytes[n-4] == 13 && bytes[n-3] == 10 && bytes[n-2] == 13 && bytes[n-1] == 10) break;
                        }
                        if (bytes.Count >= 16384) return;
                        string[] lines = Encoding.ASCII.GetString(bytes.ToArray()).Split(new [] {"\r\n"}, StringSplitOptions.None);
                        string[] request = lines[0].Split(' '); if (request.Length < 3) return;
                        var headers = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var line in lines.Skip(1)) { int colon = line.IndexOf(':'); if (colon > 0) headers[line.Substring(0,colon)] = line.Substring(colon+1).Trim(); }
                        string origin = headers.ContainsKey("Origin") ? headers["Origin"] : "";
                        bool allowedOrigin = origin.Length == 0 || origin == Runtime.Origin || origin.StartsWith("chrome-extension://") || origin.StartsWith("moz-extension://");
                        if (!allowedOrigin || !headers.ContainsKey("Host") || headers["Host"] != "127.0.0.1:"+Runtime.Port) { Respond(stream,403,"text/plain",Encoding.UTF8.GetBytes("Forbidden"),""); return; }
                        if (request[0] == "OPTIONS") { Respond(stream,204,"text/plain",new byte[0],origin); return; }
                        string path = request[1].Split('?')[0];
                        bool isApi = path.StartsWith("/api/");
                        string readKey=headers.ContainsKey("Authorization")&&headers["Authorization"].StartsWith("Bearer ")?headers["Authorization"].Substring(7):"";
                        bool readerAllowed=readerAuthorization!=null&&readerAuthorization(request[0],path,readKey);
                        bool unauthorized=isApi && !readerAllowed && (!headers.ContainsKey("X-Reading-Token") || headers["X-Reading-Token"] != token);
                        if (headers.ContainsKey("Transfer-Encoding")) { Respond(stream,400,"text/plain",new byte[0],origin); return; }
                        int length = headers.ContainsKey("Content-Length") ? Int32.Parse(headers["Content-Length"]) : 0;
                        int maxBody=!unauthorized&&path.StartsWith("/api/browser/")?32*1024*1024:path=="/api/zotero/relay"&&!unauthorized?8*1024*1024:131072;
                        if (length < 0 || length > maxBody) { Respond(stream,413,"application/json",Encoding.UTF8.GetBytes("{\"error\":\"请求内容超过接口上限\"}"),origin);return; }
                        byte[] body = new byte[length]; int count = 0;
                        while (count < length) { int got = stream.Read(body,count,length-count); if (got == 0) return; count += got; }
                        if(unauthorized){Respond(stream,401,"application/json",Encoding.UTF8.GetBytes("{\"error\":\"连接密钥无效\"}"),origin);return;}
                        var response = handler(request[0],path,Encoding.UTF8.GetString(body));
                        Respond(stream,response.Item1,response.Item2,response.Item3,origin);
                    }
                } catch { /* 单个无效请求不影响托盘与计时。 */ }
            }
        }
        void Respond(NetworkStream stream,int status,string type,byte[] content,string origin) {
            string header = "HTTP/1.1 " + status + " Response\r\nContent-Type: " + type + "; charset=utf-8\r\nContent-Length: " + content.Length + "\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self' data: https://cdn.weread.qq.com;  frame-ancestors 'none'\r\n";
            if (origin.Length > 0) header += "Access-Control-Allow-Origin: " + origin + "\r\nVary: Origin\r\nAccess-Control-Allow-Methods: GET, POST, OPTIONS\r\nAccess-Control-Allow-Headers: Content-Type, X-Reading-Token\r\n";
            byte[] prefix = Encoding.ASCII.GetBytes(header + "\r\n"); stream.Write(prefix,0,prefix.Length); stream.Write(content,0,content.Length);
        }
        public void Dispose() { running = false; listener.Stop(); }
    }
    public partial class TrayApp : ApplicationContext {
        readonly object gate = new object();
        readonly ReadingEngine engine;
        readonly string path;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly NotifyIcon tray;
        readonly System.Windows.Forms.Timer timer;
        readonly LocalServer server;
        readonly Pairing pairing = new Pairing();
        readonly EventWaitHandle showRequest = new EventWaitHandle(false,EventResetMode.AutoReset,Runtime.Name("Show"));
        readonly EventWaitHandle exitRequest = new EventWaitHandle(false,EventResetMode.AutoReset,Runtime.Name("Exit"));
        Dashboard dashboard;
        readonly Dictionary<string,ReportJob> reports=new Dictionary<string,ReportJob>();
        ReadingWidget widget;
        DateTime panelLease=DateTime.MinValue;string panelBrowser="";
        bool sessionLocked, failedSave;
        int ticks;
        public TrayApp(string directory, bool open) {
            path = Path.Combine(directory,"reading-data.json");
            engine = new ReadingEngine(Storage.Load(path));
            if (!File.Exists(path)) Storage.Save(path,engine.Data);
            ai=new AiNotesService(directory);
            server = new LocalServer(engine.Data.Token,Handle,ai.AuthorizeReader);
            var menu = new ContextMenuStrip();
            menu.Items.Add("今日阅读", null, delegate { ToggleWidgetPanel(); });
            menu.Items.Add("全部阅读记录", null, delegate { OpenDashboard(); });
            menu.Items.Add("我的笔记", null, delegate { OpenNotes(); });
            menu.Items.Add("显示 / 隐藏桌面图标", null, delegate { SetWidgetVisible(!widget.Visible); });
            menu.Items.Add("暂停 / 继续计时", null, delegate { BrowserPause(); });
            menu.Items.Add("打开数据目录", null, delegate { Process.Start(directory); });
            menu.Items.Add("连接浏览器…",null,delegate { OpenPairing(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出",null,delegate { ExitThread(); });
            tray = new NotifyIcon { Icon = MakeIcon(), Text = "阅读足迹 · 等待阅读", Visible = true, ContextMenuStrip = menu };
            widget=new ReadingWidget(tray.Icon,OpenDashboard,delegate{BrowserPause();},delegate{SetWidgetVisible(false);});
            widget.PositionChanged+=delegate(int x,int y){lock(gate){engine.Data.WidgetX=x;engine.Data.WidgetY=y;engine.Dirty=true;}};
            widget.SetPosition(engine.Data.WidgetX,engine.Data.WidgetY);
            if(engine.Data.WidgetVisible)widget.Show();
            tray.MouseClick += delegate(object sender,MouseEventArgs e) { if(e.Button==MouseButtons.Left) ToggleWidgetPanel(); };
            timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += delegate {
                if(exitRequest.WaitOne(0)) { ExitThread(); return; }
                if(showRequest.WaitOne(0)) OpenDashboard();
                lock(gate) {
                    if(!engine.Data.BrowserManaged)engine.Tick(DateTime.UtcNow,clock.Elapsed.TotalSeconds,Native.ForegroundProcess(),sessionLocked || Native.DesktopLocked(),Native.IdleSeconds());
                    if(engine.Data.BrowserManaged&&!BrowserOnline){engine.State="浏览器未运行";engine.CurrentTitle="";browserSeconds=0;}
                    tray.Text = "阅读足迹 · " + engine.State;
                    string today=DateTime.Now.ToString("yyyy-MM-dd");var records=ReadingTotals.Local(engine.Data,today,today).Where(s=>s.Seconds>0).ToList();
                    widget.UpdateReading(engine.State,engine.CurrentTitle,ReadingTotals.Total(engine.Data,today,today),engine.Data.BrowserManaged?browserSeconds:engine.CurrentSeconds,records.Select(s=>s.PaperId).Distinct().Count(),engine.Paused);
                    bool avoidPanel=DateTime.UtcNow<panelLease && Native.ForegroundProcess()==panelBrowser;
                    if(avoidPanel&&widget.Visible)widget.Hide();else if(!avoidPanel&&engine.Data.WidgetVisible&&!widget.Visible)widget.Show();
                    if(ticks%10==0&&!engine.Data.BrowserManaged)CheckWereadSchedule();
                    if (++ticks % 5 == 0 && engine.Dirty && !failedSave) Save();
                }
            };
            SystemEvents.SessionSwitch += OnSession;
            SystemEvents.PowerModeChanged += OnPower;
            timer.Start();
            File.WriteAllText(Path.Combine(directory,"runtime.json"),"{\"port\":"+Runtime.Port+",\"pid\":" + Process.GetCurrentProcess().Id + "}",Encoding.UTF8);
            if (open) OpenDashboard();
        }
        Icon MakeIcon() {using(var stream=typeof(TrayApp).Assembly.GetManifestResourceStream("brand.ico"))using(var icon=new Icon(stream,32,32))return (Icon)icon.Clone();}
        void SetWidgetVisible(bool visible){lock(gate){engine.Data.WidgetVisible=visible;engine.Dirty=true;}if(visible)widget.Show();else widget.Hide();}
        void ToggleWidgetPanel(){SetWidgetVisible(true);widget.TogglePanel();}
        void OpenPairing(){Process.Start(Runtime.Origin+"/connect#"+pairing.Create(DateTime.UtcNow));}
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
        void OnSession(object sender, SessionSwitchEventArgs args) {
            lock(gate) { sessionLocked = args.Reason == SessionSwitchReason.SessionLock || (sessionLocked && args.Reason != SessionSwitchReason.SessionUnlock); engine.Reset(); if (engine.Dirty) Save(); }
        }
        void OnPower(object sender, PowerModeChangedEventArgs args) { lock(gate) { engine.Reset(); if (engine.Dirty) Save(); } }
        void Save() {
            try { Storage.Save(path,engine.Data); engine.Dirty = false; }
            catch (Exception error) { failedSave = true; engine.Paused = true; engine.Reset(); tray.ShowBalloonTip(10000,"记录保存失败",error.Message,ToolTipIcon.Error); }
        }
        public void OpenDashboard() {
            if(dashboard==null || dashboard.IsDisposed) dashboard=new Dashboard(engine.Data.Token,Path.GetDirectoryName(path),tray.Icon);
            dashboard.ShowDashboard();
        }
        void OpenNotes() { OpenDashboard(); dashboard.ShowNotes(); }
        Tuple<int,string,byte[]> Response(object data) { return Tuple.Create(200,"application/json",Encoding.UTF8.GetBytes(Storage.Json().Serialize(data))); }
        Tuple<int,string,byte[]> Handle(string method,string route,string body) {
            try {
                if (method == "GET" && new [] {"/","/index.html","/app.js","/weread-view.js","/notes.js","/ai.js","/weread.js","/library.js","/style.css","/brand.svg","/connect","/connect.js"}.Contains(route)) {
                    string file = route == "/" ? "index.html" : route == "/connect" ? "connect.html" : route.Substring(1);
                    using(var resource = typeof(TrayApp).Assembly.GetManifestResourceStream(file)) using(var memory = new MemoryStream()) {
                        resource.CopyTo(memory);
                        return Tuple.Create(200,file.EndsWith("js") ? "application/javascript" : file.EndsWith("css") ? "text/css" : file.EndsWith("svg") ? "image/svg+xml" : "text/html",memory.ToArray());
                    }
                }
                if(route.StartsWith("/api/browser/"))return HandleBrowser(method,route,body);
                var browserResponse=MaybeBrowserProxy(method,route,body);if(browserResponse!=null)return browserResponse;
                if(route.StartsWith("/api/ai/"))return HandleAi(method,route,body);
                if(route=="/api/bridge/migration"&&method=="GET"){
                    string transfer=Path.Combine(Path.GetDirectoryName(path),"legacy-translate-transfer.json");
                    if(!File.Exists(transfer))return Response(new{id="",data=new Dictionary<string,object>()});
                    var bytes=File.ReadAllBytes(transfer);if(bytes.Length>16*1024*1024)throw new IOException("旧扩展记录过大，已停止自动迁移。");
                    string id;using(var sha=System.Security.Cryptography.SHA256.Create())id=Convert.ToBase64String(sha.ComputeHash(bytes));
                    var input=Storage.Json().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(bytes));
                    var allowed=input.Where(p=>new[]{"outbox","reviewArchive","panelWidth","paperbridgeIssuesV1"}.Contains(p.Key)||p.Key.StartsWith("pb.article-note.")).ToDictionary(p=>p.Key,p=>p.Value);
                    return Response(new{id,data=allowed});
                }
                if(route=="/api/zotero/status"&&method=="GET")return Response(new{configured=new ZoteroConnection(Path.GetDirectoryName(path)).Configured});
                if(route=="/api/zotero/configure"&&method=="POST"){
                    var settings=Storage.Json().Deserialize<Dictionary<string,object>>(body);
                    new ZoteroConnection(Path.GetDirectoryName(path)).Save(Get(settings,"token",64));return Response(new{ok=true});
                }
                if(route=="/api/zotero/relay"&&method=="POST"){
                    var input=Storage.Json().Deserialize<Dictionary<string,object>>(body);
                    string endpoint=Get(input,"endpoint",40);var payload=WereadJson.Obj(WereadJson.Val(input,"payload"));
                    lock(bridgeGate){
                    // 网络等待在数据锁外，PDF 读取不会阻塞计时、笔记或界面。
                    var result=new ZoteroConnection(Path.GetDirectoryName(path)).Call(endpoint,payload);
                    if(result.Item1>=200&&result.Item1<300&&(endpoint=="annotations"||endpoint=="list-annotations"||endpoint=="article-notes"||endpoint=="mutate-annotation")){
                        try{lock(gate){var candidate=Storage.Json().Deserialize<Database>(Storage.Json().Serialize(engine.Data));BridgeNotes.Mirror(candidate,endpoint,payload,result.Item2);Storage.Save(path,candidate);engine.Reset();engine.Data=candidate;engine.Dirty=false;}result.Item2["readingFootprintSaved"]=true;}
                        catch{result.Item2["readingFootprintSaved"]=false;result.Item2["readingFootprintError"]="Zotero 已返回结果，但本机笔记汇总暂未保存。请刷新已有批注，不要重复创建高亮。";}
                    }
                    return Tuple.Create(result.Item1,"application/json",Encoding.UTF8.GetBytes(Storage.Json().Serialize(result.Item2)));
                    }
                }
                lock(gate) {
                    if(route.StartsWith("/api/weread/"))return HandleWeread(method,route,body);
                    if (method == "GET" && route == "/api/state") return Response(new {
                        state = engine.State, title = engine.CurrentTitle, source = engine.CurrentSource, paused = engine.Paused,
                        idleMinutes = engine.Data.IdleMinutes, saveError = failedSave, sessions = engine.Data.Sessions, notesRevision=engine.Data.NotesRevision, notesCount=engine.Data.Notes.Count,
                        readingSessions=ReadingTotals.Local(engine.Data,"0001-01-01","9999-12-31"),siteRules=engine.Data.SiteRules,
                        clients = engine.Signals.Values.Select(s => new {kind=s.Kind,active=s.Active,seen=s.Seen.ToString("o")}).ToArray(),
                        dataDirectory = Path.GetDirectoryName(path), version = "1.6.0", widgetVisible=engine.Data.WidgetVisible, currentSeconds=engine.CurrentSeconds,
                        wereadDays=ReadingTotals.OfficialDays(engine.Data),wereadImportedAt=engine.Data.Weread.ImportedAt,
                        wereadPeriods=engine.Data.Weread.Periods,wereadBooks=engine.Data.Weread.Books,wereadPeriodJobs=wereadPeriodJobs,
                        extensionDirectory=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"browser-extension")
                    });
                    if (method == "GET" && route == "/api/library") return Response(new {items=Library.Items(engine.Data)});
                    if (method == "GET" && route == "/api/notes") return Response(new {notes=engine.Data.Notes, revision=engine.Data.NotesRevision});
                    if (method == "GET" && route == "/api/site-rules") return Response(new {rules=engine.Data.SiteRules});
                    if (method == "GET" && route == "/api/export") return Response(new {version=2,exportedAt=DateTime.UtcNow.ToString("o"),sessions=engine.Data.Sessions,notes=engine.Data.Notes,weread=engine.Data.Weread,siteRules=engine.Data.SiteRules,localTimingPolicy="weread-official-only"});
                    if (method != "POST") return Tuple.Create(404,"text/plain",Encoding.UTF8.GetBytes("Not found"));
                    var data = Storage.Json().Deserialize<Dictionary<string,object>>(body);
                    if(route=="/pair") {
                        if(!pairing.Redeem(Get(data,"ticket",100),DateTime.UtcNow))return Tuple.Create(403,"application/json",Encoding.UTF8.GetBytes("{\"error\":\"连接链接已过期，请在阅读足迹中重新连接。\"}"));
                        return Response(new {token=engine.Data.Token});
                    }
                    if(route=="/api/pair/start")return Response(new {url=Runtime.Origin+"/connect#"+pairing.Create(DateTime.UtcNow)});
                    if(route=="/api/site-rules") {
                        if(failedSave)throw new IOException("请先解决数据保存失败，再修改网站规则。");
                        string host=ReadingPolicy.NormalizeHost(Get(data,"host",4000)),mode=Get(data,"mode",20);
                        if(ReadingPolicy.IsWeread("https://"+host,""))throw new ArgumentException("微信读书固定采用官方时长，不在本机计时。");
                        if(!new[]{"auto","include","exclude","remove"}.Contains(mode))throw new ArgumentException("请选择有效的网站规则。");
                        var candidate=Storage.Json().Deserialize<Database>(Storage.Json().Serialize(engine.Data));
                        if(mode=="remove")candidate.SiteRules.Remove(host);else candidate.SiteRules[host]=mode;
                        Storage.Save(path,candidate);engine.Reset();engine.Data=candidate;engine.Dirty=false;
                        return Response(new {ok=true,rules=candidate.SiteRules});
                    }
                    if(route.StartsWith("/api/notes/")) {
                        if(failedSave)throw new IOException("请先解决数据保存失败，再同步笔记。");
                        var candidate=Storage.Json().Deserialize<Database>(Storage.Json().Serialize(engine.Data));
                        if(route=="/api/notes/bridge") BridgeNotes.Save(candidate,data);
                        else if(route=="/api/notes/save") Notes.Add(candidate,data);
                        else if(route=="/api/notes/edit") Notes.Edit(candidate,data);
                        else if(route=="/api/notes/delete") Notes.Delete(candidate,data);
                        else throw new ArgumentException("未知笔记操作");
                        Storage.Save(path,candidate);engine.Reset();engine.Data=candidate;engine.Dirty=false;
                        if(failedSave)throw new IOException("笔记尚未写入磁盘，扩展将保留待同步副本。");
                        return Response(new {ok=true});
                    }
                    if(route=="/api/report/create") {
                        var job=Report.Build(engine.Data,Path.GetDirectoryName(path),Get(data,"start",10),Get(data,"end",10),Get(data,"paperId",5000),data.ContainsKey("allTime")&&Convert.ToBoolean(data["allTime"]));
                        reports[job.Id]=job;
                        widget.BeginInvoke(new Action(delegate { Report.Print(job,Path.GetDirectoryName(path)); }));
                        return Response(job);
                    }
                    if(route=="/api/report/status") {
                        ReportJob job;if(!reports.TryGetValue(Get(data,"id",64),out job))throw new ArgumentException("导出任务不存在");
                        return Response(job);
                    }
                    if (route == "/api/signal") {
                        var signal = new ReadingSignal { ClientId = Get(data,"clientId",200), Kind = Get(data,"kind",16), App = Get(data,"app",20),
                            Title = Get(data,"title",2000), Doi = Get(data,"doi",500), Url = Get(data,"url",4000), Key = Get(data,"key",4000),
                            ContentType=Get(data,"contentType",40),Topics=GetTopics(data),Site=Get(data,"site",300),Authors=Get(data,"authors",2000),
                            Active = data.ContainsKey("active") && Convert.ToBoolean(data["active"]),
                            Manual = data.ContainsKey("manual") && Convert.ToBoolean(data["manual"]),
                            ActivityAge = data.ContainsKey("activityAge") ? Convert.ToDouble(data["activityAge"]) : 999999, Seen = DateTime.UtcNow };
                        if (signal.Kind != "browser") throw new ArgumentException("此版本仅记录网页阅读");
                        if (signal.ClientId.Length == 0 || signal.Active && (signal.Title.Length == 0 || signal.Key.Length == 0)) throw new ArgumentException("阅读标识缺失");
                        if (!Double.IsFiniteCompat(signal.ActivityAge)) throw new ArgumentException("活动时间无效");
                        if (!engine.Signals.ContainsKey(signal.ClientId) && engine.Signals.Count >= 128) throw new ArgumentException("连接过多");
                        engine.Signals[signal.ClientId] = signal;
                        if(data.ContainsKey("panelOpen")&&Convert.ToBoolean(data["panelOpen"])) {panelBrowser=signal.App;panelLease=DateTime.UtcNow.AddSeconds(5);}
                        else if(panelBrowser==signal.App)panelLease=DateTime.MinValue;
                        return Response(new {ok=true,countingAllowed=ReadingPolicy.CountLocal(engine.Data,signal.Url,signal.Site),siteRules=engine.Data.SiteRules});
                    }
                    if (route == "/api/export/save") {
                        string directory = Path.Combine(Path.GetDirectoryName(path),"exports"); Directory.CreateDirectory(directory);
                        string file = Path.Combine(directory,"reading-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                        File.WriteAllText(file,Storage.Json().Serialize(new {version=2,exportedAt=DateTime.UtcNow.ToString("o"),sessions=engine.Data.Sessions,notes=engine.Data.Notes,weread=engine.Data.Weread,siteRules=engine.Data.SiteRules,localTimingPolicy="weread-official-only"}),new UTF8Encoding(false));
                        return Response(new {ok=true,path=file});
                    }
                    if(route=="/api/show") {string requested=Get(data,"view",20);widget.BeginInvoke(new Action(delegate{if(requested=="notes")OpenNotes();else {OpenDashboard();if(requested=="weread")dashboard.ShowWeread();}}));}
                    else if(route=="/api/widget") {bool visible=Convert.ToBoolean(data["visible"]);engine.Data.WidgetVisible=visible;engine.Dirty=true;widget.BeginInvoke(new Action(delegate{SetWidgetVisible(visible);}));}
                    else if(route=="/api/paper/edit") {
                        string id=Get(data,"paperId",5000);var records=engine.Data.Sessions.Where(s=>s.PaperId==id).ToList();if(records.Count==0)throw new ArgumentException("读物不存在");
                        var labels=new ContentLabels{Title=Get(data,"title",2000),ContentType=Get(data,"contentType",40),Topics=GetTopics(data)};
                        if(labels.Title.Length==0||!new[]{"论文","图书","杂志文章","文章","其他"}.Contains(labels.ContentType))throw new ArgumentException("请填写标题并选择内容类型");
                        engine.Reset();engine.Data.Labels[id]=labels;foreach(var record in records){record.Title=labels.Title;record.ContentType=labels.ContentType;record.Topics=labels.Topics;}
                        engine.Dirty=true;Save();
                    }
                    else if (route == "/api/pause") { engine.Paused = Convert.ToBoolean(data["paused"]); engine.Reset(); }
                    else if (route == "/api/settings") {
                        int minutes = Convert.ToInt32(data["idleMinutes"]);
                        if(minutes < 1 || minutes > 30) throw new ArgumentException("静止时限为1至30分钟");
                        engine.Data.IdleMinutes = minutes; engine.Reset(); engine.Dirty = true; Save();
                    }
                    else if (route == "/api/session/delete" || route == "/api/session/edit") {
                        string id = Get(data,"id",64); var session = engine.Data.Sessions.FirstOrDefault(s => s.Id == id);
                        if (session == null) throw new ArgumentException("记录不存在");
                        engine.Reset();
                        if (route.EndsWith("delete")) engine.Data.Sessions.Remove(session);
                        else {
                            double seconds = Convert.ToDouble(data["seconds"]);
                            if (!Double.IsFiniteCompat(seconds) || seconds > 86400) throw new ArgumentException("时长必须在0至24小时内");
                            session.Seconds = seconds; session.Edited = true;
                        }
                        engine.Dirty = true; Save();
                    }
                    else return Tuple.Create(404,"text/plain",Encoding.UTF8.GetBytes("Not found"));
                    if (failedSave) throw new IOException("保存失败，计时已暂停，请检查数据目录。");
                    return Response(new {ok=true});
                }
            } catch (Exception error) { return Tuple.Create(400,"application/json",Encoding.UTF8.GetBytes(Storage.Json().Serialize(new {error=error.Message}))); }
        }
        static string Get(Dictionary<string,object> data,string key,int limit) { string value = data.ContainsKey(key) ? Convert.ToString(data[key]) : ""; if (value.Length > limit) throw new ArgumentException(key + "过长"); return value.Trim(); }
        static string[] GetTopics(Dictionary<string,object> data){if(!data.ContainsKey("topics"))return new string[0];var list=data["topics"] as System.Collections.IEnumerable;if(list==null||data["topics"] is string)throw new ArgumentException("分类格式无效");var values=new List<string>();foreach(var item in list){string value=Convert.ToString(item).Trim();if(value.Length>80||values.Count>=8)throw new ArgumentException("主题标签过长或过多");if(value.Length>0&&!values.Contains(value))values.Add(value);}return values.ToArray();}
        protected override void ExitThreadCore() {
            if(ai!=null)ai.Cancel();
            if(wereadCancel!=null)wereadCancel.Cancel();
            timer.Stop(); SystemEvents.SessionSwitch -= OnSession; SystemEvents.PowerModeChanged -= OnPower;
            lock(gate) { if (engine.Dirty && !failedSave) Save(); }
            if(dashboard!=null) dashboard.Quit();
            widget.Close();widget.Dispose();
            showRequest.Dispose(); exitRequest.Dispose();
            server.Dispose(); tray.Visible = false; tray.Dispose(); base.ExitThreadCore();
        }
    }
    public static class Program {
        [STAThread] public static void Main(string[] args) {
            int portOption=Array.IndexOf(args,"--port");
            if(portOption>=0&&(portOption+1>=args.Length||!Int32.TryParse(args[portOption+1],out Runtime.Port)||Runtime.Port<1024||Runtime.Port>65535))return;
            Native.SetProcessDPIAware(); Application.EnableVisualStyles();
            if(args.Contains("--exit")) { try { using(var signal=EventWaitHandle.OpenExisting(Runtime.Name("Exit"))) signal.Set(); } catch(WaitHandleCannotBeOpenedException) {} return; }
            string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"data");
            int option = Array.IndexOf(args,"--data-dir"); if (option >= 0 && option + 1 < args.Length) directory = Path.GetFullPath(args[option+1]);
            if (Path.GetPathRoot(directory).Equals("C:\\",StringComparison.OrdinalIgnoreCase)) { MessageBox.Show("请把阅读足迹放在 E 盘或其他非 C 盘目录，阅读记录将保存到程序旁边的 data 文件夹。","阅读足迹"); return; }
            bool created;
            using(var mutex = new Mutex(true,Runtime.Name("LocalV1"),out created)) {
                if (!created) { try { using(var signal=EventWaitHandle.OpenExisting(Runtime.Name("Show"))) signal.Set(); } catch(WaitHandleCannotBeOpenedException) { MessageBox.Show("旧版阅读足迹正在运行，请先从托盘右键菜单退出旧版。","阅读足迹"); } return; }
                try { Directory.CreateDirectory(directory); Application.Run(new TrayApp(directory,!args.Contains("--tray"))); }
                catch(Exception error) { MessageBox.Show("启动失败：" + error.Message + "\n原有记录不会被清空。","阅读足迹",MessageBoxButtons.OK,MessageBoxIcon.Error); }
            }
        }
    }
}
