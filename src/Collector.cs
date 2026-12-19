using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace FileLens
{
    // Only create new files, never merge into an existing tree. Revalidate
    // every copy: the user may have edited or replaced a source since scanning.
    internal static class Collector
    {
        public static string Run(Report report,Entry[] items,string parent,CancellationToken token,IProgress<string> status)
        {
            if(report.Sample || items.Length==0) throw new InvalidOperationException("没有可收集的真实文件");
            parent=Path.GetFullPath(parent);
            Scanner.LocalOnly(parent);
            foreach(var src in report.Sources.Where(s=>!s.Zip)) {
                if((parent.TrimEnd('\\')+"\\").StartsWith(src.Root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))
                    throw new IOException("请把结果放在所有参与比较的文件夹之外，避免混入原内容。");
            }
            string dest=Path.Combine(parent,"FileLens-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
            var scan=new Scanner(token,status);
            var plan=new List<Tuple<Entry,string>>();
            var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var e in items) {
                if(!Scanner.Safe(e.Rel)) throw new IOException("不可收集的文件名");
                string path=Path.GetFullPath(Path.Combine(dest,e.Owner.Key,e.Rel));
                if(path.Length>=248 || !path.StartsWith(dest+"\\",StringComparison.OrdinalIgnoreCase) || !paths.Add(path))
                    throw new IOException("输出路径过长或冲突，请选择更短的目标路径。\n"+e.Rel);
                plan.Add(Tuple.Create(e,path));
            }
            token.ThrowIfCancellationRequested();
            if(Directory.Exists(dest)) throw new IOException("目标目录已存在，请重试");
            Directory.CreateDirectory(dest);
            int done=0;
            try {
                foreach(var group in plan.GroupBy(p=>p.Item1.Owner)) {
                    var src=group.Key;
                    Scanner.LocalOnly(src.Root);
                    using(var arc=src.Zip ? new Archive(src.Root) : null) {
                        foreach(var job in group) {
                            token.ThrowIfCancellationRequested();
                            var e=job.Item1;
                            status?.Report("正在收集  "+(done+1)+" / "+items.Length+"     "+e.Rel);
                            string path=job.Item2;
                            string dir=Path.GetDirectoryName(path);
                            Directory.CreateDirectory(dir);
                            Scanner.LocalOnly(dir);
                            string tmp=Path.Combine(dest,Guid.NewGuid().ToString("N")+".partial");
                            Scanner.LocalOnly(dest);
                            bool created=false;
                            try {
                                using(var input=ReadOriginal(e,arc))
                                using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                                    created=true;
                                    var saved=scan.Digest(input,src,e.Rel,e.Size,e.Index,arc==null ? (uint?)null : arc.Headers[e.Index].Crc,output);
                                    if(saved.Hash!=e.Hash) throw new IOException("文件已变化，请重新扫描。\n"+e.Rel);
                                }
                                token.ThrowIfCancellationRequested();
                                File.Move(tmp,path);created=false;done++;
                            } finally { if(created) try { File.Delete(tmp); } catch { } }
                        }
                    }
                }
            } catch(Exception e) {
                throw new IOException("收集中止，已完成 "+done+" / "+items.Length+" 份。已写入的副本保留在\n"+dest+"\n\n"+e.Message,e);
            }
            return dest;
        }
        static Stream ReadOriginal(Entry e,Archive arc)
        {
            if(arc==null) {
                var path=Path.Combine(e.Owner.Root,e.Rel);Scanner.LocalOnly(path);
                return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            }
            if(e.Index<0 || e.Index>=arc.Zip.Entries.Count) throw new IOException("压缩包已经变化，请重新扫描");
            var z=arc.Zip.Entries[e.Index];
            if(Scanner.Rel(z.FullName)!=e.Rel || z.Length!=e.Size) throw new IOException("压缩包已经变化，请重新扫描");
            return z.Open();
        }
    }
}
