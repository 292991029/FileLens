using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Input;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Shapes;

namespace FileLens
{
    internal static class Look
    {
        const bool lens=true;
        public static bool Dark {get;private set;}
        static SolidColorBrush Paint(string hex) {
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();return brush;
        }
        static void Set(Window win,bool dark)
        {
            Dark=dark;
            var colors=win.Resources;
            void Add(string name,string light,string night)=>colors[name]=Paint(dark?night:light);
            Add("Ink","#1A202B","#F4F5F8");
            Add("Muted","#636D7E","#B1B9C9");
            Add("Faint","#8C96A7","#8D94A4");
            Add("Stroke","#E6E9EF","#363940");
            Add("Side","#F7F8FA","#1B1D22");
            Add("Paper","#FFFFFF","#22252B");
            Add("Raised","#FFFFFF","#2C3038");
            Add("Soft","#F2F4F8","#30343D");
            Add("Over","#0E1C2846","#12FFFFFF");
            Add("Thumb","#CDD3DE","#515863");
            Add("Danger","#A74516","#FFC79A");
            Add("Warning","#FFF4E7","#422F25");
            Add("Good","#0B7959","#5DDBB0");
            Add("GoodPale","#E5F7F0","#193C36");
            Add("Blue","#345BC8","#A5B9FF");
            Add("BluePale","#EAF0FF","#2B395D");
            Add("Plum","#7D48C2","#C4ACFF");
            Add("PlumPale","#F3EDFE","#3B3051");
            Add("Rose","#B43863","#FFAAC6");
            Add("RosePale","#FDE9F0","#4F2A38");
            Add("PrimaryFill",lens?"#3459E7":"#D94920",lens?"#4669EC":"#DA4B22");
            Add("Accent",lens?"#264BD5":"#C13B14",lens?"#9EB6FF":"#FF9C75");
            Add("Tint",lens?"#E6ECFF":"#FFEBE1",lens?"#2D3956":"#48312C");
            Add("SelectStroke",lens?"#B4C5FA":"#F1B499",lens?"#566C9F":"#905B4B");
            Add("ArtTop",lens?"#F0F5FF":"#FFF7F0",lens?"#242C41":"#382B28");
            Add("ArtBottom",lens?"#E4EDFF":"#FFE9DB",lens?"#202433":"#2F2626");
            var shape=(Path)win.FindName("ModeIcon");
            if(shape!=null)shape.Data=Geometry.Parse(dark?"M14,10 A4,4 0 1 1 6,10 A4,4 0 1 1 14,10 M10,1 V3 M10,17 V19 M1,10 H3 M17,10 H19 M3.6,3.6 L5,5 M15,15 L16.4,16.4 M3.6,16.4 L5,15 M15,5 L16.4,3.6":"M17.5,12.5 A8,8 0 0 1 7.5,2.5 A8,8 0 1 0 17.5,12.5 Z");
            var toggle=(Button)win.FindName("Mode");
            if(toggle!=null)toggle.ToolTip=dark?"切换浅色":"切换深色";
        }
        public static string TypeOf(string ext)
        {
            switch(ext) {
                case "JPG":case "PNG":case "WEBP":case "GIF":case "PSD":case "JPEG":case "AVIF":case "HEIC":case "SVG":case "TIFF":case "EXR":case "RAW":case "BMP": return "img";
                case "MP4":case "MP3":case "FLAC":case "WAV":case "MOV":case "AVI":case "MKV":case "M4A": return "media";
                case "CSV":case "XLS":case "XLSX":case "TSV":return "sheet";
                case "ZIP":case "7Z":case "GZ":case "TAR":case "RAR":return "zip";
                case "JS":case "CSS":case "CS":case "JSON":case "TS":case "HTML":case "XML":case "PY":return "code";
                case "PDF":case "PPT":case "PPTX":return "pdf";
                default:return "doc";
            }
        }
        public static void Setup(Window win)
        {
            Set(win,!lens);
            var chrome=new WindowChrome{CaptionHeight=51,ResizeBorderThickness=new Thickness(5),
                CornerRadius=new CornerRadius(0),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false};
            WindowChrome.SetWindowChrome(win,chrome);
            WindowChrome.SetIsHitTestVisibleInChrome((UIElement)win.FindName("Tools"),true);
            Button Cmd(string name)=>(Button)win.FindName(name);
            Cmd("Mode").Click+=(s,e)=>Set(win,!Dark);
            Cmd("Min").Click+=(s,e)=>win.WindowState=WindowState.Minimized;
            Cmd("Zoom").Click+=(s,e)=>win.WindowState=win.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
            Cmd("Exit").Click+=(s,e)=>win.Close();
            win.StateChanged+=(s,e)=>{
                bool big=win.WindowState==WindowState.Maximized;
                ((FrameworkElement)win.Content).Margin=big?new Thickness(SystemParameters.ResizeFrameVerticalBorderWidth+SystemParameters.FixedFrameVerticalBorderWidth+3):new Thickness(0);
                ((Path)win.FindName("ZoomIcon")).Data=Geometry.Parse(big?"M7,7 V4 H16 V13 H13 M4,7 H13 V16 H4 Z":"M4,4 H16 V16 H4 Z");
                Cmd("Zoom").ToolTip=big?"还原":"最大化";
            };
            ((Image)win.FindName("Art")).Source=Artwork.Picture();
            var highlight=(Border)win.FindName("Highlight");
            win.PreviewDragEnter+=(s,e)=>{if(win.AllowDrop && e.Data.GetDataPresent(DataFormats.FileDrop))highlight.Visibility=Visibility.Visible;};
            win.PreviewDragLeave+=(s,e)=>{var p=e.GetPosition(win);if(p.X<=1||p.Y<=1||p.X>=win.ActualWidth-1||p.Y>=win.ActualHeight-1)highlight.Visibility=Visibility.Collapsed;};
            win.PreviewDrop+=(s,e)=>highlight.Visibility=Visibility.Collapsed;
            win.Deactivated+=(s,e)=>highlight.Visibility=Visibility.Collapsed;
            win.PreviewMouseMove+=(s,e)=>{if(e.LeftButton==MouseButtonState.Released)highlight.Visibility=Visibility.Collapsed;};
        }
    }
}
