using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace FileLens
{
    internal sealed class App
    {
        [STAThread] public static void Main(string[] args)
        {
            var runtime=Desktop.Setup();
            var ui=new App();
            if(args.Length>0) ui.Window.ContentRendered+=(s,e)=>{if(!ui.started){ui.started=true;ui.Add(args);}};
            runtime.Run(ui.Window);
        }
        bool started,closing;
        public readonly Window Window=Desktop.Load();
        readonly List<string> paths=new List<string>();
        Report report;
        List<Row> rows=new List<Row>();
        int active;
        readonly string intro,hint,dropPrompt,firstStep;
        string explanation;
        bool changing;
        Source displayed;
        CancellationTokenSource filtering;
        CancellationTokenSource pending;
        internal T Get<T>(string name) where T:FrameworkElement => (T)Window.FindName(name);
        Button Button(string name)=>Get<Button>(name);
        TextBlock Text(string name)=>Get<TextBlock>(name);
        ListBox Sources=>Get<ListBox>("Sources");
        ListBox Table=>Get<ListBox>("Rows");
        TextBox Search=>Get<TextBox>("Search");
        void Show(string name,bool yes)=>Get<FrameworkElement>(name).Visibility=yes ? Visibility.Visible:Visibility.Collapsed;
        void Status(string message) { Text("Status").Text=message; Text("Status").ToolTip=message; }
        public App()
        {
            intro=Text("Intro").Text; hint=Text("Hint").Text;
            dropPrompt=Text("DropPrompt").Text; firstStep=Text("Status").Text;
            Get<Border>("SearchBar").PreviewMouseLeftButtonDown+=(s,e)=>Search.Focus();
            Button("ClearSearch").Click+=(s,e)=>{Search.Clear();Search.Focus();};
            foreach(var n in new[]{"AddDir","ChooseDir"}) Button(n).Click+=(s,e)=>{
                try {var selected=Desktop.Folder(Window,"选择一个待比较的文件夹"); if(selected!=null) Add(new[]{selected});}catch(Exception err){Error(err);}
            };
            foreach(var n in new[]{"AddZip","ChooseZip"}) Button(n).Click+=(s,e)=>{
                var dialog=new OpenFileDialog {Title="选择一个或多个 ZIP",Filter="ZIP 压缩包|*.zip",Multiselect=true};
                if(dialog.ShowDialog(Window)==true) Add(dialog.FileNames);
            };
            Button("Example").Click+=(s,e)=>{paths.Clear();Present(Report.Example());};
            Button("Reset").Click+=(s,e)=>{paths.Clear();StartView();};
            Button("Refresh").Click+=(s,e)=>Scan();
            Button("Exclusive").Click+=(s,e)=>{Search.Clear();Select(5);};
            Button("Cancel").Click+=(s,e)=>pending?.Cancel();
            Button("Gather").Click+=(s,e)=>Gather();
            Button("Help").Click+=(s,e)=>Desktop.Details(Window,"FileLens   /   使用说明",
                "01    拖入多个本地文件夹或 ZIP，选择准备保留的那一份。F5 重新扫描。Ctrl + F 在当前分类中查文件名、路径或来源，Esc 清空搜索。来源旁的 × 只移出来源。\n\n"+
                "02    按字节内容的 SHA-256 分组，每一种内容只列一行。覆盖率 = 这一份包含的内容种数 ÷ 所有来源已核实的内容种数。双击可核对实际位置。\n\n"+
                "03    同路径不同版也计入遗漏。2 MB 以内的 UTF-8 文本会额外判断 CRLF / LF 差异，仍按两种字节内容保留。异路径同内容只表示找到相同内容，不能证明发生过改名。\n\n"+
                "04    收集时每种遗漏只复制一个代表文件，以来源编号 S01、S02 等分开，保留相对路径。搜索和筛选不改变收集范围。\n\n"+
                "05    清单仅反映扫描时可读的数据。空目录、元数据、权限、备用数据流、嵌套 ZIP 内部及历史副本数不参与对比。未核实的文件可能影响结论。即使覆盖 100%，也请保留必要的备份。");
            Window.PreviewDragOver+=(s,e)=>{e.Effects=pending==null && e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
            Window.PreviewDrop+=(s,e)=>{
                e.Handled=true;e.Effects=DragDropEffects.None;
                try {
                    if(pending!=null || !(e.Data.GetData(DataFormats.FileDrop) is string[] input))return;
                    e.Effects=DragDropEffects.Copy;Add(input);
                }catch(Exception){Status("无法读取拖入的项目。请从资源管理器拖入本地文件夹或 ZIP。");}
            };
            Button("Dismiss").Click+=(s,e)=>CloseDetails();
            Get<Border>("Scrim").MouseLeftButtonDown+=(s,e)=>CloseDetails();
            Button("CopyLocation").Click+=(s,e)=>{
                if(Get<ListBox>("Locations").SelectedItem is Entry copy){
                    try {Clipboard.SetText(copy.Address); Status("已复制所选位置");}
                    catch(Exception err){Error(err);}
                }
            };
            Window.PreviewKeyDown+=(s,e)=>{
                if(Get<Grid>("Evidence").Visibility==Visibility.Visible) {
                    if(e.Key==Key.Escape){CloseDetails();e.Handled=true;}
                    return;
                }
                if(e.Key==Key.Escape) {
                    if(pending!=null)pending.Cancel();
                    else if(report!=null && Search.Text.Length!=0)Search.Clear();
                    else return;
                    e.Handled=true;return;
                }
                if(pending!=null)return;
                if(e.Key==Key.F5) {Scan();e.Handled=true;}
                if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control && report!=null) {Search.Focus();Search.SelectAll();e.Handled=true;}
            };
            Window.Closing+=(s,e)=>{filtering?.Cancel();if(pending!=null){e.Cancel=true;closing=true;pending.Cancel();}};
            Sources.SelectionChanged+=(s,e)=>{if(!changing && Sources.SelectedItem is Source keep) Switch(keep);};
            Sources.AddHandler(System.Windows.Controls.Button.ClickEvent,new RoutedEventHandler((s,e)=>{
                if(e.OriginalSource is Button b && b.Tag is Source src && pending==null) {
                    if(report.Sample){StartView();return;}
                    paths.Remove(src.Root);Scan();
                }
            }));
            Search.TextChanged+=(s,e)=>{if(!changing)Filter();};
            Table.MouseDoubleClick+=(s,e)=>{if(ItemsControl.ContainerFromElement(Table,e.OriginalSource as DependencyObject) is ListBoxItem) Details();};
            Table.KeyDown+=(s,e)=>{if(e.Key==Key.Enter) Details();};
        }
        internal void Details()
        {
            if(!(Table.SelectedItem is Row row))return;
            Get<Grid>("Evidence").DataContext=row;
            Show("Hashes",row.Note==null && !report.Sample);
            bool different=row.Group==Category.Version;
            Show("ReferencePath",different);Show("ReferenceHash",different);
            if(different){
                Text("ReferencePath").Text="保留项  /  "+row.Counterpart.Display;
                Text("ReferencePath").ToolTip=row.Counterpart.Address;
                Get<TextBox>("ReferenceHash").Text=row.Counterpart.Hash;
            }
            Text("LocationTitle").Text=row.Note!=null?"未核实位置":"相同内容的位置   ·   "+row.Instances.Count.ToString("N0");
            var list=Get<ListBox>("Locations");
            list.ItemsSource=row.Instances;list.SelectedItem=row.Item;
            Show("TopActions",false);Show("Evidence",true);
            Get<Grid>("Results").IsEnabled=false;Window.AllowDrop=false;
            Button("Dismiss").Focus();
        }
        void CloseDetails()
        {
            Show("Evidence",false);Show("TopActions",true);
            Get<Grid>("Results").IsEnabled=true;Window.AllowDrop=true;
            Get<ListBox>("Locations").ItemsSource=null;
            Get<Grid>("Evidence").DataContext=null;
            Table.Focus();
        }
        void Error(Exception error)=>MessageBox.Show(Window,error.Message,"FileLens",MessageBoxButton.OK,MessageBoxImage.Warning);
        void StartView(int skipped=0)
        {
            filtering?.Cancel();report=null;displayed=null;rows=new List<Row>(); Table.ItemsSource=null; Sources.ItemsSource=null;
            changing=true;Search.Clear();changing=false;
            Show("Placeholder",true);Show("ClearSearch",false);
            bool one=paths.Count==1;
            Button("Reset").Content="清空";
            Show("Welcome",true);Show("Results",false);Show("TopActions",one);Show("Example",!one);
            Button("Refresh").IsEnabled=false;
            Text("Intro").Text=one?"再加一份备份\n就能开始对比":intro;
            Text("Hint").Text=one?"已添加   "+paths[0]:hint;
            Text("Hint").ToolTip=one?paths[0]:null;
            Text("DropPrompt").Text=one?"再拖入一个文件夹或 ZIP":dropPrompt;
            Status(Skipped(skipped)+(one?"可混合对比文件夹和 ZIP":firstStep));
        }
        static string Skipped(int count)=>count==0?"":"已跳过 "+count+" 个重复或不支持的项目  ·  ";
        internal void Add(IEnumerable<string> inputs)
        {
            if(pending!=null) return;
            int before=paths.Count,skipped=0;
            foreach(var raw in inputs) {
                skipped++;
                try {
                    string path=Path.GetFullPath(raw);
                    if(path.Length>3) path=path.TrimEnd('\\');
                    if(path.StartsWith(@"\\") || paths.Contains(path,StringComparer.OrdinalIgnoreCase)) continue;
                    if(Directory.Exists(path) || (path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase) && File.Exists(path))) {paths.Add(path);skipped--;}
                } catch(Exception) { }
            }
            if(before==paths.Count){Status("请添加不同的本地文件夹或 ZIP 文件。");return;}
            Scan(skipped);
        }
        async void Scan(int skipped=0)
        {
            if(pending!=null || report?.Sample==true && paths.Count==0) return;
            if(paths.Count<2){StartView(skipped);return;}
            string selected=(Sources.SelectedItem as Source)?.Root;
            var request=paths.ToArray();
            await Run("正在比较文件内容",async (token,progress)=>{
                var result=await Task.Run(()=>new Scanner(token,progress).Inspect(request),token);
                token.ThrowIfCancellationRequested();
                Source keep=result.Sources.FirstOrDefault(x=>x.Root==selected)??result.Sources[0];
                var prepared=await Task.Run(()=>result.Compare(keep,token),token);
                token.ThrowIfCancellationRequested();
                Present(result,selected,prepared);
                if(skipped>0)Status(Skipped(skipped)+Text("Status").Text);
            },true);
        }
        async Task Run(string label,Func<CancellationToken,IProgress<string>,Task> action,bool reset=false)
        {
            if(pending!=null) return;
            var current=pending=new CancellationTokenSource();
            Show("Busy",true);Window.AllowDrop=false;
            Get<FrameworkElement>("Welcome").IsEnabled=Get<FrameworkElement>("Results").IsEnabled=Get<FrameworkElement>("TopActions").IsEnabled=false;
            Text("TaskName").Text=label;Text("Progress").Text="准备中…";
            try {
                await action(current.Token,new Progress<string>(x=>{if(pending==current) Text("Progress").Text=x;}));
            } catch(Exception ex) {
                if(reset) {
                    paths.Clear();
                    if(report!=null) {
                        if(!report.Sample) paths.AddRange(report.Sources.Select(x=>x.Root));
                        Status("未完成重新扫描，仍显示上一次的结果。");
                    } else {
                        StartView();
                        Status("本次扫描已取消，可以重新添加来源。");
                    }
                }
                if(!closing && !(ex is OperationCanceledException)) Error(ex);
            } finally {
                current.Dispose();pending=null;
                Show("Busy",false);Window.AllowDrop=true;Get<FrameworkElement>("Welcome").IsEnabled=Get<FrameworkElement>("Results").IsEnabled=Get<FrameworkElement>("TopActions").IsEnabled=true;
                if(closing) Window.Close();
            }
        }
        internal void Present(Report result,string selected=null,List<Row> prepared=null)
        {
            report=result;
            Show("Welcome",false);Show("Results",true);Show("TopActions",true);
            Button("Refresh").IsEnabled=!report.Sample;Button("Reset").Content=report.Sample?"退出示例":"清空";
            changing=true;Sources.ItemsSource=result.Sources;
            Sources.SelectedItem=result.Sources.FirstOrDefault(x=>x.Root==selected)??result.Sources[0];
            changing=false;
            var keep=(Source)Sources.SelectedItem;
            Compare(keep,prepared??result.Compare(keep));
        }
        async void Switch(Source keep)
        {
            if(keep==displayed || pending!=null)return;
            filtering?.Cancel();
            if(report.FileCount<4000) {Compare(keep,report.Compare(keep));return;}
            var data=report;
            await Run("正在整理差异",async (token,progress)=>{
                var prepared=await Task.Run(()=>data.Compare(keep,token),token);
                token.ThrowIfCancellationRequested();
                Compare(keep,prepared);
            });
            if(displayed!=keep) {
                changing=true;Sources.SelectedItem=displayed;changing=false;
            }
        }
        void Compare(Source keep,List<Row> prepared)
        {
            displayed=keep;rows=prepared;
            changing=true;Search.Clear();changing=false;
            int missing=rows.Count(x=>x.Missing),version=rows.Count(x=>x.Group==Category.Version),issues=report.ProblemCount;
            bool verify=issues>0, none=report.FileCount==0;
            var prefix=report.Sample?"示例    /    ":"";
            Text("Keeping").Text=prefix+"只保留   "+keep.Name;
            Text("Keeping").ToolTip=keep.Root;
            Text("Ratio").Text=keep.Percent;
            var arc=Get<System.Windows.Shapes.Path>("Arc");
            double a=2*Math.PI*keep.Coverage/100;
            arc.Data=keep.Coverage<=0 ? Geometry.Empty : keep.Coverage>=100 ? (Geometry)new EllipseGeometry(new Point(42,42),38,38) :
                new PathGeometry(new[]{new PathFigure(new Point(42,4),new PathSegment[]{new ArcSegment(new Point(42+38*Math.Sin(a),42-38*Math.Cos(a)),new Size(38,38),0,keep.Coverage>50,SweepDirection.Clockwise,true)},false)});
            bool same=!verify && report.Sources.All(src=>src.Coverage==100);
            Text("Headline").Text=none?"没有可比较的文件":missing==0?(verify?"已读范围内未发现遗漏":same?"各来源的文件内容种类一致":"已覆盖全部已读文件内容"):
                (verify?"有 "+missing.ToString("N0")+" 份内容暂未找到":"会遗漏 "+missing.ToString("N0")+" 份不同内容");
            Text("Summary").Text=(verify?"⚠ "+issues.ToString("N0")+" 项未核实，结论不完整。  ":"")+
                (missing>0?(missing-version)+" 份在保留项中找不到，"+version+" 份是同路径的其他版本。":
                "只比对内容，不保证目录结构和副本数量相同。");
            Button("Gather").IsEnabled=!report.Sample && missing>0;
            Button("Gather").Content=report.Sample?"示例模式":"收集全部遗漏";
            var tabs=Get<WrapPanel>("Tabs");tabs.Children.Clear();
            string[] names={"遗漏","不同版","异路径","未核实","全部内容"};
            int[] counts={missing,version,rows.Count(r=>r.Group==Category.Moved),issues,report.Contents.Count};
            for(int i=0;i<names.Length;i++) {
                int k=i;
                var b=new Button{Content=names[i]+"  "+counts[i].ToString("N0"),Padding=new Thickness(11,7,11,7),Margin=new Thickness(0,0,2,0)};
                b.Click+=(s,e)=>Select(k);tabs.Children.Add(b);
            }
            Select(missing>0?0:verify?3:4);
            Status(prefix+report.Sources.Length+" 个来源   /   "+report.FileCount.ToString("N0")+" 个文件   /   "+report.Contents.Count.ToString("N0")+" 种内容      ·      双击一行查看全部位置和校验值");
        }
        internal void Select(int tab)
        {
            active=tab; int i=0;
            foreach(Button b in Get<WrapPanel>("Tabs").Children) {
                bool on=i++==tab;
                if(on)b.SetResourceReference(Control.BackgroundProperty,"Raised");else b.Background=Brushes.Transparent;
                b.SetResourceReference(Control.ForegroundProperty,on?"Accent":"Muted");
                b.BorderBrush=Brushes.Transparent;b.FontWeight=on?FontWeights.SemiBold:FontWeights.Normal;
            }
            string[] notes={"含不同版本，每种内容只列一个代表文件","同一相对路径，保留项里只有不同的内容","内容仍在，原路径或大小写不同","这些项目未计入覆盖率，双击查看原因","相同内容合并为一行，双击查看所有位置","只在当前保留项中找到的内容"};
            if(tab==5)Button("Exclusive").SetResourceReference(Control.BackgroundProperty,"Tint");else Button("Exclusive").Background=Brushes.Transparent;
            explanation=notes[tab];Text("Explanation").Text=explanation;Text("Explanation").ToolTip=explanation;
            Filter();
        }
        async void Filter()
        {
            filtering?.Cancel();
            string q=Search.Text.Trim().Replace('/','\\');
            if(q.Length>2 && q[0]=='"' && q[q.Length-1]=='"')q=q.Substring(1,q.Length-2);
            Show("Placeholder",Search.Text.Length==0);
            Show("ClearSearch",Search.Text.Length!=0);
            if(report==null)return;
            int tab=active;var keep=displayed;var data=rows;
            var work=filtering=new CancellationTokenSource();
            var token=work.Token;
            List<Row> Matches()
            {
                var selected=new List<Row>();
                foreach(var r in data){
                    token.ThrowIfCancellationRequested();
                    bool visible=tab==0?r.Missing:tab==1?r.Group==Category.Version:tab==2?r.Group==Category.Moved:
                        tab==3?r.Group==Category.Unknown:tab==5?r.Group==Category.Same && r.Instances.All(x=>x.Owner==keep):
                        r.Group!=Category.Unknown;
                    if(visible && r.Match(q))selected.Add(r);
                }
                return selected;
            }
            try {
                List<Row> list;
                if(data.Count<4000)list=Matches();
                else {
                    Table.ItemsSource=null;
                    Text("Empty").Text="正在筛选…";
                    if(q.Length!=0)await Task.Delay(130,token);
                    list=await Task.Run(()=>Matches(),token);
                    token.ThrowIfCancellationRequested();
                }
                Table.ItemsSource=list;
                Text("Explanation").Text=q.Length==0 ? explanation : "当前分类找到 "+list.Count.ToString("N0")+" 项   ·   Esc 清空搜索";
                Text("Empty").Text=list.Count>0?"":q!=""?"此分类下没有匹配项，试试其他分类或清空搜索":"此分类下没有文件";
            } catch(OperationCanceledException) { }
            finally {if(filtering==work)filtering=null;work.Dispose();}
        }
        async void Gather()
        {
            if(report==null || report.Sample || pending!=null) return;
            Entry[] missing=rows.Where(r=>r.Missing).Select(r=>r.Item).ToArray();
            if(missing.Length==0) return;
            if(MessageBox.Show(Window,(report.ProblemCount>0?"有未核实项目，本次结果不完整。\n\n":"")+"将复制全部 "+missing.Length+" 份遗漏内容（含不同版，约 "+Desktop.Size(missing.Sum(m=>m.Size))+"）。不受搜索和筛选影响。\n\n在目标中新建文件夹，按 S01、S02 等来源编号存放。不会覆盖原件。继续选择位置？","收集全部遗漏",MessageBoxButton.OKCancel)!=MessageBoxResult.OK) return;
            try {
                string parent=Desktop.Folder(Window,"选择保存位置 · 将新建 FileLens 文件夹");
                if(parent==null)return;
                string dest=null;
                await Run("正在复制并重新校验",async (token,progress)=>{
                    dest=await Task.Run(()=>Collector.Run(report,missing,parent,token,progress));
                });
                if(dest!=null && !closing) {
                    Status("已收集 "+missing.Length+" 份副本至 "+dest);
                    Desktop.ShowPath(dest);
                }
            } catch(Exception error){Error(error);}
        }
    }
}
