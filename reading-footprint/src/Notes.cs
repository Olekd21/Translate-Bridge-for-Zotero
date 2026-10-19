using System;
using System.Linq;
using System.Collections.Generic;

namespace ReadingFootprint {
    public class ReadingNote {
        public string Id, PaperId, Title, Doi, Url, CreatedAt, ContentType, Site, Authors, Quote, Comment;
        public string[] Topics;
        public string Source,ExternalId,ExternalComment,Chapter,NoteKind;
        public string Translation,ZoteroAttachment,ZoteroKey;
        public string SourceDeletedAt,SourceHtml,SourceScope;
    }
    public static class Notes {
        static string Text(Dictionary<string,object> data,string key,int max) {
            string value=data.ContainsKey(key)?Convert.ToString(data[key]):"";
            if(value.Length>max)throw new ArgumentException("内容过长："+key);
            return value.Trim();
        }
        public static string Id(Dictionary<string,object> data) {
            string id=Text(data,"id",64);Guid parsed;
            if(!Guid.TryParse(id,out parsed))throw new ArgumentException("笔记标识无效");
            return parsed.ToString();
        }
        public static void Add(Database db,Dictionary<string,object> data) {
            string id=Id(data);
            // 重试同一摘录不会重复写入；撤销过的摘录不会被延迟请求恢复。
            if(db.DeletedNoteIds.Contains(id)||db.Notes.Any(n=>n.Id==id))return;
            string quote=Text(data,"quote",20000),url=Text(data,"url",4000),title=Text(data,"title",2000);
            Uri address;DateTimeOffset created;
            if(quote.Length==0||title.Length==0)throw new ArgumentException("摘录与标题不能为空");
            if(!Uri.TryCreate(url,UriKind.Absolute,out address)||(address.Scheme!="https"&&address.Scheme!="http"))throw new ArgumentException("来源链接无效");
            if(!DateTimeOffset.TryParse(Text(data,"createdAt",60),out created))throw new ArgumentException("摘录时间无效");
            string doi=ReadingSignal.NormalizeDoi(Text(data,"doi",500)),key=Text(data,"key",4000);
            var topics=new List<string>();
            var raw=data.ContainsKey("topics")?data["topics"] as System.Collections.IEnumerable:null;
            if(raw!=null&&!(raw is string))foreach(var item in raw){string t=Convert.ToString(item).Trim();if(t.Length>80||topics.Count>=8)throw new ArgumentException("主题标签过长或过多");if(t.Length>0&&!topics.Contains(t))topics.Add(t);}
            db.Notes.Add(new ReadingNote {Id=id,PaperId=doi.Length>0?"doi:"+doi:"browser:"+(key.Length>0?key:url),Title=title,Doi=doi,Url=url,
                CreatedAt=created.ToUniversalTime().ToString("o"),ContentType=Text(data,"contentType",40),Site=Text(data,"site",300),Authors=Text(data,"authors",2000),
                Quote=quote,Comment=Text(data,"comment",20000),Topics=topics.ToArray()});
            db.NotesRevision++;
        }
        public static void Edit(Database db,Dictionary<string,object> data) {
            string id=Id(data);var note=db.Notes.FirstOrDefault(n=>n.Id==id);
            if(note==null){if(db.DeletedNoteIds.Contains(id))return;throw new ArgumentException("笔记不存在");}
            note.Comment=Text(data,"comment",20000);db.NotesRevision++;
        }
        public static void Delete(Database db,Dictionary<string,object> data) {
            string id=Id(data);var original=db.Notes.FirstOrDefault(n=>n.Id==id);
            if(original!=null&&original.Source=="zotero"&&!String.IsNullOrEmpty(original.ExternalId)){string external=WereadJson.Id("zotero:"+original.ExternalId);if(!db.DeletedNoteIds.Contains(external))db.DeletedNoteIds.Add(external);}
            db.Notes.RemoveAll(n=>n.Id==id);
            if(!db.DeletedNoteIds.Contains(id))db.DeletedNoteIds.Add(id);
            db.NotesRevision++;
        }
    }
}
