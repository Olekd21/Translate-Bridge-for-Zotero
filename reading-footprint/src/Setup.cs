using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace ReadingFootprintSetup {
    // 普通安装向导：保留已有记录，由用户在浏览器确认首次扩展安装。
    public sealed partial class SetupWindow : Form {
        const string Version="1.6.0";
        readonly System.Windows.Forms.Timer poll=new System.Windows.Forms.Timer();
        string appDirectory,dataDirectory;
        bool installed;
        static readonly JavaScriptSerializer json=new JavaScriptSerializer();
        static string ValidateRoot(string value) {
            string root=Path.GetFullPath(value.Trim());
            if(!Path.IsPathRooted(value) || root.StartsWith(@"\\") || Path.GetPathRoot(root).Equals(@"C:\",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("请选择E盘或其他本机非C盘目录。");
            if(root.TrimEnd('\\')==Path.GetPathRoot(root).TrimEnd('\\'))throw new InvalidOperationException("请选择盘符下的专用文件夹。");
            return root;
        }
        void Install() {
            try {
                string root=ValidateRoot(destination.Text);
                appDirectory=Path.Combine(root,"versions",Version);dataDirectory=Path.Combine(root,"data");
                if(Directory.Exists(appDirectory)) {
                    if(!File.Exists(Path.Combine(appDirectory,"ReadingFootprint.exe")) || !File.Exists(Path.Combine(appDirectory,"browser-extension","manifest.json")))throw new InvalidOperationException("该版本目录不完整，请保留现场并联系修复，已有数据不会被覆盖。");
                    CreateShortcut(root);installed=true;destination.Enabled=false;ShowStep(1);
                    summary.Text="此版本已安装，可以继续连接浏览器。";
                    if(!Process.GetProcessesByName("ReadingFootprint").Any())StartApp(true);
                    return;
                }
                // 用版本目录保留旧程序，已有记录永不覆盖。
                if(Process.GetProcessesByName("ReadingFootprint").Any()) {
                    SetNotice("阅读足迹正在运行。请从托盘右键菜单退出后，重新点击安装。",true);return;
                }
                string oldData=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"0.1.0","data","reading-data.json");
                Directory.CreateDirectory(root);Directory.CreateDirectory(dataDirectory);
                if(!File.Exists(Path.Combine(dataDirectory,"reading-data.json")) && File.Exists(oldData)) {
                    // 只迁移本安装包旁已知旧版记录；不能扫描其他用户资料目录。
                    string existing=File.ReadAllText(oldData,Encoding.UTF8);
                    var parsed=json.DeserializeObject(existing) as System.Collections.Generic.Dictionary<string,object>;
                    if(parsed==null || !parsed.ContainsKey("Token") || Convert.ToString(parsed["Token"]).Length!=64)throw new InvalidDataException("旧版记录格式异常，已停止迁移。");
                    File.Copy(oldData,Path.Combine(dataDirectory,"reading-data.json"),false);
                }
                string staging=appDirectory+".staging-"+Guid.NewGuid().ToString("N");
                string safeRoot=Path.GetFullPath(root).TrimEnd('\\')+"\\";
                if(!Path.GetFullPath(staging).StartsWith(safeRoot,StringComparison.OrdinalIgnoreCase) || !Path.GetFullPath(appDirectory).StartsWith(safeRoot,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("安装目录校验失败。");
                ExtractPayload(staging);Directory.Move(staging,appDirectory);
                string launcher="@echo off\r\nstart \"\" \"%~dp0versions\\"+Version+"\\ReadingFootprint.exe\" --data-dir \"%~dp0data\"\r\n";
                File.WriteAllText(Path.Combine(root,"启动阅读足迹.cmd"),launcher,Encoding.ASCII);
                CreateShortcut(root);
                File.WriteAllText(Path.Combine(root,"安装信息.txt"),"阅读足迹 "+Version+"\r\n程序："+appDirectory+"\r\n记录："+dataDirectory+"\r\n移除主程序前先退出托盘。网页扩展可在浏览器扩展管理界面移除。保留data目录即可保留记录。",new UTF8Encoding(true));
                string setupCopy=Path.Combine(root,"阅读足迹安装向导.exe");
                if(!Path.GetFullPath(Application.ExecutablePath).Equals(Path.GetFullPath(setupCopy),StringComparison.OrdinalIgnoreCase)){
                    if(File.Exists(setupCopy))File.Copy(setupCopy,setupCopy+".previous-"+DateTime.Now.ToString("yyyyMMddHHmmss"),false);
                    File.Copy(Application.ExecutablePath,setupCopy,true);
                }
                installed=true;destination.Enabled=false;ShowStep(1);
                summary.Text="主程序已安装。请继续浏览器的首次连接。";
                StartApp(true);
            } catch(Exception error) {SetNotice(error.Message,true);}
        }
        public static void ExtractPayload(string target) {
            string root=Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            using(var stream=typeof(SetupWindow).Assembly.GetManifestResourceStream("payload.zip"))
            using(var archive=new ZipArchive(stream,ZipArchiveMode.Read)) {
                foreach(var entry in archive.Entries) {
                    string file=Path.GetFullPath(Path.Combine(root,entry.FullName));
                    if(!file.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("安装包路径异常。");
                    if(entry.Name.Length==0)continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using(var source=entry.Open())using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write))source.CopyTo(output);
                }
            }
        }
        void CreateShortcut(string root) {
            var type=Type.GetTypeFromProgID("WScript.Shell");object shell=Activator.CreateInstance(type),link=null;
            try {
                string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"阅读足迹.lnk");
                link=type.InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{file});var linkType=link.GetType();
                if(File.Exists(file)){string previous=Convert.ToString(linkType.InvokeMember("TargetPath",System.Reflection.BindingFlags.GetProperty,null,link,null));if(previous.Length>0&&!Path.GetFullPath(previous).StartsWith(Path.GetFullPath(root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException("桌面已有同名快捷方式指向其他目录，未覆盖。请从安装目录启动。");}
                linkType.InvokeMember("TargetPath",System.Reflection.BindingFlags.SetProperty,null,link,new object[]{Path.Combine(appDirectory,"ReadingFootprint.exe")});
                linkType.InvokeMember("Arguments",System.Reflection.BindingFlags.SetProperty,null,link,new object[]{"--data-dir \""+dataDirectory+"\""});
                linkType.InvokeMember("WorkingDirectory",System.Reflection.BindingFlags.SetProperty,null,link,new object[]{appDirectory});
                linkType.InvokeMember("IconLocation",System.Reflection.BindingFlags.SetProperty,null,link,new object[]{Path.Combine(appDirectory,"ReadingFootprint.exe")+",0"});
                linkType.InvokeMember("Save",System.Reflection.BindingFlags.InvokeMethod,null,link,null);
            }finally{if(link!=null)System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);}
        }
        void StartApp(bool trayOnly) {Process.Start(new ProcessStartInfo(Path.Combine(appDirectory,"ReadingFootprint.exe"),"--data-dir \""+dataDirectory+"\""+(trayOnly?" --tray":"")){UseShellExecute=true});}
        void OpenApp() {if(installed)StartApp(false);}
        static string FindApp(string name,string[] candidates) {
            foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})
                using(var key=hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\"+name+".exe")) {
                    string value=key==null?null:key.GetValue(null) as string;if(!String.IsNullOrEmpty(value)&&File.Exists(value))return value;
                }
            return candidates.FirstOrDefault(File.Exists);
        }
        void OpenBrowser(string name) {
            string executable=FindApp(name,name=="chrome"?new[]{@"C:\Program Files\Google\Chrome\Application\chrome.exe",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Google\Chrome\Application\chrome.exe")}:new[]{@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",@"C:\Program Files\Microsoft\Edge\Application\msedge.exe"});
            if(executable==null)throw new FileNotFoundException("未找到该浏览器，请使用另一项或自行打开扩展管理页。");
            Clipboard.SetText(Path.Combine(appDirectory,"browser-extension"));
            Process.Start(executable,name=="chrome"?"chrome://extensions/":"edge://extensions/");summary.Text="已打开扩展管理页并复制扩展文件夹路径。";
        }
        string ReadToken() {
            var data=json.DeserializeObject(File.ReadAllText(Path.Combine(dataDirectory,"reading-data.json"),Encoding.UTF8)) as System.Collections.Generic.Dictionary<string,object>;
            return Convert.ToString(data["Token"]);
        }

        void PairBrowser(){
            var request=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:47831/api/pair/start");
            request.Method="POST";request.Timeout=2000;request.Proxy=null;request.ContentType="application/json";request.Headers["X-Reading-Token"]=ReadToken();
            byte[] body=Encoding.UTF8.GetBytes("{}");request.ContentLength=body.Length;
            using(var stream=request.GetRequestStream())stream.Write(body,0,body.Length);
            using(var response=request.GetResponse())using(var reader=new StreamReader(response.GetResponseStream())){
                var value=json.DeserializeObject(reader.ReadToEnd()) as System.Collections.Generic.Dictionary<string,object>;
                Process.Start(Convert.ToString(value["url"]));SetNotice("请在打开的浏览器中确认连接。",false);
            }
        }
        void RefreshConnection() {
            if(!installed)return;
            try {
                var request=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:47831/api/state");request.Timeout=500;request.Proxy=null;request.Headers["X-Reading-Token"]=ReadToken();
                using(var response=request.GetResponse())using(var reader=new StreamReader(response.GetResponseStream())) {
                    var state=json.DeserializeObject(reader.ReadToEnd()) as System.Collections.Generic.Dictionary<string,object>;
                    var clients=state["clients"] as object[];
                    browserConnected=clients.Any(value=>{var item=value as System.Collections.Generic.Dictionary<string,object>;DateTime seen;return Convert.ToString(item["kind"])=="browser" && DateTime.TryParse(Convert.ToString(item["seen"]),out seen) && (DateTime.UtcNow-seen.ToUniversalTime()).TotalSeconds<45;});
                    browserStatus.Text=browserConnected?"已连接":"等待连接";browserStatus.ForeColor=browserConnected?blue:muted;
                }
            } catch {browserStatus.Text="等待主程序";browserConnected=false;}
            UpdateNavigation();
        }
    }
    static class Entry {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread] static void Main(string[] args) {
            SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupWindow());
        }
    }
}
