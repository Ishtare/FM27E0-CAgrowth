// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Fm24Editor
{
    // A local shortlist is a bookmark, never a live Person pointer or a growth task.
    sealed class ScoutBookmark
    {
        public int Uid;
        public string Name, Display, Note;
        public DateTime Birth;

        public static ScoutBookmark From(Player p)
        {
            if (p == null || p.Uid <= 0 || string.IsNullOrWhiteSpace(p.Name) || !p.Born.HasValue) return null;
            return new ScoutBookmark { Uid = p.Uid, Name = p.Name, Display = p.DisplayName, Birth = p.Born.Value.Date, Note = "" };
        }

        public bool Matches(Player p)
        {
            return p != null && p.Uid == Uid && p.Name == Name && p.Born.HasValue && p.Born.Value.Date == Birth;
        }

        public Player Resolve(PlayerRosterIndex roster)
        {
            var current=roster.Unique(Uid);
            return Matches(current)?current:null;
        }

        public string Key { get { return Uid.ToString(CultureInfo.InvariantCulture) + "|" + Birth.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "|" + Name; } }

        public XElement Encode()
        {
            return new XElement("Player", new XAttribute("uid", Uid), new XAttribute("name", Name),
                new XAttribute("birth", Birth.ToString("yyyyMMdd", CultureInfo.InvariantCulture)),
                new XAttribute("display", Display), new XAttribute("note", Note));
        }

        public static ScoutBookmark Decode(XElement x)
        {
            var item = new ScoutBookmark { Uid = (int)x.Attribute("uid"), Name = (string)x.Attribute("name"),
                Birth = DateTime.ParseExact((string)x.Attribute("birth"), "yyyyMMdd", CultureInfo.InvariantCulture),
                Display = (string)x.Attribute("display"), Note = (string)x.Attribute("note") };
            if (item.Uid <= 0 || string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Display)
                || item.Note == null || item.Note.Length > 200) throw new InvalidDataException("候选记录不完整。");
            return item;
        }
    }

    sealed class ScoutFilter
    {
        public string Title, Query, Nation, Club;
        public int MinAge, MaxAge, Position, Ca, Pa, Year;
        public bool Listed, Free;

        public XElement Encode()
        {
            return new XElement("Filter", new XAttribute("title", Title), new XAttribute("query", Query),
                new XAttribute("nation", Nation), new XAttribute("club", Club), new XAttribute("from", MinAge),
                new XAttribute("to", MaxAge), new XAttribute("position", Position), new XAttribute("ca", Ca),
                new XAttribute("pa", Pa), new XAttribute("year", Year), new XAttribute("listed", Listed), new XAttribute("free", Free));
        }

        public static ScoutFilter Decode(XElement x)
        {
            var f = new ScoutFilter { Title = (string)x.Attribute("title"), Query = (string)x.Attribute("query"),
                Nation = (string)x.Attribute("nation"), Club = (string)x.Attribute("club"), MinAge = (int)x.Attribute("from"),
                MaxAge = (int)x.Attribute("to"), Position = (int)x.Attribute("position"), Ca = (int)x.Attribute("ca"),
                Pa = (int)x.Attribute("pa"), Year = (int)x.Attribute("year"), Listed = (bool)x.Attribute("listed"), Free = (bool)x.Attribute("free") };
            if (string.IsNullOrWhiteSpace(f.Title) || f.Title.Length > 60 || f.Query == null || f.Club == null || f.Nation == null ||
                f.MinAge < 14 || f.MinAge > 50 || f.MaxAge < 14 || f.MaxAge > 50 || f.MinAge > f.MaxAge ||
                f.Position < 0 || f.Position > FmLayout.PosCount || f.Ca < 0 || f.Ca > 200 || f.Pa < 0 || f.Pa > 200 ||
                f.Year < 0 || f.Year > 2100) throw new InvalidDataException("请检查筛选预设名称、年龄范围和数值。");
            return f;
        }
    }

    sealed class ScoutNotebook
    {
        internal const string FileName = "scout-workbench.xml";
        internal readonly Dictionary<string, ScoutBookmark> Players = new Dictionary<string, ScoutBookmark>();
        internal readonly Dictionary<string, ScoutFilter> Filters = new Dictionary<string, ScoutFilter>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string,ScoutPoint> History=new Dictionary<string,ScoutPoint>();
        const long Limit = 16777216;

        public static int AddPlayers(string path,ScoutBookmark[] items)
        {
            if(items.Any(p=>p==null))throw new InvalidDataException("球员姓名、UID 或生日不完整，未保存。");
            int added=0;
            Update(path,book=>{
                foreach(var item in items)
                    if(!book.Players.ContainsKey(item.Key)) {book.Players.Add(item.Key,item);added++;}
            });
            return added;
        }

        static ScoutNotebook Parse(XElement root)
        {
            string version=(string)root.Attribute("version");
            if (root.Name != "ScoutNotebook" || (version!="1" && version!="2") ||
                root.Elements("History").Count()!=(version=="2"?1:0))
                throw new InvalidDataException("无法识别球探收藏文件版本，已保留原文件。");
            var book = new ScoutNotebook();
            foreach (var child in root.Elements())
            {
                if (child.Name == "Player")
                {
                    var p = ScoutBookmark.Decode(child);
                    book.Players.Add(p.Key, p);
                }
                else if (child.Name == "Filter")
                {
                    var f = ScoutFilter.Decode(child);
                    book.Filters.Add(f.Title, f);
                }
                else if(child.Name=="History")
                {
                    foreach(var element in child.Elements())
                    {
                        var point=ScoutPoint.Decode(element);
                        book.History.Add(point.Key,point);
                    }
                }
                else throw new InvalidDataException("球探收藏中有未知记录，已停止保存。");
            }
            return book;
        }

        public static ScoutNotebook Read(string path)
        {
            try
            {
                using (var file = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read | FileShare.Delete))
                using (var xml = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                    MaxCharactersInDocument = Limit, XmlResolver = null }))
                    return Parse(XElement.Load(xml));
            }
            catch (FileNotFoundException) { return new ScoutNotebook(); }
        }

        public static ScoutNotebook Update(string path, Action<ScoutNotebook> change)
        {
            using (AtomicXmlFile.Lock(path))
            {
                var book = Read(path);
                change(book);
                var root = new XElement("ScoutNotebook",new XAttribute("version",book.History.Count>0?2:1),
                    book.Players.Values.Select(p => p.Encode()), book.Filters.Values.Select(f => f.Encode()),
                    book.History.Count==0?null:new XElement("History",book.History.Values.Select(p=>p.Encode())));
                var next = Parse(root);
                if (root.ToString().Length > Limit - 1024) throw new InvalidDataException("收藏文件过大，请先整理候选名单。");
                AtomicXmlFile.Save(path,root);
                return next;
            }
        }
    }
}
