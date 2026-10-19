using System;
using System.IO;
using System.Net;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace ReadingFootprint {
    public partial class TrayApp { readonly object bridgeGate=new object(); }
    // 仅转发到本机 Zotero 的既有接口；凭据与阅读数据、导出分开保存。
    public sealed class ZoteroConnection {
        readonly string file;
        public ZoteroConnection(string directory){file=Path.Combine(directory,"zotero-authorization.bin");}
        public bool Configured {get{return File.Exists(file);}}
        public void Save(string token){
            if(!System.Text.RegularExpressions.Regex.IsMatch(token??"",@"^[a-fA-F0-9]{64}$"))throw new ArgumentException("请填写完整的 Zotero 配对码。");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(token),null,DataProtectionScope.CurrentUser);
            File.WriteAllBytes(file+".new",bytes);if(File.Exists(file))File.Replace(file+".new",file,null);else File.Move(file+".new",file);
        }
        public string TransferToken(){return Read();}
        string Read(){try{return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser));}catch{throw new IOException("尚未连接 Zotero，请在设置中保存原有译桥配对码。");}}
        public Tuple<int,Dictionary<string,object>> Call(string endpoint,object payload){
            var allowed=new[]{"ping","annotations","list-annotations","open","open-document","open-selection","import-document","web-selection","mutate-annotation","article-notes"};
            if(!allowed.Contains(endpoint))throw new ArgumentException("不支持的 Zotero 操作。");
            int port=23119;
#if BRIDGE_TEST
            int testPort;if(Runtime.Port!=47831&&Int32.TryParse(Environment.GetEnvironmentVariable("READING_ZOTERO_TEST_PORT"),out testPort)&&testPort>=1024&&testPort<=65535)port=testPort;
#endif
            var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+port+"/paperbridge/"+endpoint);
            req.Proxy=null;req.Method="POST";req.ContentType="application/json";req.AllowAutoRedirect=false;
            req.Timeout=(endpoint=="annotations"||endpoint=="open-selection")?125000:22000;req.ReadWriteTimeout=req.Timeout;
            req.Headers["Zotero-Allowed-Request"]="1";req.Headers["X-Zotero-Connector-API-Version"]="3";req.Headers["X-Paper-Bridge-Token"]=Read();
            byte[] body=Encoding.UTF8.GetBytes(Storage.Json().Serialize(payload));req.ContentLength=body.Length;
            try {
                using(var stream=req.GetRequestStream())stream.Write(body,0,body.Length);
                using(var response=(HttpWebResponse)req.GetResponse())return ReadResponse(response);
            }catch(WebException error){
                if(error.Response!=null)using(var response=(HttpWebResponse)error.Response)return ReadResponse(response);
                bool timeout=error.Status==WebExceptionStatus.Timeout;
                return Tuple.Create(timeout?504:503,new Dictionary<string,object>{{"ok",false},{"retryable",!timeout},{"error",timeout?"Zotero 响应超时；保存结果尚不确定，请检查原批注后再操作。":"请打开 Zotero，并确认原有译桥组件已启用。"}});
            }
        }
        static Tuple<int,Dictionary<string,object>> ReadResponse(HttpWebResponse response){
            using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)){
                var text=new StringBuilder();var buffer=new char[4096];int n;
                while((n=reader.Read(buffer,0,buffer.Length))>0){text.Append(buffer,0,n);if(text.Length>16*1024*1024)throw new IOException("Zotero 返回内容过大。");}
                if((int)response.StatusCode>=300&&(int)response.StatusCode<400)throw new IOException("Zotero 接口发生跳转，已停止请求。");
                return Tuple.Create((int)response.StatusCode,Storage.Json().Deserialize<Dictionary<string,object>>(text.ToString()));
            }
        }
    }
    public static class BridgeNotes {
        static string Text(Dictionary<string,object> d,string key,int max){string s=WereadJson.Text(d,key);if(s.Length>max)throw new ArgumentException(key+"过长");return s;}
        public static void Save(Database db,Dictionary<string,object> data){
            string id=Notes.Id(data),key=Text(data,"zoteroKey",100),attachment=Text(data,"zoteroAttachment",100);
            string external=key.Length>0&&attachment.Length>0?attachment+":"+key:"";
            string stable=external.Length>0?WereadJson.Id("zotero:"+external):id;
            if(db.DeletedNoteIds.Contains(id)||db.DeletedNoteIds.Contains(stable))return;
            var note=db.Notes.FirstOrDefault(n=>n.Id==id||external.Length>0&&n.Source=="zotero"&&n.ExternalId==external);
            if(note==null){
                // Notes.Add 验证来源、长度和 DOI；读取原批注没有日期时不编造创建时间。
                var input=new Dictionary<string,object>(data);bool unknown=String.IsNullOrEmpty(Text(data,"createdAt",60));
                if(unknown)input["createdAt"]=DateTime.UtcNow.ToString("o");
                if(String.IsNullOrWhiteSpace(Text(data,"quote",20000)))input["quote"]="（此批注未提供文字摘录）";
                Notes.Add(db,input);note=db.Notes.FirstOrDefault(n=>n.Id==id);if(note==null)return;
                if(unknown)note.CreatedAt="";
            }
            note.Quote=Text(data,"quote",20000);if(data.ContainsKey("translation"))note.Translation=Text(data,"translation",20000);
            if(external.Length>0){note.Source="zotero";note.ExternalId=external;note.ZoteroAttachment=attachment;note.ZoteroKey=key;}
            else if(String.IsNullOrEmpty(note.Source))note.Source="web";
            if(data.ContainsKey("externalComment"))note.ExternalComment=Text(data,"externalComment",50000);
            if(data.ContainsKey("comment")&&external.Length==0)note.Comment=Text(data,"comment",20000);
            note.Chapter=Text(data,"chapter",300);note.SourceDeletedAt="";db.NotesRevision++;
        }
        public static string PlainText(string html){
            string text=Regex.Replace(html??"",@"<(script|style)\b[^>]*>[\s\S]*?</\1\s*>","",RegexOptions.IgnoreCase);
            text=Regex.Replace(text,@"<br\s*/?>|</(?:p|div|h[1-6]|li|tr|blockquote)\s*>","\n",RegexOptions.IgnoreCase);
            text=Regex.Replace(text,@"<[^>]*>","");
            return WebUtility.HtmlDecode(text).Replace("\u00a0"," ").Trim();
        }
        static void Archive(Database db,IEnumerable<ReadingNote> notes){
            foreach(var note in notes)if(String.IsNullOrEmpty(note.SourceDeletedAt)){note.SourceDeletedAt=DateTime.UtcNow.ToString("o");db.NotesRevision++;}
        }
        static string PaperId(Dictionary<string,object> document){
            string doi=ReadingSignal.NormalizeDoi(WereadJson.Text(document,"doi"));
            return doi.Length>0?"doi:"+doi:"browser:"+WereadJson.Text(document,"url");
        }
        static void ArticleNotes(Database db,Dictionary<string,object> payload,Dictionary<string,object> result,Dictionary<string,object> document){
            string library=WereadJson.Text(result,"libraryID"),parent=WereadJson.Text(result,"parentKey");
            if(library.Length==0||parent.Length==0)throw new ArgumentException("Zotero 未提供完整的文库与文献标识。");
            string scope=library+":"+parent;
            bool listing=WereadJson.Text(payload,"action")=="list";
            var rows=listing?WereadJson.Rows(result,"notes"):new[]{WereadJson.Obj(WereadJson.Val(result,"note"))}.ToList();
            var present=new HashSet<string>();
            foreach(var row in rows){
                string key=Text(row,"key",100);if(key.Length==0)throw new ArgumentException("文章笔记缺少标识。");
                string external="article:"+library+":"+key,id=WereadJson.Id("zotero:"+external);present.Add(external);
                if(db.DeletedNoteIds.Contains(id))continue;
                string html=Text(row,"html",4000000),plain=PlainText(html);
                var note=db.Notes.FirstOrDefault(n=>n.Source=="zotero"&&n.ExternalId==external);
                if(note==null){
                    var input=Data(document,id,"", "（文章笔记）","","","","","");
                    input["createdAt"]=DateTime.UtcNow.ToString("o");Notes.Add(db,input);note=db.Notes.First(n=>n.Id==id);
                    // 旧 Zotero 接口只有修改时间，不把它冒充创建时间。
                    note.CreatedAt="";
                }
                note.Source="zotero";note.ExternalId=external;note.NoteKind="article";note.SourceScope=scope;
                note.SourceHtml=html;note.Quote=plain;note.Chapter=Text(row,"title",2000);note.SourceDeletedAt="";db.NotesRevision++;
            }
            if(listing&&result.ContainsKey("notes"))Archive(db,db.Notes.Where(n=>n.Source=="zotero"&&n.NoteKind=="article"&&n.SourceScope==scope&&!present.Contains(n.ExternalId)));
        }
        public static void Mirror(Database db,string endpoint,Dictionary<string,object> payload,Dictionary<string,object> result){
            if(!result.ContainsKey("ok")||!Convert.ToBoolean(result["ok"]))return;
            var document=WereadJson.Obj(WereadJson.Val(payload,"document"));
            if(endpoint=="article-notes"){ArticleNotes(db,payload,result,document);return;}
            if(endpoint=="mutate-annotation"){
                string external=WereadJson.Text(payload,"attachmentID")+":"+WereadJson.Text(payload,"annotationKey");
                var existing=db.Notes.Where(n=>n.Source=="zotero"&&n.ExternalId==external).ToList();
                if(WereadJson.Text(payload,"action")=="delete")Archive(db,existing);
                else foreach(var note in existing){note.ExternalComment=WereadJson.Text(payload,"comment");note.SourceDeletedAt="";db.NotesRevision++;}
                return;
            }
            if(endpoint=="list-annotations"){
                var present=new HashSet<string>();
                foreach(var annotation in WereadJson.Rows(result,"annotations")){
                    string attachment=WereadJson.Text(annotation,"attachmentID"),key=WereadJson.Text(annotation,"annotationKey");
                    if(String.IsNullOrEmpty(key)||String.IsNullOrEmpty(attachment))continue;
                    present.Add(attachment+":"+key);
                    var incoming=Data(document,WereadJson.Id("zotero:"+attachment+":"+key),"",WereadJson.Text(annotation,"text"),"",PlainText(WereadJson.Text(annotation,"comment")),attachment,key,WereadJson.Text(annotation,"pageLabel"));incoming.Remove("translation");Save(db,incoming);
                }
                // 完整且唯一匹配的文献列表才可判定源端删除；失败或歧义不改旧记录。
                if(result.ContainsKey("annotations")&&WereadJson.Text(result,"candidateCount")=="1")Archive(db,db.Notes.Where(n=>n.Source=="zotero"&&n.NoteKind!="article"&&n.PaperId==PaperId(document)&&!present.Contains(n.ExternalId)));
            }else if(endpoint=="annotations"&&WereadJson.Val(result,"nativePdfHighlightCreated") is bool&&Convert.ToBoolean(result["nativePdfHighlightCreated"])){
                string attachment=WereadJson.Text(result,"attachmentID"),key=WereadJson.Text(result,"annotationKey");
                var selector=WereadJson.Obj(WereadJson.Val(payload,"selector"));
                string id=WereadJson.Text(payload,"readingNoteId");Guid value;if(!Guid.TryParse(id,out value))id=WereadJson.Id("zotero:"+attachment+":"+key);
                Save(db,Data(document,id,WereadJson.Text(payload,"createdAt"),WereadJson.Text(selector,"exact"),WereadJson.Text(payload,"translation"),WereadJson.Text(payload,"comment"),attachment,key,""));
            }
        }
        static Dictionary<string,object> Data(Dictionary<string,object> document,string id,string date,string quote,string translation,string comment,string attachment,string key,string page){
            string doi=ReadingSignal.NormalizeDoi(WereadJson.Text(document,"doi")),url=WereadJson.Text(document,"url");
            if(String.IsNullOrEmpty(url)&&doi.Length>0)url="https://doi.org/"+doi;
            return new Dictionary<string,object>{{"id",id},{"title",WereadJson.Text(document,"title")},{"url",url},{"key",url},{"doi",doi},{"createdAt",date},{"quote",quote},{"translation",translation},{"externalComment",comment},{"zoteroAttachment",attachment},{"zoteroKey",key},{"chapter",page.Length>0?"第 "+page+" 页":""},{"contentType","论文"},{"site","Zotero"},{"authors",""}};
        }
    }
}
