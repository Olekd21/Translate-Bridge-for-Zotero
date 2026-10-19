using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

namespace ReadingFootprint {
    // 浏览器成为唯一写入者；桌面保留可脱机查看的副本和托盘。
    public partial class TrayApp {
        sealed class BrowserRequest {public string Id,Route;public object Body;public bool Sent;public object Result;public readonly ManualResetEvent Done=new ManualResetEvent(false);}
        readonly object browserGate=new object();
        readonly List<BrowserRequest> browserRequests=new List<BrowserRequest>();
        DateTime browserSeen=DateTime.MinValue;
        Dictionary<string,object> browserState;
        double browserSeconds;
        bool BrowserOnline {get{return DateTime.UtcNow.Subtract(browserSeen).TotalSeconds<8;}}
        void BrowserPause(){
            if(!engine.Data.BrowserManaged){lock(gate){engine.Paused=!engine.Paused;engine.Reset();}return;}
            if(!BrowserOnline){tray.ShowBalloonTip(3500,"阅读足迹","请打开浏览器后调整计时；已有记录仍可查看。",System.Windows.Forms.ToolTipIcon.Info);return;}
            bool paused=!engine.Paused;
            ThreadPool.QueueUserWorkItem(delegate{try{BrowserProxy("pause",new{paused});}catch{}});
        }
        object BrowserProxy(string route,object body){
            var request=new BrowserRequest{Id=Guid.NewGuid().ToString(),Route=route,Body=body};
            lock(browserGate){if(!BrowserOnline)throw new IOException("请打开已连接的浏览器继续操作；已保存的阅读记录仍可查看。");if(browserRequests.Count>=24)throw new IOException("浏览器正在处理其他操作，请稍后重试。");browserRequests.Add(request);}
            try{if(!request.Done.WaitOne(route=="zotero/relay"?145000:40000))throw new IOException("浏览器操作等待超时。请先检查结果，不要重复提交。");var result=WereadJson.Obj(request.Result);if(!Convert.ToBoolean(result["ok"]))throw new IOException(WereadJson.Text(result,"error"));return WereadJson.Val(result,"data");}
            finally{lock(browserGate){browserRequests.Remove(request);request.Done.Dispose();}}
        }
        Tuple<int,string,byte[]> HandleBrowser(string method,string route,string body){
            var d=String.IsNullOrEmpty(body)?new Dictionary<string,object>():Storage.Json().Deserialize<Dictionary<string,object>>(body);
            string owner=Get(d,"owner",64);Guid ownerGuid;if(!Guid.TryParse(owner,out ownerGuid))throw new ArgumentException("浏览器标识无效");
            if(route=="/api/browser/bootstrap"&&method=="POST"){
                lock(gate){
                    if(wereadJob.State=="ready"||wereadJob.State=="running"||ai.Running)throw new IOException("请先保存微信读书预览或等待正在进行的任务完成，再迁移到浏览器。");
                    if(engine.Data.BrowserManaged&&engine.Data.BrowserOwner!=owner)throw new IOException("这份桌面记录已由另一浏览器管理，请在原浏览器中连接，避免覆盖记录。");
                    var candidate=Storage.Json().Deserialize<Database>(Storage.Json().Serialize(engine.Data));candidate.BrowserManaged=true;candidate.BrowserOwner=owner;Storage.Save(path,candidate);engine.Reset();engine.Data=candidate;engine.Dirty=false;
                    var zotero=new ZoteroConnection(Path.GetDirectoryName(path));
                    // Token 从迁移数据剔除；凭据仅经已认证的本机连接发给后台。
                    var db=Storage.Json().Deserialize<Dictionary<string,object>>(Storage.Json().Serialize(candidate));db.Remove("Token");
                    return Response(new{database=db,credentials=new{ai=ai.TransferSettings(),weread=WereadAuth.Configured?WereadJson.Text(WereadAuth.Read(),"key"):"",zotero=zotero.Configured?zotero.TransferToken():""},summaries=ai.TransferSummaries()});
                }
            }
            if(!engine.Data.BrowserManaged||engine.Data.BrowserOwner!=owner)throw new IOException("浏览器与桌面记录尚未完成配对迁移");
            if(route=="/api/browser/poll"&&method=="POST"){
                lock(gate){var live=WereadJson.Obj(WereadJson.Val(d,"state"));if(live.Count>0){engine.State=WereadJson.Text(live,"state");engine.CurrentTitle=WereadJson.Text(live,"title");browserSeconds=Convert.ToDouble(live["currentSeconds"]);engine.Paused=Convert.ToBoolean(live["paused"]);if(browserState!=null){foreach(var pair in live)browserState[pair.Key]=pair.Value;browserState["clients"]=new[]{new{kind="browser",seen=DateTime.UtcNow.ToString("o")}};}if(Convert.ToBoolean(live["panelOpen"])){panelBrowser=WereadJson.Text(live,"app");panelLease=DateTime.UtcNow.AddSeconds(5);}else panelLease=DateTime.MinValue;}}
                lock(browserGate){browserSeen=DateTime.UtcNow;var requests=browserRequests.Where(r=>!r.Sent).ToArray();foreach(var r in requests)r.Sent=true;return Response(new{requests=requests.Select(r=>new{id=r.Id,route=r.Route,body=r.Body})});}
            }
            if(route=="/api/browser/reply"&&method=="POST"){
                lock(browserGate){var r=browserRequests.FirstOrDefault(x=>x.Id==Get(d,"id",64));if(r!=null){r.Result=WereadJson.Val(d,"response");r.Done.Set();}}return Response(new{ok=true});
            }
            if(route=="/api/browser/snapshot"&&method=="POST"){
                lock(gate){
                    long revision=Convert.ToInt64(d["revision"]);if(revision<engine.Data.BrowserRevision)throw new IOException("浏览器副本早于已保存记录，拒绝覆盖。");
                    var candidate=Storage.Json().Deserialize<Database>(Storage.Json().Serialize(d["database"]));
                    if(candidate.Notes==null||candidate.Sessions==null||candidate.Weread==null||candidate.Notes.Any(n=>String.IsNullOrEmpty(n.Id))||candidate.Notes.Select(n=>n.Id).Distinct().Count()!=candidate.Notes.Count)throw new ArgumentException("浏览器记录格式不完整");
                    candidate.Token=engine.Data.Token;candidate.WidgetVisible=engine.Data.WidgetVisible;candidate.WidgetX=engine.Data.WidgetX;candidate.WidgetY=engine.Data.WidgetY;candidate.BrowserManaged=true;candidate.BrowserOwner=owner;candidate.BrowserRevision=revision;
                    Storage.Save(path,candidate);engine.Reset();engine.Data=candidate;engine.Dirty=false;failedSave=false;browserState=WereadJson.Obj(d["state"]);engine.Paused=Convert.ToBoolean(browserState["paused"]);engine.State=WereadJson.Text(browserState,"state");engine.CurrentTitle=WereadJson.Text(browserState,"title");browserSeconds=Convert.ToDouble(browserState["currentSeconds"]);return Response(new{ok=true});
                }
            }
            throw new ArgumentException("未知浏览器连接操作");
        }
        Tuple<int,string,byte[]> MaybeBrowserProxy(string method,string route,string body){
            if(!engine.Data.BrowserManaged)return null;
            if(route=="/api/state"&&method=="GET"&&browserState!=null){lock(gate){var s=new Dictionary<string,object>(browserState);s["state"]=BrowserOnline?engine.State:"浏览器未运行";s["title"]=BrowserOnline?engine.CurrentTitle:"";s["dataDirectory"]=Path.GetDirectoryName(path);s["widgetVisible"]=engine.Data.WidgetVisible;s["saveError"]=failedSave;s["version"]="1.6.0";return Response(s);}}
            // 只读 HTTP API 与文件导出仍由桌面副本提供。
            bool proxy=route.StartsWith("/api/weread/")||route.StartsWith("/api/zotero/")||route.StartsWith("/api/ai/")&&!new[]{"/api/ai/access","/api/ai/books","/api/ai/notes"}.Contains(route)||method=="POST"&&(route.StartsWith("/api/notes/")||new[]{"/api/pause","/api/settings","/api/site-rules","/api/paper/edit","/api/session/edit","/api/session/delete"}.Contains(route));
            if(!proxy)return null;
            if(!BrowserOnline&&route=="/api/weread/state")return Response(new{configured=false,data=engine.Data.Weread,periodJobs=new Dictionary<string,object>(),autoUpdate=false,job=new{state="idle",message="打开浏览器即可继续自动更新",error=""}});
            var result=BrowserProxy(route.Substring(5),method=="POST"?Storage.Json().DeserializeObject(body):null);
            if(route=="/api/ai/settings"&&method=="GET"){var status=WereadJson.Obj(result);var local=Storage.Json().Deserialize<Dictionary<string,object>>(Storage.Json().Serialize(ai.Status()));status["readerEnabled"]=local["readerEnabled"];result=status;}
            return Response(result);
        }
    }
}
