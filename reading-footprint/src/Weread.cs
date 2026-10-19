using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Globalization;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;

namespace ReadingFootprint {
    // 微信读书保留官方统计口径，不伪造单次阅读的开始、结束时间。
    public class WereadBook {
        public string Id,Title,Author,Cover,Url,Category,LastRead,FinishedAt;
        public int? Progress;
        public bool Finished;
        public double? Seconds;
    }
    public class WereadPeriod {
        public string Id,Mode,Start,End,FetchedAt;
        public double Seconds;
        public double? ReadSeconds,ListenSeconds;
        public double? ReadDays,DayAverage,Compare;
        public bool HasRanking;
        public List<WereadBook> Ranking=new List<WereadBook>();
        public Dictionary<string,string> Stats=new Dictionary<string,string>();
        public List<WereadCategory> Categories=new List<WereadCategory>();
        public bool CompleteDays;
        public Dictionary<string,double> Days=new Dictionary<string,double>();
    }
    public class WereadCategory {public string Title;public double Seconds;}
    public class WereadData {
        public string ImportedAt="",LastAttemptAt="";
        public bool AutoUpdate=true;
        public Dictionary<string,string> BookVersions=new Dictionary<string,string>();
        public Dictionary<string,string> NoteVersions=new Dictionary<string,string>();
        public List<WereadBook> Books=new List<WereadBook>();
        public List<WereadPeriod> Periods=new List<WereadPeriod>();
    }
    public class WereadPreview {
        public bool Incremental;
        public Dictionary<string,string> BookVersions=new Dictionary<string,string>();
        public Dictionary<string,string> NoteVersions=new Dictionary<string,string>();
        public string Id=Guid.NewGuid().ToString(),FetchedAt,Scope;
        public List<WereadBook> Books=new List<WereadBook>();
        public List<WereadPeriod> Periods=new List<WereadPeriod>();
        public List<ReadingNote> Notes=new List<ReadingNote>();
        public List<string> Warnings=new List<string>();
    }
    public class WereadJob {
        public string State="idle",Message="",Error="";
        public WereadPreview Preview;
    }
    public static class WereadJson {
        public static Dictionary<string,object> Obj(object value) { return value as Dictionary<string,object> ?? new Dictionary<string,object>(); }
        public static object Val(Dictionary<string,object> value,string key) { object v;return value.TryGetValue(key,out v)?v:null; }
        public static string Text(Dictionary<string,object> value,string key) { return Convert.ToString(Val(value,key),CultureInfo.InvariantCulture)??""; }
        public static List<Dictionary<string,object>> Rows(Dictionary<string,object> value,string key) {
            var list=Val(value,key) as IEnumerable;var result=new List<Dictionary<string,object>>();
            if(list!=null&&!(list is string))foreach(var item in list){var row=item as Dictionary<string,object>;if(row==null)throw new InvalidDataException("微信读书列表格式异常，未导入。");result.Add(row);}return result;
        }
        public static double? Number(Dictionary<string,object> value,string key,bool signed=false) {
            object v=Val(value,key);if(v==null)return null;double d;
            if(!System.Double.TryParse(Convert.ToString(v,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out d)||System.Double.IsNaN(d)||System.Double.IsInfinity(d)||(!signed&&d<0))throw new InvalidDataException("微信读书数值格式异常（"+key+"），未导入。");return d;
        }
        public static bool More(Dictionary<string,object> value) {return Number(value,"hasMore")==1;}
        public static string Stamp(object value) {
            if(value==null)return "";double seconds;
            if(!System.Double.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out seconds)||seconds<=0)return "";
            try{return new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(seconds).ToString("o");}catch{throw new InvalidDataException("微信读书日期格式异常。");}
        }
        public static DateTime ChinaNow {get{return DateTime.UtcNow.AddHours(8);}}
        public static string Day(long stamp){return new DateTime(1970,1,1).AddSeconds(stamp).AddHours(8).ToString("yyyy-MM-dd");}
        public static long Unix(DateTime china){return (long)(DateTime.SpecifyKind(china,DateTimeKind.Unspecified).AddHours(-8)-new DateTime(1970,1,1)).TotalSeconds;}
        public static string Link(Dictionary<string,object> row) {
            foreach(string key in new[]{"readerLink","deepLink"}){string text=Text(row,key);Uri url;
                if(Uri.TryCreate(text,UriKind.Absolute,out url)&&url.Scheme=="https"&&(url.Host=="weread.qq.com"||url.Host.EndsWith(".weread.qq.com",StringComparison.OrdinalIgnoreCase)))return url.AbsoluteUri;}
            return "";
        }
        public static string Id(string value) {using(var sha=SHA256.Create()){var bytes=sha.ComputeHash(Encoding.UTF8.GetBytes(value));var id=new byte[16];Array.Copy(bytes,id,16);return new Guid(id).ToString();}}
    }
    public sealed class WereadGateway {
        readonly string key;
        public WereadGateway(string key){this.key=key;}
        public Dictionary<string,object> Call(string name,Dictionary<string,object> parameters) {
            string endpoint="https://i.weread.qq.com/api/agent/gateway";
#if WEREAD_TEST
            string test=Environment.GetEnvironmentVariable("READING_WEREAD_TEST_URL");Uri testUri;
            if(Runtime.Port!=47831&&Uri.TryCreate(test,UriKind.Absolute,out testUri)&&testUri.Host=="127.0.0.1"&&testUri.Scheme=="http")endpoint=test;
#endif
            var payload=new Dictionary<string,object>(parameters);payload["api_name"]=name;payload["skill_version"]="1.0.5";
            var req=(HttpWebRequest)WebRequest.Create(endpoint);req.Method="POST";req.ContentType="application/json";req.Timeout=20000;req.ReadWriteTimeout=20000;
            req.AllowAutoRedirect=false;req.Headers["Authorization"]="Bearer "+key;req.UserAgent="ReadingFootprint/1.5.9";
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            byte[] bytes=Encoding.UTF8.GetBytes(Storage.Json().Serialize(payload));req.ContentLength=bytes.Length;
            try {
                using(var stream=req.GetRequestStream())stream.Write(bytes,0,bytes.Length);
                using(var response=(HttpWebResponse)req.GetResponse())using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)) {
                    if((int)response.StatusCode>=300)throw new IOException("微信读书接口发生跳转，已停止连接。");
                    var text=new StringBuilder();var buffer=new char[4096];int count;
                    while((count=reader.Read(buffer,0,buffer.Length))>0){text.Append(buffer,0,count);if(text.Length>16*1024*1024)throw new IOException("微信读书单次返回过大，未导入。");}
                    var data=Storage.Json().Deserialize<Dictionary<string,object>>(text.ToString());
                    if(data==null)throw new IOException("微信读书返回了无法识别的数据。");
                    if(data.ContainsKey("upgrade_info"))throw new IOException("微信读书接口已更新，请更新阅读足迹后重试。");
                    object code=WereadJson.Val(data,"errcode");if(code!=null&&Convert.ToString(code)!="0")throw new IOException("微信读书拒绝了请求，请检查授权或稍后重试。");
                    // 官方接口返回核心字段；兼容含 data 的成功包，但绝不忽略错误码。
                    return data.ContainsKey("data")&&data["data"] is Dictionary<string,object>?WereadJson.Obj(data["data"]):data;
                }
            } catch(WebException e) {
                var response=e.Response as HttpWebResponse;int status=response==null?0:(int)response.StatusCode;if(response!=null)response.Dispose();
                if(status==401||status==403)throw new IOException("微信读书授权无效或已失效，请重新获取授权密钥。");
                if(status==429)throw new IOException("微信读书请求较频繁，请稍后再试；已有记录未更改。");
                throw new IOException("暂时无法连接微信读书，请检查网络后重试；已有记录未更改。");
            }
        }
    }
    public sealed class WereadImporter {
        readonly Func<string,Dictionary<string,object>,Dictionary<string,object>> call;
        readonly Action<string> progress;
        readonly CancellationToken cancel;
        readonly string source;
        readonly int delay;
        public WereadImporter(Func<string,Dictionary<string,object>,Dictionary<string,object>> call,Action<string> progress,CancellationToken cancel,string source,int delay) {this.call=call;this.progress=progress;this.cancel=cancel;this.source=source;this.delay=delay;}
        Dictionary<string,object> Fetch(string route,Dictionary<string,object> data) {cancel.ThrowIfCancellationRequested();if(delay>0&&cancel.WaitHandle.WaitOne(delay))cancel.ThrowIfCancellationRequested();var result=call(route,data);cancel.ThrowIfCancellationRequested();return result;}
        static Dictionary<string,object> Args(params object[] pairs){var d=new Dictionary<string,object>();for(int i=0;i<pairs.Length;i+=2)d[(string)pairs[i]]=pairs[i+1];return d;}
        static void Require(Dictionary<string,object> data,string key){if(!data.ContainsKey(key))throw new InvalidDataException("微信读书返回缺少必要信息（"+key+"），未导入。");}
        public WereadPreview Run(int year) {return Run(year,null);}
        public WereadPreview Run(int year,WereadData previous) {
            bool recent=previous!=null;
            DateTime last; if(previous==null || !DateTime.TryParse(previous.ImportedAt,null,DateTimeStyles.RoundtripKind,out last))last=DateTime.UtcNow.AddDays(-7);
            var since=last.ToUniversalTime().AddHours(8).AddDays(-7).Date;
            var cached=(previous==null?new List<WereadBook>():previous.Books).ToDictionary(b=>b.Id,b=>b);
            var result=new WereadPreview {FetchedAt=DateTime.UtcNow.ToString("o"),Scope=recent?"近期变化（保留历史）":year==0?"全部可用历史":year+" 年",Incremental=recent};
            progress("读取阅读统计…");var overall=Fetch("/readdata/detail",Args("mode","overall","baseTime",0));Require(overall,"totalReadTime");
            var current=WereadJson.ChinaNow;int first=recent?since.Year:year;
            if(!recent&&year==0){string registered=WereadJson.Stamp(WereadJson.Val(overall,"registTime"));if(registered.Length==0)throw new InvalidDataException("微信读书未返回历史起点，请选择具体年份后导入。");first=DateTime.Parse(registered).Year;}
            if(first<2000||first>current.Year)throw new ArgumentException("请选择有效年份。");
            var overallPeriod=ParsePeriod(overall,"overall",new DateTime(recent?2000:first,1,1),current.Date);result.Periods.Add(overallPeriod);
            for(int y=first;y<=(recent||year==0?current.Year:year);y++) {
                progress("读取 "+y+" 年阅读时长…");var start=new DateTime(y,1,1);var end=y==current.Year?current.Date:new DateTime(y,12,31);
                var annual=ParsePeriod(Fetch("/readdata/detail",Args("mode","annually","baseTime",WereadJson.Unix(start.AddDays(1)))),"annually",start,end);result.Periods.Add(annual);
                if(!annual.CompleteDays)for(int month=recent&&y==since.Year?since.Month:1;month<=(y==current.Year?current.Month:12);month++){
                    progress((recent?"更新 ":"补全 ")+y+" 年 "+month+" 月的日期明细…");var a=new DateTime(y,month,1);var b=y==current.Year&&month==current.Month?current.Date:a.AddMonths(1).AddDays(-1);
                    var p=ParsePeriod(Fetch("/readdata/detail",Args("mode","monthly","baseTime",WereadJson.Unix(a.AddDays(1)))),"monthly",a,b);result.Periods.Add(p);
                    if(!p.CompleteDays)result.Warnings.Add(y+" 年 "+month+" 月缺少完整日明细：保留官方月度总量，不拆成虚构阅读时段。");
                }
            }
            // 当前周和月的排行各取一次；年度即使有日明细，也不能代替月排行。
            foreach(string mode in new[]{"weekly","monthly"}) {
                var bounds=PeriodBounds(mode,current.Date);
                if(!result.Periods.Any(p=>p.Mode==mode&&p.Start==bounds.Item1.ToString("yyyy-MM-dd")))result.Periods.Add(ReadPeriod(mode,current.Date));
            }
            progress("读取书架和笔记目录…");var shelf=Fetch("/shelf/sync",Args());Require(shelf,"books");
            foreach(var album in WereadJson.Rows(shelf,"albums")){
                var info=WereadJson.Obj(WereadJson.Val(album,"albumInfo"));var extra=WereadJson.Obj(WereadJson.Val(album,"albumInfoExtra"));string albumId=WereadJson.Text(info,"albumId");
                if(albumId.Length==0)throw new InvalidDataException("微信读书有声内容缺少标识。");
                result.Books.Add(new WereadBook{Id="audio:"+albumId,Title=WereadJson.Text(info,"name"),Author=WereadJson.Text(info,"authorName"),Category="有声书",Cover=Cover(WereadJson.Text(info,"cover")),Url=WereadJson.Link(info),LastRead=WereadJson.Stamp(WereadJson.Val(extra,"lectureReadUpdateTime"))});
            }
            if(WereadJson.Val(shelf,"mp")!=null)result.Warnings.Add("微信读书接口只提供文章收藏入口，不提供其中的文章明细；此次不导入该入口。");
            var books=new Dictionary<string,Dictionary<string,object>>();foreach(var b in WereadJson.Rows(shelf,"books"))PutBook(books,b);
            var noteBooks=new HashSet<string>();var changedNotes=new HashSet<string>();var cursors=new HashSet<string>();object cursor=null;
            for(int page=0;;page++) {
                if(page>=1000)throw new IOException("笔记目录分页异常，已停止导入。");
                var data=Fetch("/user/notebooks",cursor==null?Args("count",100):Args("count",100,"lastSort",cursor));Require(data,"books");
                var rows=WereadJson.Rows(data,"books");foreach(var row in rows){string id=WereadJson.Text(row,"bookId");if(id.Length==0)throw new InvalidDataException("笔记目录缺少书籍标识。");noteBooks.Add(id);
                    string version=String.Join("|",new[]{"sort","noteCount","reviewCount","bookmarkCount"}.Select(k=>WereadJson.Text(row,k)));
                    result.NoteVersions[id]=version;string oldVersion;
                    bool changed=!recent || previous.NoteVersions==null || !previous.NoteVersions.TryGetValue(id,out oldVersion) || oldVersion!=version;
                    if(recent && cached.ContainsKey(id) && (previous.NoteVersions==null || !previous.NoteVersions.ContainsKey(id))) {
                        var sort=WereadJson.Number(row,"sort");changed=!sort.HasValue || sort.Value>=WereadJson.Unix(since);
                    }
                    if(changed)changedNotes.Add(id);
                    var b=WereadJson.Obj(WereadJson.Val(row,"book"));if(!b.ContainsKey("bookId"))b["bookId"]=id;PutBook(books,b);}
                if(!WereadJson.More(data))break;if(rows.Count==0)throw new IOException("笔记目录分页为空，未导入。");cursor=WereadJson.Val(rows.Last(),"sort");if(cursor==null||!cursors.Add(Convert.ToString(cursor)))throw new IOException("笔记目录分页重复，未导入。");
            }
            int index=0;foreach(var entry in books) {
                cancel.ThrowIfCancellationRequested();var b=entry.Value;string id=entry.Key;
                progress((recent?"更新有变化的书目 ":"读取书目与笔记 ")+(++index)+" / "+books.Count+"…");
                string version=String.Join("|",new[]{"readUpdateTime","updateTime","finishReading"}.Select(k=>WereadJson.Text(b,k)));
                result.BookVersions[id]=version;string oldVersion;WereadBook oldBook;
                bool unchanged=recent && cached.TryGetValue(id,out oldBook) && previous.BookVersions!=null && previous.BookVersions.TryGetValue(id,out oldVersion) && oldVersion==version && version!="||";
                if(unchanged) {result.Books.Add(cached[id]);if(changedNotes.Contains(id))ReadNotes(result,cached[id]);continue;}
                var info=Fetch("/book/info",Args("bookId",id));foreach(var item in info)if(item.Value!=null)b[item.Key]=item.Value;
                var rawProgress=Fetch("/book/getprogress",Args("bookId",id));Require(rawProgress,"book");var p=WereadJson.Obj(WereadJson.Val(rawProgress,"book"));
                var n=WereadJson.Number(p,"progress");if(n.HasValue&&n.Value>100)throw new InvalidDataException("阅读进度超出有效范围。");
                // 实际网关 readingTime 与官方 readLongest[].readTime 一致；recordReadingTime 是另一种记录，不能代替。
                var book=new WereadBook{Id=id,Title=WereadJson.Text(b,"title"),Author=WereadJson.Text(b,"author"),Cover=Cover(WereadJson.Text(b,"cover")),Url=WereadJson.Link(b),Category=Category(WereadJson.Val(b,"category")),Progress=n.HasValue?(int?)n.Value:null,Seconds=WereadJson.Number(p,"readingTime"),LastRead=WereadJson.Stamp(WereadJson.Val(p,"updateTime")),FinishedAt=WereadJson.Stamp(WereadJson.Val(p,"finishTime")),Finished=n==100||WereadJson.Number(b,"finishReading")==1};
                if(book.Title.Length==0)book.Title="未命名书籍";result.Books.Add(book);
                if(noteBooks.Contains(id)&&(!recent||changedNotes.Contains(id)))ReadNotes(result,book);
            }
            result.Notes=result.Notes.GroupBy(n=>n.Id).Select(g=>g.Last()).ToList();
            result.FetchedAt=DateTime.UtcNow.ToString("o");return result;
        }
        static string Category(object value){if(value is string)return (string)value;return WereadJson.Text(WereadJson.Obj(value),"title");}
        static string Cover(string value){Uri u;return Uri.TryCreate(value,UriKind.Absolute,out u)&&u.Scheme=="https"&&(u.Host=="cdn.weread.qq.com"||u.Host.EndsWith(".weread.qq.com",StringComparison.OrdinalIgnoreCase))?u.AbsoluteUri:"";}
        static void PutBook(Dictionary<string,Dictionary<string,object>> books,Dictionary<string,object> b){string id=WereadJson.Text(b,"bookId");if(id.Length==0)throw new InvalidDataException("微信读书书籍标识缺失。");if(!books.ContainsKey(id))books[id]=b;else foreach(var item in b)if(item.Value!=null)books[id][item.Key]=item.Value;}
        void ReadNotes(WereadPreview result,WereadBook book) {
            var highlights=Fetch("/book/bookmarklist",Args("bookId",book.Id));Require(highlights,"updated");
            var chapters=WereadJson.Rows(highlights,"chapters").GroupBy(c=>WereadJson.Text(c,"chapterUid")).ToDictionary(g=>g.Key,g=>WereadJson.Text(g.Last(),"title"));
            foreach(var h in WereadJson.Rows(highlights,"updated")){
                if(WereadJson.Number(h,"type")==0)continue;string quote=WereadJson.Text(h,"markText");if(quote.Length==0)continue;
                string chapter;chapters.TryGetValue(WereadJson.Text(h,"chapterUid"),out chapter);
                result.Notes.Add(Note(book,"highlight",WereadJson.Text(h,"bookmarkId"),quote,"",WereadJson.Val(h,"createTime"),chapter));
            }
            object cursor=0;var seen=new HashSet<string>();
            for(int page=0;;page++){
                if(page>=1000)throw new IOException("想法分页异常，已停止导入。");
                var data=Fetch("/review/list/mine",Args("bookid",book.Id,"count",100,"synckey",cursor));Require(data,"reviews");
                foreach(var row in WereadJson.Rows(data,"reviews")){
                    var r=WereadJson.Obj(WereadJson.Val(row,"review"));if(r.Count==0)throw new InvalidDataException("微信读书想法格式异常。");
                    result.Notes.Add(Note(book,"thought",WereadJson.Text(r,"reviewId"),WereadJson.Text(r,"abstract"),WereadJson.Text(r,"content"),WereadJson.Val(r,"createTime"),WereadJson.Text(r,"chapterName")));
                }
                if(!WereadJson.More(data))break;cursor=WereadJson.Val(data,"synckey");if(cursor==null||!seen.Add(Convert.ToString(cursor)))throw new IOException("想法分页重复，未导入。");
            }
        }
        ReadingNote Note(WereadBook b,string kind,string id,string quote,string thought,object stamp,string chapter){
            if(id.Length==0)throw new InvalidDataException("微信读书笔记缺少唯一标识。");
            return new ReadingNote{Id=WereadJson.Id(source+":"+kind+":"+b.Id+":"+id),ExternalId=id,Source="weread",NoteKind=kind,Chapter=chapter??"",ExternalComment=thought,PaperId="weread:"+b.Id,Title=b.Title,Authors=b.Author,Url=b.Url,Doi="",CreatedAt=WereadJson.Stamp(stamp),ContentType="图书",Site="微信读书",Quote=quote,Comment="",Topics=String.IsNullOrEmpty(b.Category)?new string[0]:new[]{b.Category}};
        }
        public static Tuple<DateTime,DateTime> PeriodBounds(string mode,DateTime day) {
            DateTime start,end;
            if(mode=="weekly"){start=day.Date.AddDays(-((int)day.DayOfWeek+6)%7);end=start.AddDays(6);}
            else if(mode=="monthly"){start=new DateTime(day.Year,day.Month,1);end=start.AddMonths(1).AddDays(-1);}
            else if(mode=="annually"){start=new DateTime(day.Year,1,1);end=start.AddYears(1).AddDays(-1);}
            else throw new ArgumentException("请选择周、月或年。");
            if(start>WereadJson.ChinaNow.Date)throw new ArgumentException("该周期尚未开始。");
            return Tuple.Create(start,end>WereadJson.ChinaNow.Date?WereadJson.ChinaNow.Date:end);
        }
        public WereadPeriod ReadPeriod(string mode,DateTime day) {
            var bounds=PeriodBounds(mode,day);
            return ParsePeriod(Fetch("/readdata/detail",Args("mode",mode,"baseTime",WereadJson.Unix(bounds.Item1.AddHours(12)))),mode,bounds.Item1,bounds.Item2);
        }
        public static WereadPeriod ParsePeriod(Dictionary<string,object> raw,string mode,DateTime start,DateTime end) {
            var seconds=WereadJson.Number(raw,"totalReadTime");if(!seconds.HasValue)throw new InvalidDataException("微信读书统计缺少总时长。");
            var p=new WereadPeriod{Id=mode+":"+(mode=="overall"?"all":start.ToString("yyyy-MM-dd")),Mode=mode,Start=start.ToString("yyyy-MM-dd"),End=end.ToString("yyyy-MM-dd"),Seconds=seconds.Value,ReadSeconds=WereadJson.Number(raw,"wrReadTime"),ListenSeconds=WereadJson.Number(raw,"wrListenTime")};
            p.FetchedAt=DateTime.UtcNow.ToString("o");p.ReadDays=WereadJson.Number(raw,"readDays");p.DayAverage=WereadJson.Number(raw,"dayAverageReadTime");p.Compare=WereadJson.Number(raw,"compare",true);
            p.HasRanking=raw.ContainsKey("readLongest");
            foreach(var row in WereadJson.Rows(raw,"readLongest").Take(10)) {
                var book=WereadJson.Obj(WereadJson.Val(row,"book"));bool audio=book.Count==0;
                if(audio)book=WereadJson.Obj(WereadJson.Val(row,"albumInfo"));
                string id=WereadJson.Text(book,audio?"albumId":"bookId");var value=WereadJson.Number(row,"readTime");
                if(id.Length==0||!value.HasValue||value.Value<0)continue;
                p.Ranking.Add(new WereadBook{Id=(audio?"audio:":"")+id,Title=WereadJson.Text(book,audio?"name":"title"),Author=WereadJson.Text(book,audio?"authorName":"author"),Cover=Cover(WereadJson.Text(book,"cover")),Url=WereadJson.Link(book),Category=audio?"有声书":"图书",Seconds=value});
            }
            foreach(var row in WereadJson.Rows(raw,"readStat")){string label=WereadJson.Text(row,"stat"),value=WereadJson.Text(row,"counts");if(label.Length>0&&value.Length>0)p.Stats[label]=value;}
            foreach(var row in WereadJson.Rows(raw,"preferCategory")){var value=WereadJson.Number(row,"readingTime");string title=WereadJson.Text(row,"categoryTitle");if(value>0&&title.Length>0)p.Categories.Add(new WereadCategory{Title=title,Seconds=value.Value});}
            object daily=WereadJson.Val(raw,"dailyReadTimes");if(daily==null&&(mode=="monthly"||mode=="weekly"))daily=WereadJson.Val(raw,"readTimes");
            var values=daily as Dictionary<string,object>;
            if(values!=null){foreach(var entry in values){long stamp;if(!Int64.TryParse(entry.Key,out stamp))throw new InvalidDataException("微信读书日期明细格式异常。");string day=WereadJson.Day(stamp);if(String.CompareOrdinal(day,p.Start)<0||String.CompareOrdinal(day,p.End)>0)continue;double v=WereadJson.Number(values,entry.Key).Value;if(v>86400)throw new InvalidDataException("微信读书单日时长超出有效范围。");if(p.Days.ContainsKey(day))throw new InvalidDataException("微信读书日期明细重复。");p.Days[day]=v;}
                p.CompleteDays=Math.Abs(p.Days.Values.Sum()-p.Seconds)<1;
                if(p.CompleteDays)for(var day=start;day<=end;day=day.AddDays(1)){string key=day.ToString("yyyy-MM-dd");if(!p.Days.ContainsKey(key))p.Days[key]=0;}
            }
            return p;
        }
        public static void Merge(Database db,WereadPreview preview) {
            // 按书籍标识合并，近期刷新不会移除旧书或本地笔记。
            foreach(var book in preview.Books){db.Weread.Books.RemoveAll(b=>b.Id==book.Id);db.Weread.Books.Add(book);}
            if(db.Weread.BookVersions==null)db.Weread.BookVersions=new Dictionary<string,string>();
            if(db.Weread.NoteVersions==null)db.Weread.NoteVersions=new Dictionary<string,string>();
            foreach(var entry in preview.BookVersions)db.Weread.BookVersions[entry.Key]=entry.Value;
            foreach(var entry in preview.NoteVersions)db.Weread.NoteVersions[entry.Key]=entry.Value;
            var years=preview.Periods.Where(p=>p.Mode=="annually"&&(!preview.Incremental||p.CompleteDays)).Select(p=>p.Start.Substring(0,4)).ToArray();
            // 保留已查询的历史排行；仅清理旧版不带排行的月度补全记录。
            db.Weread.Periods.RemoveAll(p=>p.Mode=="monthly"&&!p.HasRanking&&years.Contains(p.Start.Substring(0,4)));
            foreach(var p in preview.Periods){db.Weread.Periods.RemoveAll(old=>old.Id==p.Id);db.Weread.Periods.Add(p);}
            foreach(var n in preview.Notes){if(db.DeletedNoteIds.Contains(n.Id))continue;var old=db.Notes.FirstOrDefault(v=>v.Id==n.Id);if(old!=null){n.Comment=old.Comment;db.Notes.Remove(old);}db.Notes.Add(n);}
            db.Weread.ImportedAt=preview.FetchedAt;db.NotesRevision++;
        }
    }
    public static class ReadingTotals {
        public class Selection { public double Seconds;public HashSet<string> Covered=new HashSet<string>(); }
        public static Dictionary<string,double> OfficialDays(Database db){
            var days=new Dictionary<string,double>();
            // 月度数据比年度数据更细；重复导入替换同周期，不累加同一份统计。
            foreach(var p in db.Weread.Periods.Where(p=>p.CompleteDays).OrderBy(p=>p.FetchedAt??""))foreach(var day in p.Days)days[day.Key]=day.Value;return days;
        }
        public static bool IsWeread(ReadingSession s){return ReadingPolicy.IsWeread(s.Url,s.Site);}
        public static Selection OfficialRange(Database db,string start,string end){
            var result=new Selection();
            foreach(var p in db.Weread.Periods.Where(p=>p.Mode!="overall"&&String.CompareOrdinal(p.Start,start)>=0&&String.CompareOrdinal(p.End,end)<=0).OrderByDescending(p=>(DateTime.Parse(p.End)-DateTime.Parse(p.Start)).TotalDays).ThenByDescending(p=>p.FetchedAt??"")){
                var dates=new List<string>();for(var d=DateTime.ParseExact(p.Start,"yyyy-MM-dd",CultureInfo.InvariantCulture);d<=DateTime.ParseExact(p.End,"yyyy-MM-dd",CultureInfo.InvariantCulture);d=d.AddDays(1))dates.Add(d.ToString("yyyy-MM-dd"));
                if(dates.Any(d=>result.Covered.Contains(d)))continue;result.Seconds+=p.Seconds;foreach(var d in dates)result.Covered.Add(d);
            }
            foreach(var day in OfficialDays(db))if(String.CompareOrdinal(day.Key,start)>=0&&String.CompareOrdinal(day.Key,end)<=0&&!result.Covered.Contains(day.Key)){result.Seconds+=day.Value;result.Covered.Add(day.Key);}return result;
        }
        public static List<ReadingSession> Local(Database db,string start,string end){return db.Sessions.Where(s=>String.CompareOrdinal(s.Date,start)>=0&&String.CompareOrdinal(s.Date,end)<=0&&ReadingPolicy.CountLocal(db,s.Url,s.Site)).ToList();}
        public static double Total(Database db,string start,string end){return Local(db,start,end).Sum(s=>s.Seconds)+OfficialRange(db,start,end).Seconds;}
    }
    public sealed class WereadConnection {
        readonly string file;
        public WereadConnection(string directory){file=Path.Combine(directory,"weread-authorization.bin");}
        public bool Configured {get{return File.Exists(file);}}
        public Dictionary<string,object> Read(){try{return Storage.Json().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser)));}catch{throw new IOException("无法读取微信读书授权，请在本机重新配置。");}}
        public void Save(string key){
            if(!System.Text.RegularExpressions.Regex.IsMatch(key??"",@"^wrk-[A-Za-z0-9_\-\.~+/=]{8,1000}$"))throw new ArgumentException("请填写微信读书官方页面提供的授权密钥（wrk- 开头）。");
            var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(Storage.Json().Serialize(new{key=key})),null,DataProtectionScope.CurrentUser);
            string temporary=file+".new";File.WriteAllBytes(temporary,bytes);if(File.Exists(file))File.Replace(temporary,file,null);else File.Move(temporary,file);
        }
        public void Remove(){if(File.Exists(file))File.Delete(file);}
    }
}
