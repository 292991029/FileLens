using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace FileLens
{
    internal sealed class Source
    {
        public readonly string Root;
        public readonly bool Zip;
        public readonly List<Entry> Files = new List<Entry>();
        public readonly List<Failure> Warnings = new List<Failure>();
        public int Number;
        public string Name { get; }
        public string NumberText => Number.ToString("00");
        public string Label => Number.ToString("00") + "   " + Name;
        public string Kind => Zip ? "ZIP" : "文件夹";

        public double Coverage {get; set;}
        public int Exclusive;
        public bool HasCoverage;
        public string Unique => Exclusive.ToString("N0")+" 份独有";
        public int Twin {get; set;}
        public string Note => Twin==0 ? "" : "与 "+Twin.ToString("00")+" 的文件路径和内容相同";
        public string Caption => Kind + "   ·   " + Files.Count.ToString("N0") + " 个文件" + (Warnings.Count>0 ? "   ·   未查完" : "");
        public string Percent => HasCoverage ? Coverage.ToString("0.#") + "%" : "—";
        public string Key => "S" + Number.ToString("00");
        public Source(string root, bool zip, int n)
        {
            Root=root; Zip=zip; Number=n;
            var leaf=Path.GetFileName(root.TrimEnd('\\'));
            Name=leaf.Length==0 ? root : leaf;
        }
        public void Warn(string path, string message, bool wholeSource=false) => Warnings.Add(new Failure { Source=this, Rel=path, Message=message, WholeSource=wholeSource });
    }
    internal sealed class Failure
    {
        public Source Source;
        public string Rel,Message;
        public bool WholeSource;
    }
    internal sealed class Entry
    {
        public Source Owner;
        public string Rel,Hash,TextHash;
        public int Index=-1;
        public long Size;
        public bool WholeSource;
        public string SourceLabel => Owner.Label;
        public string Address => WholeSource ? Owner.Root : Owner.Zip ? Owner.Root+"  ›  "+Rel : Owner.Root.TrimEnd('\\')+"\\"+Rel;
        public string SizeText => Desktop.Size(Size);
        public string Display => Owner.Label+"   /   "+Rel+"   ("+SizeText+")";
    }

    internal enum Category { Absent, Version, Moved, Same, Unknown }
    internal sealed class Row
    {
        public Entry Item;
        public List<Entry> Instances;
        public Entry Counterpart;
        public Category Group;
        public string Note;
        public string Tag { get; set; }
        public string Name {
            get {
                string name=Item.Rel.TrimEnd((char)92);
                return name.Length==0?"（路径为空）":name.Substring(name.LastIndexOf((char)92)+1);
            }
        }
        public string Badge {
            get {
                if(Note!=null) return "?";
                string ext=Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();
                return ext.Length==0?"FILE":ext.Substring(0,Math.Min(5,ext.Length));
            }
        }
        public string Type=>Look.TypeOf(Badge);
        public string CategoryText=>Group.ToString();
        public string Subfolder=>Note??(Item.Rel.Contains("\\") ? Item.Rel.Substring(0,Item.Rel.LastIndexOf('\\')) : "根目录");
        public string Origin => Item.Owner.Name+(Instances.Count>1 ? "   +" + (Instances.Count-1) : "");
        public string Subtitle => Note ?? Item.Rel;
        public string Weight => Note!=null ? "—" : Item.SizeText;
        public string Digest => Item.Hash;
        public string InfoLabel => Note==null ? Tag+"    ·    "+Item.Size.ToString("N0")+" 字节" : Tag;
        public string Explanation => Note ?? (Group==Category.Version ? (Tag=="仅换行不同"?
            "将 CRLF 统一为 LF 后文字相同，原文件的字节仍然不同。":"保留项中的同路径文件内容不同。收集副本可以同时保留两个版本。"):
            Group==Category.Moved ? "保留项里存在相同的内容，路径或大小写不同。没有足够证据判断谁改过名。":
            Group==Category.Absent ? "在保留项的已读文件中没有找到相同内容。若有未核实项目，请先检查。":
            Tag=="仅保留项有"?"在其他来源的已读文件中，没有找到这份内容。":"保留项中已有相同内容。");
        public bool Missing => Group==Category.Absent || Group==Category.Version;
        public bool Match(string query)
        {
            if(query.Length==0)return true;
            bool address=query.Contains("\\") || query.Contains("›");
            foreach(var f in Instances) {
                if(f.Rel.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 ||
                    f.Owner.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 ||
                    (address && f.Address.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0))return true;
            }
            return false;
        }
    }

    // One row per distinct byte stream. All locations remain inspectable.
    internal sealed class Report
    {
        public readonly Source[] Sources;
        public readonly List<List<Entry>> Contents;
        public readonly int FileCount,ProblemCount;
        public readonly bool Sample;
        public Report(Source[] sources,bool sample=false)
        {
            Sources=sources; Sample=sample;
            var all=sources.SelectMany(x=>x.Files).ToList();
            Contents=all.GroupBy(x=>x.Hash).Select(g=>g.ToList()).ToList();
            FileCount=all.Count; ProblemCount=sources.Sum(s=>s.Warnings.Count);
            foreach(var src in sources) { src.Exclusive=0;src.Twin=0;src.HasCoverage=Contents.Count!=0; }
            // Exact *file tree* equality, independent of ZIP timestamps, order
            // and compression. Do not claim it if even one item was skipped.
            foreach(var cluster in sources.Where(s=>s.Files.Count>0 && s.Warnings.Count==0).GroupBy(s=>s.Files.Count)) {
                var matches=new List<Source>();
                foreach(var src in cluster) {
                    var map=src.Files.ToLookup(x=>x.Rel,StringComparer.Ordinal);
                    var previous=matches.FirstOrDefault(other=>other.Files.All(f=>map[f.Rel].Any(x=>x.Hash==f.Hash)));
                    if(previous==null) matches.Add(src);
                    else {
                        src.Twin=previous.Number;
                        if(previous.Twin==0) previous.Twin=src.Number;
                    }
                }
            }
            foreach(var group in Contents) {
                var first=group[0].Owner;
                if(group.All(f=>f.Owner==first)) first.Exclusive++;
            }
            foreach(var src in sources) {
                int inSource=src.Files.Select(x=>x.Hash).Distinct().Count();
                // Don't round a tiny but real omission up to 100%.
                src.Coverage=Contents.Count==0 ? 0 : Math.Floor(1000d*inSource/Contents.Count)/10;
            }
        }
        public List<Row> Compare(Source keep,CancellationToken cancel=default)
        {
            var byPath = keep.Files.ToLookup(x=>x.Rel, StringComparer.OrdinalIgnoreCase);
            var rows=new List<Row>();
            foreach(var group in Contents)
            {
                cancel.ThrowIfCancellationRequested();
                var own=group.FirstOrDefault(x=>x.Owner==keep);
                var other=group.FirstOrDefault(x=>x.Owner!=keep);
                var row=new Row { Item=other??own, Instances=group };
                if(own!=null)
                {
                    var different=group.FirstOrDefault(x=>x.Owner!=keep && !byPath[x.Rel].Any(y=>y.Hash==x.Hash && y.Rel==x.Rel));
                    row.Counterpart=own;
                    row.Group=different==null ? Category.Same : Category.Moved;
                    row.Tag=different!=null ? "异路径同内容" : other==null ? "仅保留项有" : "已包含";
                    if(different!=null) row.Item=different;
                }
                else
                {
                    var conflict=group.FirstOrDefault(x=>byPath.Contains(x.Rel));
                    if(conflict!=null) {
                        row.Item=conflict;
                        row.Counterpart=byPath[conflict.Rel].First();
                        row.Group=Category.Version;
                        row.Tag=conflict.TextHash!=null && conflict.TextHash==row.Counterpart.TextHash ? "仅换行不同" : "同路径不同版";
                    } else { row.Group=Category.Absent; row.Tag=keep.Warnings.Any() ? "未找到" : "缺少内容"; }
                }
                rows.Add(row);
            }
            foreach(var issue in Sources.SelectMany(s=>s.Warnings)) {
                var e=new Entry { Owner=issue.Source,Rel=issue.Rel,WholeSource=issue.WholeSource };
                rows.Add(new Row{Item=e,Group=Category.Unknown,Instances=new List<Entry>{e},Note=issue.Message,Tag="未核实"});
            }
            return rows.OrderBy(r=>r.Group).ThenBy(r=>r.Item.Rel,StringComparer.OrdinalIgnoreCase).ToList();
        }
        public static Report Example()
        {
            Source[] s={new Source(@"示例\毕业设计 · 定稿",false,1),new Source(@"示例\上周备份.zip",true,2),new Source(@"示例\移动硬盘",false,3)};
            Action<int,string,int,long> add=(i,path,h,size)=>s[i].Files.Add(new Entry {Owner=s[i],Rel=path,Hash="仅供演示 "+h,Size=size});
            for(int i=0;i<3;i++) {
                add(i,@"论文\正文.docx",i==1 ? 1:2,i==1 ? 345600 : 349600);
                add(i,i==0?@"插图\图表.png":@"图表.png",3,135790);
                add(i,"摘要.pdf",4,75323);
                add(i,"答辩.pptx",5,879900);
            }
            add(0,"最终版.pdf",6,1474000);add(2,"最终版.pdf",6,1474000);
            add(1,@"资料\原始调查数据.xlsx",7,41328);add(2,@"调研\原始记录.xlsx",7,41328);
            add(2,@"素材\封面原图.psd",8,17523890);
            add(1,@"论文\导师批注.docx",9,97310);
            return new Report(s,true);
        }
    }
}


