using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ReadingFootprint {
    public class ReportJob { public string Id,HtmlPath,PdfPath,State="正在排版",Error=""; }
    public static class Report {
        static string E(string s){return System.Net.WebUtility.HtmlEncode(s??"");}
        static DateTime Day(string value){DateTime d;if(!DateTime.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out d))throw new ArgumentException("请选择有效日期");return d;}
        static DateTime NoteDay(ReadingNote note){DateTimeOffset value;return DateTimeOffset.TryParse(note.CreatedAt,CultureInfo.InvariantCulture,DateTimeStyles.None,out value)?value.LocalDateTime.Date:DateTime.MinValue;}
        public static ReportJob Build(Database data,string directory,string first,string last,string paperId="",bool allTime=false) {
            DateTime start=Day(first),end=Day(last);if(end<start)throw new ArgumentException("结束日期不能早于开始日期");
            var notes=data.Notes.Where(n=>String.IsNullOrEmpty(n.SourceDeletedAt)&&(String.IsNullOrEmpty(paperId)||n.PaperId==paperId)&&(allTime||NoteDay(n)>=start&&NoteDay(n)<=end)).OrderBy(n=>n.CreatedAt).ToList();
            var sessions=ReadingTotals.Local(data,allTime?"0001-01-01":first,allTime?"9999-12-31":last).Where(s=>s.Seconds>0&&(String.IsNullOrEmpty(paperId)||s.PaperId==paperId)).ToList();
            if(allTime){var dates=notes.Select(NoteDay).Where(d=>d!=DateTime.MinValue).Concat(sessions.Select(s=>Day(s.Date))).ToList();if(String.IsNullOrEmpty(paperId))dates.AddRange(data.Weread.Periods.Where(p=>p.Mode!="overall").SelectMany(p=>new[]{Day(p.Start),Day(p.End)}));start=dates.Count==0?DateTime.Today:dates.Min();end=dates.Count==0?DateTime.Today:dates.Max();}
            if(notes.Count==0&&sessions.Count==0&&(!String.IsNullOrEmpty(paperId)||ReadingTotals.Total(data,start.ToString("yyyy-MM-dd"),end.ToString("yyyy-MM-dd"))<=0))throw new ArgumentException("所选读物与时间范围没有笔记或阅读记录");
            var job=new ReportJob{Id=Guid.NewGuid().ToString("N")};string exports=Path.Combine(directory,"exports");Directory.CreateDirectory(exports);
            string name="阅读手记-"+first+"_"+last+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+job.Id.Substring(0,6);
            job.HtmlPath=Path.Combine(exports,name+".html");job.PdfPath=Path.Combine(exports,name+".pdf");
            File.WriteAllText(job.HtmlPath,Html(notes,sessions,start,end,data,paperId,allTime),new UTF8Encoding(false));return job;
        }
        public static string Html(List<ReadingNote> notes,List<ReadingSession> sessions,DateTime start,DateTime end,Database data=null,string paperId="",bool allTime=false) {
            var b=new StringBuilder();bool compact=notes.Count<=2&&notes.Sum(n=>(n.Quote??"").Length+(n.Comment??"").Length+(n.ExternalComment??"").Length)<1500;
            string title=start.Year==end.Year?start.Year+" 阅读手记":"我的阅读手记";
            bool selectedBook=!String.IsNullOrEmpty(paperId),officialBook=selectedBook&&paperId.StartsWith("weread:");
            var importedBook=data==null||!officialBook?null:data.Weread.Books.FirstOrDefault(v=>"weread:"+v.Id==paperId);
            if(selectedBook)title=(importedBook!=null?importedBook.Title:notes.Count>0?notes[0].Title:sessions.First().Title)+" · 阅读手记";
            double minutes=(data==null||selectedBook?sessions.Sum(s=>s.Seconds):ReadingTotals.Total(data,start.ToString("yyyy-MM-dd"),end.ToString("yyyy-MM-dd")))/60;int days=notes.Select(NoteDay).Where(d=>d!=DateTime.MinValue).Select(d=>d.ToString("yyyy-MM-dd")).Concat(sessions.Select(s=>s.Date)).Concat(data==null||selectedBook?new string[0]:ReadingTotals.OfficialDays(data).Where(d=>d.Value>0&&String.CompareOrdinal(d.Key,start.ToString("yyyy-MM-dd"))>=0&&String.CompareOrdinal(d.Key,end.ToString("yyyy-MM-dd"))<=0).Select(d=>d.Key)).Distinct().Count(),books=sessions.Select(s=>s.PaperId).Concat(notes.Select(n=>n.PaperId)).Distinct().Count();
            b.Append("<!doctype html><html lang='zh-CN'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>"+E(title)+"</title><style>");
            b.Append(@"@page{size:A4;margin:19mm 18mm 18mm;@bottom-left{content:'阅读足迹 · 阅读手记';font:8px 'Microsoft YaHei UI';color:#93a0b2}@bottom-right{content:counter(page);font:9px 'Segoe UI';color:#93a0b2}}*{box-sizing:border-box}body{margin:0;color:#233955;background:#edf2f9;font:13px/1.85 'Microsoft YaHei UI','Segoe UI',sans-serif;-webkit-print-color-adjust:exact;print-color-adjust:exact}.sheet{max-width:794px;margin:30px auto;background:white;padding:64px 68px;box-shadow:0 10px 60px #243c6410}.brand{display:flex;align-items:center;gap:9px;font-size:11px;letter-spacing:2px;color:#58789f}.brand svg{width:28px;height:28px}.eyebrow{font:10px 'Segoe UI',sans-serif;color:#6b8bb6;letter-spacing:3px}.cover{padding:0 0 34px;border-bottom:1px solid #dfe8f4}.cover h1{font-size:46px;line-height:1.25;letter-spacing:-1px;font-weight:400;margin:60px 0 18px;color:#234c80}.subtitle{font-family:SimSun,'Songti SC',serif;font-size:19px;color:#6b819e;margin:0 0 30px}.dates{font-size:11px;color:#8191a7}.stats{display:flex;margin:42px 0 12px;padding:23px 0;border-top:1px solid #e8eef7;border-bottom:1px solid #e8eef7;gap:25px}.stat{flex:1}.stat strong{display:block;font:36px/1.2 'Segoe UI',sans-serif;font-weight:300;color:#2874e8}.stat span{display:block;font-size:10px;color:#8191a7;margin-top:7px}.chart-title{font-size:12px;font-weight:500;margin:27px 0 16px}.chart{display:flex;align-items:flex-end;gap:7px;height:95px}.bar{flex:1;min-width:0;display:flex;flex-direction:column;align-items:center;justify-content:flex-end;gap:7px;height:100%}.bar i{display:block;width:100%;max-width:24px;background:#99bdf2;border-radius:2px 2px 0 0}.bar span{font-size:8px;color:#8191a7;white-space:nowrap}.chart-note{font-size:9px;color:#93a0b2;margin-top:13px}.section-label{font-size:10px;letter-spacing:2px;color:#8191a7;margin:35px 0 16px}.book{margin:0 0 36px;break-before:auto}.compact .book{break-before:auto}.book-head{break-inside:avoid;break-after:avoid;border-top:2px solid #2874e8;padding-top:20px}.number{font:11px 'Segoe UI',sans-serif;color:#2874e8;letter-spacing:2px}.book h2{font-size:23px;line-height:1.55;font-weight:500;overflow-wrap:anywhere;margin:12px 0}.meta{font-size:10px;color:#8191a7;margin:0 0 25px}.note{break-inside:avoid;padding:0 0 22px;margin:0 0 23px;border-bottom:1px solid #e8eef7}.stamp{font-size:9px;color:#93a0b2;letter-spacing:1px;margin-bottom:12px;break-after:avoid}.quote{font-family:SimSun,'Songti SC','Microsoft YaHei',serif;font-size:15px;line-height:2;white-space:pre-wrap;overflow-wrap:anywhere;margin:0;padding-left:17px;border-left:2px solid #a8c7f5;orphans:3;widows:3}.thought{background:#f3f7fd;padding:15px 18px;margin-top:20px}.thought strong{font-size:10px;color:#6482ab;font-weight:400}.thought p{margin:6px 0 0;white-space:pre-wrap;overflow-wrap:anywhere;font-size:12px;orphans:3;widows:3}.source{margin-top:12px;font-size:9px;color:#8c9bb0;overflow-wrap:anywhere}a{color:#547eaf;text-decoration:none}.closing{padding-top:20px;margin-top:30px;border-top:1px solid #dfe8f4;font-size:10px;color:#93a0b2;display:flex;justify-content:space-between;gap:20px}.empty{color:#8191a7;padding:30px 0}.compact .cover h1{margin-top:34px;font-size:37px}.compact .stats{margin-top:25px}.compact .chart,.compact .chart-title{display:none}.compact .section-label{margin-top:24px}@media print{body{background:white}.sheet{margin:0;padding:0;max-width:none;box-shadow:none}.cover{min-height:239mm;border-bottom:0;break-after:page}.compact .cover{min-height:0;border-bottom:1px solid #dfe8f4;break-after:auto}.section-label{break-after:avoid;margin-top:0}.book:first-of-type{break-before:auto}.closing{break-inside:avoid}a{color:#547eaf}}@media(max-width:650px){.sheet{padding:30px 24px;margin:0}.cover h1{font-size:36px}.stats{gap:14px}.stat strong{font-size:28px}}");
            b.Append("</style></head><body><main class='sheet "+(compact?"compact":"")+"'><section class='cover'><div class='brand'><svg viewBox='0 0 64 64' xmlns='http://www.w3.org/2000/svg'><rect width='64' height='64' rx='15' fill='#2874e8'/><path d='M15 17h11a3 3 0 0 1 3 3v28l-8.5-7-8.5 7V20a3 3 0 0 1 3-3Z' fill='white'/><path d='M35 13a20 20 0 1 1 0 40M39 25v10l8 5' fill='none' stroke='white' stroke-width='4.8' stroke-linecap='round' stroke-linejoin='round'/></svg>阅读足迹</div><h1>"+E(title)+"</h1><p class='subtitle'>读过的文字，留下的想法。</p><div class='dates'>"+(allTime?"不限时间 · 包含日期未提供的笔记":start.ToString("yyyy.MM.dd")+" — "+end.ToString("yyyy.MM.dd"))+"</div><div class='stats'>");
            string[] values={Math.Round(minutes,1).ToString("0.#",CultureInfo.InvariantCulture),books.ToString(),notes.Count.ToString(),days.ToString()};string[] labels={"分钟阅读 / 收听","项本机读物与笔记来源","条笔记","天有日期明细"};
            if(officialBook){values[0]=importedBook==null||!importedBook.Seconds.HasValue?"—":Math.Round(importedBook.Seconds.Value/60,1).ToString("0.#",CultureInfo.InvariantCulture);labels[0]="分钟 · 本书官方累计";}labels[1]="项读物与笔记来源";
            for(int i=0;i<values.Length;i++)b.Append("<div class='stat'><strong>"+values[i]+"</strong><span>"+labels[i]+"</span></div>");
            if(!officialBook){b.Append("</div><h3 class='chart-title'>阅读的日常</h3><div class='chart'>");
            string grouping=(end-start).TotalDays<=31?"yyyy-MM-dd":(end-start).TotalDays<=366?"yyyy-MM":"yyyy";
            var bins=new List<KeyValuePair<string,double>>();DateTime cursor=start;
            while(cursor<=end){string key=cursor.ToString(grouping);DateTime stop=grouping=="yyyy-MM-dd"?cursor:grouping=="yyyy-MM"?new DateTime(cursor.Year,cursor.Month,1).AddMonths(1).AddDays(-1):new DateTime(cursor.Year,12,31);if(stop>end)stop=end;bins.Add(new KeyValuePair<string,double>(key,(data==null||selectedBook?sessions.Where(s=>s.Date.StartsWith(key)).Sum(s=>s.Seconds):ReadingTotals.Total(data,cursor.ToString("yyyy-MM-dd"),stop.ToString("yyyy-MM-dd")))/60));cursor=grouping=="yyyy-MM-dd"?cursor.AddDays(1):grouping=="yyyy-MM"?new DateTime(cursor.Year,cursor.Month,1).AddMonths(1):new DateTime(cursor.Year+1,1,1);}
            double max=Math.Max(1,bins.Max(x=>x.Value));int index=0;
            foreach(var bin in bins){string label=grouping=="yyyy"?bin.Key:bin.Key.Substring(bin.Key.Length-2);if(bins.Count>20&&index++%3!=0)label="";b.Append("<div class='bar' title='"+bin.Key+" · "+Math.Round(bin.Value,1)+" 分钟'><i style='height:"+Math.Max(2,Math.Round(bin.Value/max*67)).ToString(CultureInfo.InvariantCulture)+"px'></i><span>"+E(label)+"</span></div>");}
            b.Append("</div><p class='chart-note'>"+(selectedBook?"时长与图表仅包含这项读物的本机阅读。":"微信读书只采用官方时长，其他网站采用本机计时。完整周期采用官方总量；缺少日明细时不推算。")+"</p>");}
            else b.Append("</div><p class='chart-note'>本书时长为微信读书官方累计值，不代表所选笔记时间段的阅读时长。未提供单本分日时长，因此不绘制时长分布。</p>");
            b.Append("</section><p class='section-label'>摘录与想法 · "+notes.Select(n=>n.PaperId).Distinct().Count()+" 项内容</p>");
            int number=0;
            foreach(var book in notes.GroupBy(n=>n.PaperId)){
                var first=book.First();b.Append("<section class='book'><header class='book-head'><div class='number'>"+(++number).ToString("00")+" / READING NOTES</div><h2>"+E(first.Title)+"</h2><p class='meta'>"+E(String.Join(" · ",new[]{first.ContentType,first.Site,first.Authors,book.Count()+" 条摘录"}.Where(s=>!String.IsNullOrEmpty(s))))+"</p></header>");
                foreach(var note in book){
                    b.Append("<article class='note'><div class='stamp'>"+(NoteDay(note)==DateTime.MinValue?"日期未提供":DateTimeOffset.Parse(note.CreatedAt).ToLocalTime().ToString("yyyy.MM.dd · HH:mm"))+(String.IsNullOrEmpty(note.Chapter)?"":" · "+E(note.Chapter))+"</div>");
                    if(!String.IsNullOrWhiteSpace(note.Quote))b.Append("<blockquote class='quote'>"+E(note.Quote)+"</blockquote>");
                    if(!String.IsNullOrWhiteSpace(note.Translation))b.Append("<div class='thought'><strong>中文译文</strong><p>"+E(note.Translation)+"</p></div>");
                    if(!String.IsNullOrWhiteSpace(note.ExternalComment))b.Append("<div class='thought'><strong>"+(note.Source=="zotero"?"Zotero 原批注":"微信读书中的想法")+"</strong><p>"+E(note.ExternalComment)+"</p></div>");
                    if(!String.IsNullOrWhiteSpace(note.Comment))b.Append("<div class='thought'><strong>我的想法 / 本地补充</strong><p>"+E(note.Comment)+"</p></div>");
                    if(!String.IsNullOrEmpty(note.Url))b.Append("<div class='source'><a href='"+E(note.Url)+"'>回到原文 ↗</a> · "+E(note.Url)+(String.IsNullOrEmpty(note.Doi)?"":"<br>DOI: "+E(note.Doi))+"</div>");
                    else b.Append("<div class='source'>来源："+E(note.Site)+" · 原文链接未提供</div>");
                    b.Append("</article>");
                }b.Append("</section>");
            }
            if(notes.Count==0)b.Append("<p class='empty'>这段时间还没有保存摘录。</p>");
            b.Append("<footer class='closing'><span>阅读足迹 · 我的阅读手记</span><span>生成于 "+DateTime.Now.ToString("yyyy.MM.dd")+(allTime?" · 不限时间":" · 仅包含所选时段")+"</span></footer></main></body></html>");return b.ToString();
        }
        // 独立、不激活的离屏窗口负责排版，不改变读者的前台窗口。
        sealed class PrintWindow : Form {
            protected override bool ShowWithoutActivation {get{return true;}}
            protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}}
        }
        public static async void Print(ReportJob job,string directory) {
            using(var form=new PrintWindow{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-32000,-32000),Size=new Size(800,1100),Opacity=0})
            using(var view=new WebView2{Dock=DockStyle.Fill}){
                try {
                    form.Controls.Add(view);form.Show();
                    var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(directory,"report-cache"));await view.EnsureCoreWebView2Async(env);
                    view.CoreWebView2.Settings.IsScriptEnabled=false;
                    var loaded=new TaskCompletionSource<bool>();
                    view.CoreWebView2.NavigationCompleted+=delegate(object sender,CoreWebView2NavigationCompletedEventArgs e){loaded.TrySetResult(e.IsSuccess);};
                    view.CoreWebView2.Navigate(new Uri(job.HtmlPath).AbsoluteUri);
                    if(await Task.WhenAny(loaded.Task,Task.Delay(30000))!=loaded.Task||!await loaded.Task)throw new IOException("手记页面加载失败");
                    var settings=env.CreatePrintSettings();settings.ShouldPrintBackgrounds=true;settings.ShouldPrintHeaderAndFooter=false;settings.PageWidth=8.2677;settings.PageHeight=11.6929;
                    if(!await view.CoreWebView2.PrintToPdfAsync(job.PdfPath,settings))throw new IOException("PDF 生成失败");
                    job.State="已完成";
                }catch(Exception error){job.Error=error.Message;job.State="导出失败";}finally{form.Close();}
            }
        }
    }
}
