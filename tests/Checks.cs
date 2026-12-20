using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class Checks
{
    internal static int Count;
    internal static void Theme(Window w,int index)
    {
        var menu=((System.Windows.Controls.Button)w.FindName("Mode")).ContextMenu;
        var item=(System.Windows.Controls.MenuItem)menu.Items[index];
        item.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        Expect(item.IsChecked,"appearance choice "+index);
    }
    internal static void DisplayChecks(Window w)
    {
        var original=w.Resources["Paper"].ToString();
        Theme(w,2);Expect(w.Resources["Paper"].ToString()=="#FF22252B","dark override");
        Theme(w,1);Expect(w.Resources["Paper"].ToString()=="#FFFFFFFF","light override");
        Theme(w,0);Expect(w.Resources["Paper"].ToString()==original,"restore system appearance");
        var a=new Rect(-1920,-200,1920,1040);
        Expect(FileLens.DisplayFit.Fit(new Rect(-2100,300,2100,800),a)==new Rect(-1920,40,1920,800),"negative-coordinate display and work area");
        Expect(FileLens.DisplayFit.Fit(a,new Rect(0,0,1366,728))==new Rect(0,0,1366,728),"removed secondary monitor");
        var width=w.Width;var height=w.Height;
        foreach(int dpi in new[]{96,120,144,168,192}){
            w.Width=Math.Min(width,1366*96d/dpi);w.Height=Math.Min(height,728*96d/dpi);
            w.UpdateLayout();Pump(60);
            Expect(w.ActualWidth*dpi/96<=1367 && w.ActualHeight*dpi/96<=729,"fits work area at "+dpi+" dpi");
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth*dpi/96),(int)Math.Ceiling(w.ActualHeight*dpi/96),dpi,dpi,PixelFormats.Pbgra32);
            bitmap.Render(w);
            foreach(var name in new[]{"Exit","Mode","Example","ChooseDir"}){
                var c=(FrameworkElement)w.FindName(name);
                var bounds=c.TransformToAncestor(w).TransformBounds(new Rect(c.RenderSize));
                Expect(c.IsVisible && bounds.Width>0 && bounds.Top>=0 && bounds.Left>=0 && bounds.Right<=w.ActualWidth+1 && bounds.Bottom<=w.ActualHeight+1,"visible "+name+" at "+dpi+" dpi");
            }
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create("work/dpi-"+dpi+".png"))png.Save(file);
        }
        w.Width=width;w.Height=height;Pump(60);
    }
    internal static void Expect(bool result,string name)
    {
        if(!result) throw new InvalidOperationException("FAILED: "+name);
        Count++;
        Console.WriteLine("  OK    "+name);
    }
    // Exercise the WPF route with a local CF_HDROP payload, without moving the user's pointer.
    internal static bool RoutedDrop(Window window,FrameworkElement target,params string[] paths)
    {
        var data=new DataObject(DataFormats.FileDrop,paths);
        DragEventArgs Route(RoutedEvent evt) {
            var args=(DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs),
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance,null,
                new object[]{data,DragDropKeyStates.LeftMouseButton,DragDropEffects.Copy,target,new Point(1,1)},null);
            args.RoutedEvent=evt;target.RaiseEvent(args);return args;
        }
        var glow=(FrameworkElement)window.FindName("Highlight");
        Route(DragDrop.PreviewDragEnterEvent);
        bool lit=glow.Visibility==Visibility.Visible;
        var over=Route(DragDrop.PreviewDragOverEvent);
        var drop=Route(DragDrop.PreviewDropEvent);
        return lit && over.Effects==DragDropEffects.Copy && drop.Handled && drop.Effects==DragDropEffects.Copy &&
            glow.Visibility==Visibility.Collapsed;
    }
    internal static void Escape(Window window)
    {
        window.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(window),0,System.Windows.Input.Key.Escape){
            RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
    }
    internal static void Pump(int ms)
    {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(ms) };
        timer.Tick+=(s,e)=>{timer.Stop();frame.Continue=false;};
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
    internal static void Render(Window window,string name,int w=0,int h=0)
    {
        // Place the test window outside the visible desktop, without activation.
        if(!window.IsVisible) {
            window.ShowActivated=false;window.ShowInTaskbar=false;
            window.WindowStartupLocation=WindowStartupLocation.Manual;
            window.Left=-20000;window.Top=-20000;
            window.Show();
        }
        if(w!=0)window.Width=w;if(h!=0)window.Height=h;
        Pump(140);
        window.UpdateLayout();
        var root=(FrameworkElement)window.Content;
        var bitmap=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var output=File.Create("work/"+name+".png")) encoder.Save(output);
        Console.WriteLine("Rendered "+name);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd,int code,IntPtr w,IntPtr l);
    internal static void HitTest(Window window)
    {
        var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
        int Probe(Point screen) {
            var p=new IntPtr(unchecked(((int)screen.Y<<16)|((int)screen.X&65535)));
            return SendMessage(handle,0x84,IntPtr.Zero,p).ToInt32();
        }
        var label=window.PointToScreen(new Point(110,27));
        int title=Probe(label);
        Expect(title==2,"native draggable title");
        foreach(var name in new[]{"Exit","Zoom","Min","Help","Mode"}) {
            var b=(FrameworkElement)window.FindName(name);
            int code=Probe(b.PointToScreen(new Point(b.ActualWidth/2,b.ActualHeight/2)));
            Expect(code==1,"clickable title button "+name+" hit="+code);
        }
    }
    internal static string Temp()
    {
        string parent=Path.GetFullPath("work");
        if(!Directory.Exists(parent) || (File.GetAttributes(parent)&FileAttributes.ReparsePoint)!=0) throw new IOException("Invalid test folder");
        string path=Path.Combine(parent,"test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);return path;
    }
    internal static void Clean(string path)
    {
        if(Path.GetDirectoryName(Path.GetFullPath(path))==Path.GetFullPath("work") &&
            Path.GetFileName(path).StartsWith("test-",StringComparison.Ordinal) &&
            (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)
            Directory.Delete(path,true);
    }
}
