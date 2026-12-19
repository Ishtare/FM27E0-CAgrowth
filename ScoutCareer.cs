// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Fm24Editor
{
    // No file paths, addresses or process IDs from FM are used as persistent identities.
    static class ScoutCareer
    {
        internal const string Folder="scout-workspaces";
        internal static string FileFor(string root,string title)
        {
            if(string.IsNullOrWhiteSpace(title) || title.Length>32 || title!=title.Trim() ||
                title.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || title.EndsWith(".") || title=="共享")
                throw new InvalidDataException("请输入 1–32 字的工作区名，不能含路径符号、末尾句点或使用保留名“共享”。");
            string folder=Path.Combine(root,Folder);
            if(Directory.Exists(folder) && (File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("工作区目录不能使用链接。");
            string file=Path.Combine(folder,"_"+title+".xml");
            if(File.Exists(file) && (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("工作区文件不能使用链接。");
            return file;
        }

        internal static IEnumerable<string> Names(string root)
        {
            string folder=Path.Combine(root,Folder);
            if(!Directory.Exists(folder))yield break;
            foreach(string path in Directory.GetFiles(folder,"_*.xml").OrderBy(p=>p))
                yield return Path.GetFileNameWithoutExtension(path).Substring(1);
        }

        internal static void Create(string root,string title)
        {
            string file=FileFor(root,title);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using(AtomicXmlFile.Lock(file))
            {
                if(File.Exists(file))throw new InvalidDataException("同名工作区已存在，请直接选择。");
                AtomicXmlFile.Save(file,new XElement("ScoutNotebook",new XAttribute("version",1)));
            }
        }
    }

    sealed class ScoutPoint
    {
        internal ScoutBookmark Who;
        internal DateTime Day;
        internal int Ca,Pa;
        internal byte[] Attributes;
        internal string Key {get{return Who.Key+"|"+Day.ToString("yyyyMMdd",CultureInfo.InvariantCulture);}}
        internal XElement Encode()
        {
            var x=Who.Encode();
            x.Name="Point";
            x.Add(new XAttribute("day",Day.ToString("yyyyMMdd",CultureInfo.InvariantCulture)),
                new XAttribute("ca",Ca),new XAttribute("pa",Pa),new XAttribute("attrs",Convert.ToBase64String(Attributes)));
            return x;
        }
        internal static ScoutPoint Decode(XElement x)
        {
            if(x.Name!="Point")throw new InvalidDataException("成长记录格式错误。");
            var point=new ScoutPoint{Who=ScoutBookmark.Decode(x),Ca=(int)x.Attribute("ca"),Pa=(int)x.Attribute("pa"),
                Attributes=Convert.FromBase64String((string)x.Attribute("attrs")),
                Day=DateTime.ParseExact((string)x.Attribute("day"),"yyyyMMdd",CultureInfo.InvariantCulture)};
            if(point.Day<point.Who.Birth || point.Ca<1 || point.Ca>200 || point.Pa==0 || point.Pa< -100 ||
                point.Pa>200 || point.Attributes.Length!=FmLayout.AttrCount || point.Attributes.Any(n=>n<1 || n>100))
                throw new InvalidDataException("成长记录未通过范围检查。");
            return point;
        }

        internal static int Append(string path,ScoutPoint[] points)
        {
            int added=0;
            ScoutNotebook.Update(path,book=>{
                var last=book.History.Values.Select(h=>h.Day).DefaultIfEmpty(DateTime.MinValue).Max();
                if(points.Any(p=>p.Day<last))
                    throw new InvalidDataException("游戏日期早于该工作区的最近记录。请核对存档或为回档分支新建工作区。");
                foreach(var point in points)
                {
                    if(book.History.ContainsKey(point.Key))continue;
                    book.History.Add(point.Key,point);
                    added++;
                }
            });
            return added;
        }
    }
}
