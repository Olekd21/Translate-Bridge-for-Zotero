using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

namespace ReadingFootprint {
    public class WereadPeriodJob {public string state="loading",error="",attemptAt=DateTime.UtcNow.ToString("o");}
    public partial class TrayApp {
        WereadJob wereadJob=new WereadJob();
        readonly object wereadPeriodGate=new object();
        readonly Dictionary<string,WereadPeriodJob> wereadPeriodJobs=new Dictionary<string,WereadPeriodJob>();
        CancellationTokenSource wereadCancel;
        DateTime nextWereadCheck=DateTime.UtcNow.AddSeconds(45);
        WereadConnection WereadAuth {get{return new WereadConnection(Path.GetDirectoryName(path));}}
        // 由本机托盘驱动；重启后按保存的上次尝试时间计算，不补跑错过的次数。
        static DateTime WereadDue(WereadData data) {
            DateTime stamp;
            string value=String.IsNullOrEmpty(data.LastAttemptAt)?data.ImportedAt:data.LastAttemptAt;
            return DateTime.TryParse(value,null,System.Globalization.DateTimeStyles.RoundtripKind,out stamp)?stamp.ToUniversalTime().AddHours(2):DateTime.MinValue;
        }
        void CheckWereadSchedule() {
            if(DateTime.UtcNow<nextWereadCheck || failedSave || !engine.Data.Weread.AutoUpdate || !WereadAuth.Configured || String.IsNullOrEmpty(engine.Data.Weread.ImportedAt) || wereadJob.State=="running" || wereadJob.State=="ready" || DateTime.UtcNow<WereadDue(engine.Data.Weread))return;
            nextWereadCheck=DateTime.UtcNow.AddHours(2);
            try {StartWeread(0,true,true);}catch(Exception e){wereadJob=new WereadJob{State="error",Message="自动更新未完成",Error=e is IOException?e.Message:"自动更新暂不可用，已有记录保留。"};}
        }
        object WereadStatus(){var p=wereadJob.Preview;return new {configured=WereadAuth.Configured,data=engine.Data.Weread,periodJobs=wereadPeriodJobs,autoUpdate=engine.Data.Weread.AutoUpdate,nextUpdate=WereadDue(engine.Data.Weread).ToString("o"),job=new{state=wereadJob.State,message=wereadJob.Message,error=wereadJob.Error,id=p==null?"":p.Id,scope=p==null?"":p.Scope,books=p==null?0:p.Books.Count,notes=p==null?0:p.Notes.Count,newNotes=p==null?0:p.Notes.Count(n=>!engine.Data.DeletedNoteIds.Contains(n.Id)&&!engine.Data.Notes.Any(old=>old.Id==n.Id)),warnings=p==null?new string[0]:p.Warnings.ToArray(),seconds=p==null?0:p.Periods.Where(v=>v.Mode=="annually").Sum(v=>v.Seconds)}};}
        void CommitWeread(WereadPreview preview) {
            if(failedSave)throw new IOException("请先解决记录保存错误，再导入微信读书。");
            var candidate=Storage.Json().Deserialize<Database>(Storage.Json().Serialize(engine.Data));WereadImporter.Merge(candidate,preview);
            Storage.Save(path,candidate);engine.Reset();engine.Data=candidate;engine.Dirty=false;
        }
        void StartWeread(int year,bool recent,bool automatic) {
            if(!WereadAuth.Configured)throw new InvalidOperationException("请先保存微信读书授权密钥。");
            if(failedSave)throw new IOException("请先解决本机记录保存错误。");
            var gateway=new WereadGateway(WereadJson.Text(WereadAuth.Read(),"key"));
            var previous=recent?Storage.Json().Deserialize<WereadData>(Storage.Json().Serialize(engine.Data.Weread)):null;
            // 调度元数据也原子写入；失败不推进成功同步点。
            var candidate=Storage.Json().Deserialize<Database>(Storage.Json().Serialize(engine.Data));
            candidate.Weread.LastAttemptAt=DateTime.UtcNow.ToString("o");Storage.Save(path,candidate);
            // 只替换调度字段，保留计时器当前会话的对象引用。
            engine.Data.Weread.LastAttemptAt=candidate.Weread.LastAttemptAt;engine.Dirty=false;
            wereadCancel=new CancellationTokenSource();var cancellation=wereadCancel.Token;
            var job=new WereadJob{State="running",Message=recent?"正在更新近期变化…":"正在读取历史数据…"};wereadJob=job;
            ThreadPool.QueueUserWorkItem(delegate {
                try {
                    var importer=new WereadImporter(gateway.Call,message=>{lock(gate){job.Message=message;}},cancellation,"weread",350);
                    WereadPreview preview;lock(wereadPeriodGate){preview=importer.Run(year,previous);}
                    lock(gate){
                        cancellation.ThrowIfCancellationRequested();
                        if(automatic){CommitWeread(preview);job.State="done";job.Message="近期阅读与笔记已自动更新。"+(preview.Warnings.Count>0?"部分日期明细未提供，已保留官方周期总量。":"");}
                        else {job.Preview=preview;job.State="ready";job.Message="已读取，确认后保存到本机。";}
                    }
                }catch(OperationCanceledException){lock(gate){job.State="idle";job.Message="已取消，已有记录未更改。";job.Preview=null;}}
                catch(Exception e){lock(gate){job.State="error";job.Error=e is IOException||e is ArgumentException?e.Message:"微信读书返回格式与当前版本不兼容，已有记录未更改。";job.Message="读取未完成";job.Preview=null;}}
            });
        }
        Tuple<int,string,byte[]> HandleWeread(string method,string route,string body){
            if(method=="GET"&&route=="/api/weread/state")return Response(WereadStatus());
            if(method!="POST")throw new ArgumentException("未知微信读书操作。");
            var data=Storage.Json().Deserialize<Dictionary<string,object>>(body);
            if(route=="/api/weread/period")return RequestWereadPeriod(data);
            if(route=="/api/weread/cancel"){if(wereadCancel!=null)wereadCancel.Cancel();wereadJob.Preview=null;if(wereadJob.State!="running"){wereadJob.State="idle";wereadJob.Message="已取消预览";}return Response(new{ok=true});}
            if(route=="/api/weread/schedule"){
                var candidate=Storage.Json().Deserialize<Database>(Storage.Json().Serialize(engine.Data));candidate.Weread.AutoUpdate=Convert.ToBoolean(WereadJson.Val(data,"enabled"));Storage.Save(path,candidate);engine.Data.Weread.AutoUpdate=candidate.Weread.AutoUpdate;engine.Dirty=false;return Response(new{ok=true});
            }
            if(wereadJob.State=="running")throw new InvalidOperationException("正在读取微信读书，请等待完成或先取消。");
            if(route=="/api/weread/config"){
                WereadAuth.Save(Get(data,"key",1100));wereadJob=new WereadJob{Message="授权已在本机加密保存，请读取数据验证连接。"};return Response(new{ok=true});
            }
            if(route=="/api/weread/disconnect"){
                WereadAuth.Remove();wereadJob=new WereadJob{Message="授权已移除，已导入的阅读记录仍然保留。"};return Response(new{ok=true});
            }
            if(route=="/api/weread/start"){
                int year=Convert.ToInt32(WereadJson.Val(data,"year"));if(year!=0&&(year<2000||year>WereadJson.ChinaNow.Year))throw new ArgumentException("请选择有效年份。");
                bool recent=Get(data,"mode",20)!="history"&&!String.IsNullOrEmpty(engine.Data.Weread.ImportedAt);
                StartWeread(year,recent,false);return Response(new{ok=true});
            }
            if(route=="/api/weread/commit"){
                var p=wereadJob.Preview;if(wereadJob.State!="ready"||p==null||p.Id!=Get(data,"id",64))throw new ArgumentException("预览已过期，请重新读取数据。");
                CommitWeread(p);wereadJob.State="done";wereadJob.Message="已保存，下次只更新近期变化。";wereadJob.Preview=null;return Response(new{ok=true});
            }
            throw new ArgumentException("未知微信读书操作。");
        }
        Tuple<int,string,byte[]> RequestWereadPeriod(Dictionary<string,object> data) {
            string mode=Get(data,"mode",20);DateTime day;
            if(!DateTime.TryParseExact(Get(data,"date",10),"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out day)||day.Year<2000)throw new ArgumentException("请选择有效日期。");
            var bounds=WereadImporter.PeriodBounds(mode,day);string id=mode+":"+bounds.Item1.ToString("yyyy-MM-dd");
            var existing=engine.Data.Weread.Periods.FirstOrDefault(p=>p.Id==id);DateTime fetched;
            if(existing!=null&&DateTime.TryParse(existing.FetchedAt,out fetched)&&DateTime.UtcNow-fetched.ToUniversalTime()<TimeSpan.FromHours(2))return Response(new{state="ready",id=id});
            WereadPeriodJob previous;
            if(wereadPeriodJobs.TryGetValue(id,out previous)&&(previous.state=="loading"||previous.state=="error"&&DateTime.UtcNow-DateTime.Parse(previous.attemptAt).ToUniversalTime()<TimeSpan.FromHours(2)))return Response(new{state=previous.state,error=previous.error,id=id});
            if(!WereadAuth.Configured)return Response(new{state="error",error="请先连接微信读书；已导入的记录仍可查看。",id=id});
            if(failedSave)throw new IOException("请先解决本机记录保存错误。");
            if(wereadPeriodJobs.Values.Count(j=>j.state=="loading")>=12)return Response(new{state="error",error="正在读取其他周期，请稍后再试。",id=id});
            var gateway=new WereadGateway(WereadJson.Text(WereadAuth.Read(),"key"));var job=new WereadPeriodJob();wereadPeriodJobs[id]=job;
            ThreadPool.QueueUserWorkItem(delegate {
                try {
                    WereadPeriod period;lock(wereadPeriodGate){period=new WereadImporter(gateway.Call,s=>{},CancellationToken.None,"weread",350).ReadPeriod(mode,day);}
                    lock(gate){
                        if(failedSave)throw new IOException("本机保存失败，已有阅读记录未更改。");
                        var candidate=Storage.Json().Deserialize<Database>(Storage.Json().Serialize(engine.Data));candidate.Weread.Periods.RemoveAll(p=>p.Id==id);candidate.Weread.Periods.Add(period);
                        Storage.Save(path,candidate);engine.Data.Weread.Periods=candidate.Weread.Periods;engine.Dirty=false;job.state="ready";
                    }
                }catch(Exception e){lock(gate){job.state="error";job.error=e is IOException||e is ArgumentException?e.Message:"周期数据暂不可用，已有记录保留。";}}
            });
            return Response(new{state="loading",id=id});
        }
    }
}
