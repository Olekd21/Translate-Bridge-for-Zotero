using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ReadingFootprint {
    // 所有时长以秒保存；时间戳为UTC，Date按本机日期分桶。
    public class ReadingSession {
        public string Id, PaperId, Title, Doi, Url, Source, Start, End, Date;
        public string ContentType, Site, Authors;
        public string[] Topics;
        public double Seconds;
        public bool Edited;
    }
    public class Database {
        public int Version = 6;
        public bool BrowserManaged; public string BrowserOwner=""; public long BrowserRevision=-1;
        public WereadData Weread = new WereadData();
        public Dictionary<string,string> SiteRules = ReadingPolicy.DefaultRules();
        public int IdleMinutes = 5;
        public string Token;
        public List<ReadingSession> Sessions = new List<ReadingSession>();
        public List<ReadingNote> Notes = new List<ReadingNote>();
        public List<string> DeletedNoteIds = new List<string>();
        public int NotesRevision;
        public Dictionary<string,ContentLabels> Labels = new Dictionary<string,ContentLabels>();
        public bool WidgetVisible = true;
        public int WidgetX = -1, WidgetY = -1;
    }
    public class ContentLabels { public string Title,ContentType; public string[] Topics; }
    public static class ReadingPolicy {
        public static Dictionary<string,string> DefaultRules() { return new Dictionary<string,string>{{"xiaohongshu.com","exclude"},{"xhslink.com","exclude"}}; }
        public static string Host(string url) { Uri u;return Uri.TryCreate(url,UriKind.Absolute,out u)&&(u.Scheme=="https"||u.Scheme=="http")?u.IdnHost.TrimEnd('.').ToLowerInvariant():""; }
        public static bool Matches(string host,string rule) { return host==rule||host.EndsWith("."+rule,StringComparison.Ordinal); }
        public static bool IsWeread(string url,string site) { return site=="微信读书"||Matches(Host(url),"weread.qq.com"); }
        public static string NormalizeHost(string input) {
            string value=(input??"").Trim();string host=Host(value.Contains("://")?value:"https://"+value);
            if(host.Length>253||!System.Text.RegularExpressions.Regex.IsMatch(host,@"^(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$"))throw new ArgumentException("请填写有效的网站域名，例如 example.com。");
            return host;
        }
        public static string Mode(Database db,string url,string site) {
            if(IsWeread(url,site))return "official";
            string host=Host(url);var match=db.SiteRules.Where(p=>Matches(host,p.Key)).OrderByDescending(p=>p.Key.Length).FirstOrDefault();
            return match.Value??"auto";
        }
        public static bool CountLocal(Database db,string url,string site) {string mode=Mode(db,url,site);return mode!="official"&&mode!="exclude";}
    }
    public class ReadingSignal {
        public string ClientId, Kind, App, Title, Doi, Url, Key;
        public string ContentType, Site, Authors;
        public string[] Topics;
        public bool Active, Manual;
        public double ActivityAge;
        public DateTime Seen;
        public string PaperId {
            get {
                string doi = NormalizeDoi(Doi);
                return doi.Length > 0 ? "doi:" + doi : Kind + ":" + Key;
            }
        }
        public static string NormalizeDoi(string value) {
            string text = (value ?? "").Trim().ToLowerInvariant();
            foreach (var prefix in new [] {"https://doi.org/", "http://doi.org/", "https://dx.doi.org/", "doi:"})
                if (text.StartsWith(prefix)) text = text.Substring(prefix.Length).Trim();
            return System.Text.RegularExpressions.Regex.IsMatch(text, @"^10\.\d{4,9}/\S+$") ? text : "";
        }
    }
    public class ReadingEngine {
        public Database Data;
        public bool Paused, Dirty;
        public string State = "等待阅读", CurrentTitle = "", CurrentSource = "";
        public readonly Dictionary<string, ReadingSignal> Signals = new Dictionary<string, ReadingSignal>();
        private ReadingSignal previous;
        private DateTime previousUtc;
        private double previousClock = -1;
        private ReadingSession activeSession;
        public double CurrentSeconds { get { return activeSession == null ? 0 : activeSession.Seconds; } }
        public ReadingEngine(Database data) { Data = data; }

        public void Reset() { previous = null; previousClock = -1; activeSession = null; }
        public void Tick(DateTime utc, double clock, string process, bool locked, double systemIdle) {
            // 双端必须同时满足：阅读器报告前台阅读 + Windows确认前台程序。
            ReadingSignal current = null;
            string reason = "等待阅读";
            if (Paused) reason = "已手动暂停";
            else if (locked) reason = "锁屏或休眠，已暂停";
            else if (systemIdle >= Data.IdleMinutes * 60) reason = "静止超时，已暂停";
            else {
                foreach (var signal in Signals.Values.OrderByDescending(s => s.Seen)) {
                    double age = (utc - signal.Seen).TotalSeconds;
                    if (!signal.Active || age < 0 || age > (signal.Kind == "browser" && signal.Manual ? 40 : 6)) continue;
                    bool matching = signal.Kind == "zotero" ? process == "zotero" :
                        signal.Kind == "browser" && (process == "chrome" || process == "msedge" || process == "chromium") &&
                        (String.IsNullOrEmpty(signal.App) || signal.App == process);
                    if (!matching) continue;
                    // 微信读书只采用官方统计；旧扩展或手动标记也不能绕过网站规则。
                    string mode=ReadingPolicy.Mode(Data,signal.Url,signal.Site);
                    if(mode=="official"||mode=="exclude") {reason=mode=="official"?"微信读书使用官方时长":"此网站不计入阅读";break;}
                    if (signal.ActivityAge + age >= Data.IdleMinutes * 60) { reason = "静止超时，已暂停"; continue; }
                    current = signal;
                    reason = "正在阅读";
                    break;
                }
            }
            double elapsed = previousClock < 0 ? 0 : clock - previousClock;
            double wallElapsed = previousClock < 0 ? 0 : (utc - previousUtc).TotalSeconds;
            // 不补算睡眠/卡顿/系统时间跳变，避免隔夜挂出虚假时长。
            if (current != null && previous != null && previous.PaperId == current.PaperId &&
                previous.Kind == current.Kind && elapsed > 0 && elapsed <= 3.5 && Math.Abs(wallElapsed - elapsed) < 1) {
                AddInterval(current, previousUtc, utc, elapsed);
            } else { activeSession = null; }
            previous = current;
            previousUtc = utc;
            previousClock = clock;
            State = reason;
            CurrentTitle = current == null ? "" : current.Title;
            CurrentSource = current == null ? "" : current.Kind;
            foreach (var key in Signals.Where(p => (utc - p.Value.Seen).TotalMinutes > 2).Select(p => p.Key).ToList()) Signals.Remove(key);
        }
        private void AddInterval(ReadingSignal signal, DateTime startUtc, DateTime endUtc, double seconds) {
            // 跨午夜拆分，避免把第二天的阅读归入前一天。
            DateTime cursor = startUtc;
            while (cursor < endUtc) {
                DateTime local = cursor.ToLocalTime();
                DateTime midnightUtc = local.Date.AddDays(1).ToUniversalTime();
                DateTime stop = endUtc < midnightUtc ? endUtc : midnightUtc;
                if (stop <= cursor) break;
                string date = local.ToString("yyyy-MM-dd");
                double piece = seconds * (stop - cursor).TotalSeconds / (endUtc - startUtc).TotalSeconds;
                if (activeSession == null || activeSession.Date != date || activeSession.PaperId != signal.PaperId) {
                    activeSession = new ReadingSession { Id = Guid.NewGuid().ToString("N"), PaperId = signal.PaperId,
                        Title = signal.Title, Doi = ReadingSignal.NormalizeDoi(signal.Doi), Url = signal.Url,
                        ContentType = signal.ContentType, Topics = signal.Topics, Site = signal.Site, Authors = signal.Authors,
                        Source = signal.Kind, Date = date, Start = cursor.ToString("o"), Seconds = 0 };
                    Data.Sessions.Add(activeSession);
                    ContentLabels labels;
                    if(Data.Labels.TryGetValue(signal.PaperId,out labels)) { activeSession.Title=labels.Title;activeSession.ContentType=labels.ContentType;activeSession.Topics=labels.Topics; }
                }
                activeSession.Seconds += piece;
                activeSession.End = stop.ToString("o");
                cursor = stop;
                Dirty = true;
            }
        }
    }
    public static class Storage {
        public static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 }; }
        public static Database Load(string path) {
            if (!File.Exists(path)) {
                var bytes = new byte[32];
                using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
                return new Database { Token = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant() };
            }
            var data = Json().Deserialize<Database>(File.ReadAllText(path, Encoding.UTF8));
            if (data == null || (data.Version != 1 && data.Version != 2 && data.Version != 3 && data.Version != 4 && data.Version != 5 && data.Version != 6) || data.Sessions == null || String.IsNullOrEmpty(data.Token) || data.Token.Length != 64)
                throw new InvalidDataException("记录文件格式异常，已停止写入。请保留原文件并检查 .bak 备份。");
            data.IdleMinutes = Math.Max(1, Math.Min(30, data.IdleMinutes));
            if(data.Labels==null)data.Labels=new Dictionary<string,ContentLabels>();
            if(data.Notes==null)data.Notes=new List<ReadingNote>();
            if(data.DeletedNoteIds==null)data.DeletedNoteIds=new List<string>();
            // 保存为新格式，旧版程序会拒绝写入，避免回退时丢掉其不认识的笔记字段。
            if(data.Weread==null)data.Weread=new WereadData();
            if(data.SiteRules==null)data.SiteRules=ReadingPolicy.DefaultRules();
            // 0.5.0 使用的 recordReadingTime 不是常规阅读时长；旧值不得继续冒充累计时长。
            if(data.Version<4)foreach(var book in data.Weread.Books)book.Seconds=null;
            data.Version=6;
            if (data.Sessions.Any(s => s == null || !Double.IsFiniteCompat(s.Seconds))) throw new InvalidDataException("时长数据异常。");
            return data;
        }
        public static void Save(string path, Database data) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".new";
            File.WriteAllText(temporary, Json().Serialize(data), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak", true);
            else File.Move(temporary, path);
        }
    }
    internal static class Double {
        public static bool IsFiniteCompat(double value) { return !System.Double.IsNaN(value) && !System.Double.IsInfinity(value) && value >= 0; }
    }
}
