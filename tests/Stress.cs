using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using FileLens;
using static Checks;

static class Stress
{
    sealed class StopCopy:IProgress<string>
    {
        public readonly CancellationTokenSource Stop=new CancellationTokenSource();
        public void Report(string text){if(text.StartsWith("正在收集") && text.Contains("2 /"))Stop.Cancel();}
    }
    static void Many(string path,int count)
    {
        using(var fs=File.Create(path))
        using(var z=new ZipArchive(fs,ZipArchiveMode.Create,false,Encoding.UTF8)) {
            for(int i=0;i<count;i++) {
                var entry=z.CreateEntry("影像/版本 📷 "+i+".txt",CompressionLevel.Fastest);
                using(var s=entry.Open()) {
                    var buf=BitConverter.GetBytes(i);
                    s.Write(buf,0,buf.Length);
                }
            }
        }
    }
    static void Boundary(string root)
    {
        string zip=Path.Combine(root,"10万条.zip"), folder=Directory.CreateDirectory(Path.Combine(root,"空目录")).FullName;
        Many(zip,100000);
        var watch=Stopwatch.StartNew();
        var report=new Scanner().Inspect(new[]{zip,folder});
        Console.WriteLine("100000 entries scan: "+watch.ElapsedMilliseconds+" ms. files="+report.FileCount+", warnings="+report.ProblemCount);
        Expect(report.FileCount==100000 && report.Contents.Count==100000 && report.ProblemCount==0,"ZIP64 count boundary, mixed language and emoji");
        watch.Restart();
        var result=report.Compare(report.Sources[1]);
        Console.WriteLine("Build 100000 rows: "+watch.ElapsedMilliseconds+" ms");
        Expect(result.Count==100000 && result.All(x=>x.Missing),"100k omissions");
        var collector=new StopCopy();bool cancelled=false;
        try{Collector.Run(report,result.Select(x=>x.Item).Take(3).ToArray(),root,collector.Stop.Token,collector);}
        catch(IOException ex){cancelled=ex.InnerException is OperationCanceledException;}
        var output=Directory.GetDirectories(root,"FileLens-*").Single();
        Expect(cancelled && Directory.GetFiles(output,"*",SearchOption.AllDirectories).Length==1 &&
            !Directory.GetFiles(output,"*.partial",SearchOption.AllDirectories).Any(),"cancelling collection retains only verified complete copy");
        Many(zip,100001);
        report=new Scanner().Inspect(new[]{zip,folder});
        Expect(report.FileCount==0 && report.ProblemCount>0,"reject ZIP above limit without reading payloads");
    }
    static void Streams(string root)
    {
        var d=Directory.CreateDirectory(Path.Combine(root,"大文件")).FullName;
        string original=Path.Combine(d,"大文件源.bin");
        string zip=Path.Combine(root,"相同数据.zip");
        var buf=new byte[1024*1024];new Random(174).NextBytes(buf);
        using(var fs=File.Create(zip))
        using(var z=new ZipArchive(fs,ZipArchiveMode.Create))
        using(var data=z.CreateEntry("同内容异名.bin",CompressionLevel.Fastest).Open())
        using(var output=File.Create(original)){
            for(int i=0;i<128;i++){output.Write(buf,0,buf.Length);data.Write(buf,0,buf.Length);}
        }
        var sw=Stopwatch.StartNew();
        var result=new Scanner().Inspect(new[]{d,zip});
        Console.WriteLine("128 MiB + ZIP scan: "+sw.ElapsedMilliseconds+" ms");
        Expect(result.FileCount==2 && result.Contents.Count==1 && result.Compare(result.Sources[0]).Single().Group==Category.Moved,"streamed 128 MiB file against ZIP");
        using(var stop=new CancellationTokenSource()) {
            sw.Restart();stop.CancelAfter(25);
            bool interrupted=false;
            try{new Scanner(stop.Token).Inspect(new[]{zip,d});}catch(OperationCanceledException){interrupted=true;}
            Console.WriteLine("Cancel returned at "+sw.ElapsedMilliseconds+" ms");
            Expect(interrupted && sw.ElapsedMilliseconds<3000,"cancel inside large-file hashing");
        }
        using(var input=new FileStream(original,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
            var locked=new Scanner().Inspect(new[]{d});
            Expect(locked.FileCount==0 && locked.ProblemCount==1,"busy file excluded with warning");
        }
        File.WriteAllText(original,"later");
        using(var f=new FileStream(zip,FileMode.Open,FileAccess.Write)){f.SetLength(f.Length-3);}
        var broken=new Scanner().Inspect(new[]{d,zip});
        Expect(broken.ProblemCount>0 && broken.FileCount==1,"truncated ZIP preserves healthy source");
    }
    public static int Run(string root)
    {
        var p=Process.GetCurrentProcess();
        Boundary(root);
        GC.Collect();GC.WaitForPendingFinalizers();
        Streams(root);
        Console.WriteLine("Peak working set (test process) "+p.PeakWorkingSet64/1048576+" MiB");
        return 0;
    }
}
