using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace FileLens
{
    internal static class ThemeMenu
    {
        static bool SystemDark(bool fallback)
        {
            try {
                var value=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",null);
                return value is int i ? i==0 : fallback;
            } catch(System.Security.SecurityException){return fallback;}
              catch(UnauthorizedAccessException){return fallback;}
              catch(System.IO.IOException){return fallback;}
        }
        public static void Attach(Window win,bool fallback,Action<Window,bool> apply)
        {
            var button=(Button)win.FindName("Mode");
            var menu=new ContextMenu{PlacementTarget=button,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
            button.ContextMenu=menu;
            button.Click+=(s,e)=>menu.IsOpen=true;
            int mode=0;
            var labels=new[]{"跟随系统","浅色","深色"};
            void Update(){
                bool dark=mode==0?SystemDark(fallback):mode==2;
                apply(win,dark);
                button.ToolTip="外观 · "+labels[mode]+(mode==0?(dark?"（深色）":"（浅色）"):"");
                System.Windows.Automation.AutomationProperties.SetName(button,button.ToolTip.ToString());
                for(int i=0;i<labels.Length;i++)((MenuItem)menu.Items[i]).IsChecked=i==mode;
            }
            for(int i=0;i<labels.Length;i++){
                int index=i;
                var item=new MenuItem{Header=labels[i],IsCheckable=true};
                item.Click+=(s,e)=>{mode=index;Update();};
                menu.Items.Add(item);
            }
            Update();
            win.SourceInitialized+=(s,e)=>{
                var source=(HwndSource)PresentationSource.FromVisual(win);
                source.AddHook((IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled)=>{
                    if(mode==0 && (msg==0x1A || msg==0x31A)) Update();
                    return IntPtr.Zero;
                });
            };
        }
    }

    internal static class DisplayFit
    {
        [StructLayout(LayoutKind.Sequential)] struct Box {public int Left,Top,Right,Bottom;}
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Box rect);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        internal static Rect Fit(Rect rect,Rect area){
            double w=Math.Min(rect.Width,area.Width),h=Math.Min(rect.Height,area.Height);
            return new Rect(Math.Max(area.Left,Math.Min(area.Right-w,rect.Left)),
                Math.Max(area.Top,Math.Min(area.Bottom-h,rect.Top)),w,h);
        }
        public static void Attach(Window win)
        {
            var root=(FrameworkElement)win.Content;
            double designWidth=win.MinWidth,designHeight=win.MinHeight;
            win.MinWidth=designWidth*0.60;win.MinHeight=designHeight*0.60;
            var scale=new ScaleTransform();
            root.LayoutTransform=scale;
            void Resize(){
                double ratio=Math.Min(1,Math.Min(win.ActualWidth/designWidth,win.ActualHeight/designHeight));
                if(ratio<=0)return;
                scale.ScaleX=scale.ScaleY=ratio;
                var chrome=System.Windows.Shell.WindowChrome.GetWindowChrome(win);
                if(chrome!=null)chrome.CaptionHeight=51*ratio;
            }
            win.SizeChanged+=(s,e)=>Resize();
            win.SourceInitialized+=(s,e)=>{
                var source=(HwndSource)PresentationSource.FromVisual(win);
                void Refit(){
                    if(!win.IsVisible || win.WindowState!=WindowState.Normal || source.IsDisposed)return;
                    var hwnd=source.Handle;
                    if(!GetWindowRect(hwnd,out var b))return;
                    var a=System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
                    var before=new Rect(b.Left,b.Top,b.Right-b.Left,b.Bottom-b.Top);
                    var after=Fit(before,new Rect(a.X,a.Y,a.Width,a.Height));
                    if(before!=after)SetWindowPos(hwnd,IntPtr.Zero,(int)after.X,(int)after.Y,(int)after.Width,(int)after.Height,0x14);
                }
                win.IsVisibleChanged+=(sender,args)=>{
                    if(win.IsVisible && win.ShowInTaskbar)win.Dispatcher.BeginInvoke(new Action(Refit));
                };
                win.DpiChanged+=(sender,args)=>win.Dispatcher.BeginInvoke(new Action(Refit));
                source.AddHook((IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled)=>{
                    if(msg==0x7E || msg==0x232)win.Dispatcher.BeginInvoke(new Action(Refit));
                    return IntPtr.Zero;
                });
            };
        }
    }
}
