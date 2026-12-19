using FileLens;
using System;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Windows.Controls;
using static Checks;

class Tests
{
    static void Zip(string archive,params string[] pairs)
    {
        using(var stream=File.Create(archive))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,false,Encoding.UTF8))
        for(int i=0;i<pairs.Length;i+=2)
        using(var output=new StreamWriter(zip.CreateEntry(pairs[i]).Open(),new UTF8Encoding(false))) output.Write(pairs[i+1]);
    }
    [STAThread] static int Main(string[] args)
    {
        try {
            if(args.Contains("preview")) {
                Desktop.Setup().ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown;
                var ui=new App();
                Render(ui.Window,"welcome");HitTest(ui.Window);
                ui.Get<Button>("Example").RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
                Expect(ui.Get<ListBox>("Rows").Items.Count==4 && !ui.Get<Button>("Gather").IsEnabled,"sample opens via homepage without file collection");
                Render(ui.Window,"results");
                var query=ui.Get<TextBox>("Search");
                query.Text="论文/";
                Expect(ui.Get<ListBox>("Rows").Items.Count==2 && ui.Get<TextBlock>("Explanation").Text.Contains("2 项"),"folder query with slash and match count");
                Render(ui.Window,"search");
                query.Text="调研";
                Expect(ui.Get<ListBox>("Rows").Items.Count==1,"query also matches other copies of same content");
                Escape(ui.Window);
                Expect(query.Text=="" && ui.Get<ListBox>("Rows").Items.Count==4,"escape clears search in place");
                query.Text="missing-keyword";
                Expect(ui.Get<ListBox>("Rows").Items.Count==0 && ui.Get<TextBlock>("Empty").Text.Contains("此分类"),"empty result names search scope");
                ui.Get<Button>("ClearSearch").RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
                Expect(query.Text=="" && ui.Get<ListBox>("Rows").Items.Count==4 && !ui.Get<Button>("ClearSearch").IsVisible,"clear search restores current category");
                ui.Get<ListBox>("Sources").SelectedIndex=1;
                Render(ui.Window,"small",928,568);
                ui.Get<Button>("Mode").RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
                Render(ui.Window,"dark");
                ui.Window.Close();
            }
            string tmp=Temp();
            try { if(args.Contains("stress"))return Stress.Run(tmp); Run(tmp,args.Length>0); }
            finally { Clean(tmp); }
            Console.WriteLine("PASS "+Count);return 0;
        } catch(Exception e) {Console.Error.WriteLine(e);return 1;}
    }
    static void Run(string tmp,bool uiTest)
    {
        string a=Path.Combine(tmp,"保留"),b=Path.Combine(tmp,"历史.zip"),c=Path.Combine(tmp,"备份");
        Directory.CreateDirectory(a);Directory.CreateDirectory(c);
        File.WriteAllText(Path.Combine(a,"readme.txt"),"一\n二\n");
        File.WriteAllText(Path.Combine(a,"moved.txt"),"move");
        File.WriteAllText(Path.Combine(a,"main.txt"),"current");
        File.WriteAllText(Path.Combine(a,"same.txt"),"same");
        File.WriteAllText(Path.Combine(c,"2.txt"),"unique");
        File.WriteAllText(Path.Combine(c,"3.txt"),"second");
        Zip(b,"readme.txt","一\r\n二\r\n","other/oldname.txt","move","main.txt","old","same.txt","same","用户/草图.txt","unique","empty","");
        var result=new Scanner().Inspect(new[]{a,b,c});
        var rows=result.Compare(result.Sources[0]);
        foreach(var w in result.Sources.SelectMany(s=>s.Warnings)) Console.WriteLine(w.Rel+" "+w.Message);
        Expect(result.ProblemCount==0 && result.FileCount==12,"combined folder, Unicode ZIP, second folder");
        Expect(result.Sources[0].Exclusive==2 && result.Sources[1].Exclusive==3 && result.Sources[2].Exclusive==1,"exclusive count by content, not paths");
        Expect(rows.Count==9 && rows.Count(r=>r.Missing)==5,"count distinct missing content");
        Expect(rows.Count(r=>r.Tag=="仅换行不同")==1,"CRLF vs LF identified without discarding");
        Expect(rows.Count(r=>r.Group==Category.Version)==2,"two colliding versions");
        Expect(rows.Count(r=>r.Group==Category.Moved)==1,"renamed content not missing");
        Expect(rows.Single(r=>r.Name=="草图.txt").Instances.Count==2,"duplicates coalesced, original paths retained");
        Expect(result.Compare(result.Sources[1]).Count(r=>r.Missing)==3,"switch source without rescanning");
        Expect(rows.Single(r=>r.Name=="empty").Item.Size==0,"zero length entry");
        var copies=rows.Where(r=>r.Missing).Select(x=>x.Item).ToArray();
        string dest=Collector.Run(result,copies,tmp,default,null);
        Expect(Directory.GetFiles(dest,"*",SearchOption.AllDirectories).Length==5,"one collected file per distinct omission");
        Expect(File.ReadAllText(Path.Combine(dest,@"S02\用户\草图.txt"))=="unique" && File.ReadAllText(Path.Combine(dest,@"S02\main.txt"))=="old","original paths and versions preserved");
        Expect(File.ReadAllText(Path.Combine(a,"main.txt"))=="current","no overwrite");
        bool inside=false;
        try {Collector.Run(result,copies,c,default,null);}catch(IOException){inside=true;}
        Expect(inside,"reject output within a source");
        File.WriteAllText(Path.Combine(c,"3.txt"),"SECOND");
        bool changed=false;
        try {Collector.Run(result,copies,tmp,default,null);}catch(IOException){changed=true;}
        Expect(changed && !Directory.EnumerateFiles(tmp,"*.partial",SearchOption.AllDirectories).Any(),"changed file cannot be silently copied");
        var invalid=Path.Combine(tmp,"invalid.zip");
        Zip(invalid,"../escape","bad","D:/file","bad","name:stream","bad","A.txt","bad","a.txt","bad","CON","bad","ok.txt","ok");
        var report=new Scanner().Inspect(new[]{invalid,a});
        Expect(report.ProblemCount==6 && report.FileCount==5,"reject traversal, streams, devices and ambiguous case");
        Expect(report.Compare(report.Sources[1]).Count(r=>r.Note!=null)==6,"unreadable items kept separate");
        string crc=Path.Combine(tmp,"bad-crc.zip");
        Zip(crc,"doc","sample");
        var raw=File.ReadAllBytes(crc);
        for(int i=0;i+46<raw.Length;i++) if(BitConverter.ToUInt32(raw,i)==0x02014b50) {raw[i+16]^=1;break;}
        File.WriteAllBytes(crc,raw);
        Expect(new Scanner().Inspect(new[]{crc}).ProblemCount==1,"CRC mismatch reported");
        File.WriteAllText(crc,"not a ZIP");
        Expect(new Scanner().Inspect(new[]{crc}).ProblemCount==1,"broken archive reported");
        bool stopped=false;
        try{new Scanner(new CancellationToken(true)).Inspect(new[]{a,b});}catch(OperationCanceledException){stopped=true;}
        Expect(stopped,"cancellation");
        string replica=Path.Combine(tmp,"same-as-folder.zip");
        Zip(replica,"same.txt","same","readme.txt","一\n二\n","moved.txt","move","main.txt","current");
        var twins=new Scanner().Inspect(new[]{a,replica,b});
        Expect(twins.Sources[0].Twin==2 && twins.Sources[1].Twin==1 && twins.Sources[2].Twin==0,"exact file tree equivalence across folder and ZIP");
        Zip(replica,"same.txt","same","readme.txt","一\n二\n","renamed.txt","move","main.txt","current");
        var renamed=new Scanner().Inspect(new[]{a,replica});
        Expect(renamed.Sources.All(s=>s.Twin==0 && s.Coverage==100),"100% coverage need not mean identical paths");
        var single=Path.Combine(tmp,"line");
        Directory.CreateDirectory(single);
        File.WriteAllText(Path.Combine(single,"f"),"hello\n");
        Zip(replica,"f","hello");
        var line=new Scanner().Inspect(new[]{single,replica});
        Expect(line.Compare(line.Sources[0]).Any(r=>r.Group==Category.Version && r.Tag!="仅换行不同"),"missing final newline is not a change of EOL style");
        var collide=Path.Combine(tmp,"collide.zip");
        Zip(collide,"sub","file","sub/a.txt","nested");
        var collideReport=new Scanner().Inspect(new[]{collide});
        Expect(collideReport.ProblemCount==2 && collideReport.FileCount==0,"ZIP file-vs-directory prefix conflict rejected");
        var shrunk=Path.Combine(tmp,"shrunk.zip");
        Zip(shrunk,"one.txt","1","two.txt","2");
        var shrunkReport=new Scanner().Inspect(new[]{shrunk});
        var secondEntry=shrunkReport.Sources[0].Files.Single(f=>f.Rel=="two.txt");
        Zip(shrunk,"one.txt","1");
        bool shrunkRejected=false;
        try {Collector.Run(shrunkReport,new[]{secondEntry},tmp,default,null);}
        catch(IOException ex){shrunkRejected=ex.InnerException is IOException && ex.InnerException.Message.Contains("压缩包已经变化");}
        Expect(shrunkRejected,"shrunk ZIP before collect throws IOException instead of ArgumentOutOfRangeException");
        var missingDir=Path.Combine(tmp,"gone-folder");
        var missingReport=new Scanner().Inspect(new[]{missingDir});
        Expect(!missingReport.Sources[0].Zip && missingReport.ProblemCount==1 && missingReport.Compare(missingReport.Sources[0]).Single().Item.Address==missingDir,"missing folder stays folder without doubled warning address");
        var middle=new MiddleName();
        string longName="very-long-backup-filename-2026.docx";
        Expect((string)middle.Convert(new object[]{longName,double.NaN,new System.Windows.Media.FontFamily("Segoe UI"),System.Windows.FontWeights.Normal,14d},typeof(string),null,System.Globalization.CultureInfo.CurrentCulture)==longName,"MiddleName handles NaN width without collapsing");
        var big=Path.Combine(tmp,"many.zip");
        using(var fs=File.Create(big))
        using(var z=new ZipArchive(fs,ZipArchiveMode.Create)) {
            for(int i=0;i<10000;i++)using(var s=z.CreateEntry("part/"+i.ToString("D6")+".txt").Open())
            using(var output=new StreamWriter(s,new UTF8Encoding(false)))
                output.Write("file "+(i%7500));
        }
        var sw=System.Diagnostics.Stopwatch.StartNew();
        var large=new Scanner().Inspect(new[]{big,a});
        var missingBig=large.Compare(large.Sources[1]).Count(r=>r.Missing);
        Console.WriteLine("10k synthetic ZIP scan + comparison: "+sw.ElapsedMilliseconds+"ms");
        Expect(missingBig==7500 && large.FileCount==10004 && large.ProblemCount==0,"10,000-entry ZIP with 7,500 distinct contents");
        if(uiTest) {
            var ui=new App();
            Render(ui.Window,"welcome-small",928,568);
            Expect(RoutedDrop(ui.Window,ui.Get<Button>("ChooseDir"),a,a,Path.Combine(a,"readme.txt")),"folder drop through WPF child, hover and leave feedback");
            Expect(ui.Get<TextBlock>("DropPrompt").Text.Contains("再拖入") && ui.Get<TextBlock>("Status").Text.Contains("跳过 2"),"one source prompt and duplicate or unsupported drop feedback");
            Render(ui.Window,"single",928,568);
            ui.Window.Dispatcher.BeginInvoke(new Action(()=>ui.Add(new[]{b,c})));
            for(int t=0;t<100 && ui.Get<ListBox>("Rows").Items.Count==0;t++) Pump(25);
            Expect(ui.Get<ListBox>("Rows").Items.Count==5,"real asynchronous scan in window");
            ui.Get<TextBox>("Search").Text="\""+Path.Combine(c,"3.txt")+"\"";
            Expect(ui.Get<ListBox>("Rows").Items.Count==1,"Explorer quoted absolute path");
            ui.Get<TextBox>("Search").Text=b+"  ›  用户\\草图.txt";
            Expect(ui.Get<ListBox>("Rows").Items.Count==1,"paste ZIP location from copy button");
            ui.Get<TextBox>("Search").Text="用户/草图";
            Expect(ui.Get<ListBox>("Rows").Items.Count==1 && ui.Get<Button>("Gather").Content.ToString()=="收集全部遗漏","ZIP path search and explicit collection scope");
            Escape(ui.Window);
            ui.Select(5);
            Expect(ui.Get<ListBox>("Rows").Items.Count==2,"exclusive source filter");
            ui.Select(1);
            Expect(ui.Get<ListBox>("Rows").Items.Count==2,"version filter");
            ui.Get<TextBox>("Search").Text="readme";
            Expect(ui.Get<ListBox>("Rows").Items.Count==1,"query filter");
            ui.Get<ListBox>("Rows").SelectedIndex=0;ui.Details();
            Render(ui.Window,"details");
            Expect(ui.Get<ListBox>("Locations").Items.Count==1 && ui.Get<TextBox>("ReferenceHash").Text.Length==64,"inspect version and counterpart hashes");
            ui.Get<Button>("Dismiss").RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            Expect(ui.Get<System.Windows.Controls.Grid>("Results").IsEnabled && ui.Window.AllowDrop,"dismiss detail panel");
            ui.Present(report);
            ui.Select(3);Render(ui.Window,"warnings");
            var few=new Source(@"D:\目标",false,1);
            var many=new Source(@"D:\历史记录_"+new string('图',90)+".zip",true,2);
            for(int i=0;i<100000;i++)many.Files.Add(new Entry{Owner=many,Rel="插图📦\\"+new string('长',40)+"_"+i.ToString("D6")+".png",Hash="example"+i,Size=i+100});
            var bigUi=new Report(new[]{few,many},true);
            var table=ui.Get<ListBox>("Rows");
            Action<Action> dispatch=action=>ui.Window.Dispatcher.BeginInvoke(action);
            dispatch(()=>ui.Present(bigUi,null,bigUi.Compare(few)));
            for(int t=0;t<150 && table.Items.Count!=100000;t++)Pump(20);
            Expect(table.Items.Count==100000,"100000 rows in live list");
            Render(ui.Window,"long",928,568);
            table.ScrollIntoView(table.Items[99999]);Pump(250);
            Expect(table.ItemContainerGenerator.ContainerFromIndex(99999)!=null,"virtualized final row accessible");
            dispatch(()=>{var input=ui.Get<TextBox>("Search");input.Text="0001";input.Text="01";input.Text="099999.png";});
            for(int t=0;t<150 && table.Items.Count!=1;t++)Pump(20);
            Expect(table.Items.Count==1 && ((Row)table.Items[0]).Name.EndsWith("099999.png"),"rapid query changes use only last result");
            dispatch(()=>ui.Get<ListBox>("Sources").SelectedIndex=1);
            for(int t=0;t<250 && table.Items.Count!=100000;t++)Pump(20);
            Expect(ui.Get<TextBlock>("Ratio").Text=="100%" && table.Items.Count==100000,"switch source in 100000-row list");
            dispatch(()=>{ui.Get<ListBox>("Sources").SelectedIndex=0;ui.Get<Button>("Cancel").RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));});
            Pump(480);
            Expect(ui.Get<ListBox>("Sources").SelectedIndex==1 && ui.Get<TextBlock>("Ratio").Text=="100%","cancel switch restores corresponding selection");
            ui.Window.Close();
        }
    }
}


