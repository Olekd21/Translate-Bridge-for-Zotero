using System;
using System.Linq;
using System.Collections.Generic;

namespace ReadingFootprint {
    public class LibraryItem {
        public string Id,Title,Authors,Url,Doi,Type,Site,Cover,LastRead;
        public string[] Topics=new string[0];
        public double? Seconds;
        public int? Progress;
        public bool Finished,Official;
        public int NoteCount;
        public List<ReadingSession> Sessions=new List<ReadingSession>();
    }
    public static class Library {
        // 统一的是读物身份，官方累计值绝不作为本机阅读片段或单日时长。
        public static List<LibraryItem> Items(Database data) {
            var items=new Dictionary<string,LibraryItem>();
            foreach(var session in ReadingTotals.Local(data,"0001-01-01","9999-12-31").Where(s=>s.Seconds>0).OrderBy(s=>s.Start)) {
                LibraryItem item;
                if(!items.TryGetValue(session.PaperId,out item)) {
                    item=new LibraryItem{Id=session.PaperId,Title=session.Title,Authors=session.Authors,Url=session.Url,Doi=session.Doi,Type=session.ContentType??"其他",Site=session.Site??"网页",Topics=session.Topics??new string[0],Seconds=0};items[item.Id]=item;
                }
                item.Seconds+=session.Seconds;item.Sessions.Add(session);item.LastRead=session.End;
            }
            foreach(var book in data.Weread.Books) {
                string id="weread:"+book.Id;
                items[id]=new LibraryItem{Id=id,Title=book.Title,Authors=book.Author,Url=book.Url,Type="图书",Site="微信读书",Topics=String.IsNullOrWhiteSpace(book.Category)?new string[0]:new[]{book.Category},Cover=book.Cover,LastRead=book.LastRead,Seconds=book.Seconds,Progress=book.Progress,Finished=book.Finished,Official=true};
            }
            foreach(var note in data.Notes.Where(n=>String.IsNullOrEmpty(n.SourceDeletedAt))) {
                LibraryItem item;
                if(!items.TryGetValue(note.PaperId,out item)) {
                    bool official=note.PaperId.StartsWith("weread:",StringComparison.Ordinal);
                    item=new LibraryItem{Id=note.PaperId,Title=note.Title,Authors=note.Authors,Url=note.Url,Doi=note.Doi,Type=note.ContentType??"其他",Site=note.Site??"网页",Topics=note.Topics??new string[0],Seconds=null,Official=official};items[item.Id]=item;
                }
                item.NoteCount++;
                // 笔记日期并不等于最近阅读日期；没有时长的读物也保留在书架。
            }
            foreach(var item in items.Values) {
                ContentLabels label;
                if(!item.Official&&data.Labels.TryGetValue(item.Id,out label)){item.Title=label.Title;item.Type=label.ContentType;item.Topics=label.Topics??new string[0];}
            }
            return items.Values.OrderByDescending(i=>i.LastRead??"").ThenBy(i=>i.Title).ToList();
        }
    }
}
