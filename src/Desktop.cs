using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyTitle("FileLens · 备份内容对比")]
[assembly: AssemblyProduct("FileLens")]
[assembly: AssemblyVersion("0.3.1.0")]
[assembly: AssemblyFileVersion("0.3.1.0")]

namespace FileLens
{
    internal static class Desktop
    {
        public static Stream Resource(string name) => typeof(Desktop).Assembly.GetManifestResourceStream(name);
        public static Application Setup()
        {
            var app = new Application();
            using (var input = Resource("Theme.xaml"))
                app.Resources = (ResourceDictionary)XamlReader.Load(input);
            app.Resources["MiddleName"]=new MiddleName();
            return app;
        }
        public static Window Load()
        {
            using (var input = Resource("Shell.xaml"))
            using (var icon = Resource("app.ico"))
            {
                var w = (Window)XamlReader.Load(input);
                var frames = BitmapDecoder.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames; w.Icon=frames[frames.Count-1];
                DisplayFit.Attach(w);
                w.Width = Math.Min(w.Width, SystemParameters.WorkArea.Width);
                w.Height = Math.Min(w.Height, SystemParameters.WorkArea.Height);
                w.MinHeight = Math.Min(w.Height, w.MinHeight);
                w.MinWidth = Math.Min(w.Width, w.MinWidth);
                Look.Setup(w);
                return w;
            }
        }
        public static string Size(long bytes)
        {
            string[] suffix = { "B","KB","MB","GB","TB","PB" };
            double n = bytes;
            int i=0;
            while (n>=1024 && i<suffix.Length-1) { n/=1024; i++; }
            return n.ToString(i==0?"0":"0.#") + " " + suffix[i];
        }
        public static void ShowPath(string file, bool select=false)
        {
            using (Process.Start(new ProcessStartInfo("explorer.exe", (select ? "/select," : "") + "\"" + file + "\"") { UseShellExecute=false })) { }
        }
        public static void Details(Window owner,string title,string message)
        {
            var body = new TextBox { Text=message, IsReadOnly=true, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, TextWrapping=TextWrapping.Wrap, BorderThickness=new Thickness(0), Padding=new Thickness(22), Background=(Brush)owner.FindResource("Paper"), Foreground=owner.Foreground, FontSize=14,FontFamily=owner.FontFamily };
            var dialog = new Window { Owner=owner,Title=title,Width=Math.Min(owner.ActualWidth,610),Height=Math.Min(owner.ActualHeight,440),FontSize=14,FontFamily=owner.FontFamily,Background=(Brush)owner.FindResource("Paper"),Content=body,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false };
            dialog.Resources.MergedDictionaries.Add(owner.Resources);
            dialog.PreviewKeyDown += (s, e) => { if(e.Key==System.Windows.Input.Key.Escape) { dialog.Close(); e.Handled=true; } };
            dialog.ShowDialog();
        }
        // Native Explorer folder picker, also available on Windows without a .NET SDK.
        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] class Picker {}
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("D57C7288-D4AD-4768-BE02-9D969532D960")]
        interface IDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(); void SetFileTypeIndex(); void GetFileTypeIndex(); void Advise(); void Unadvise();
            void SetOptions(uint flags); void GetOptions(out uint flags);
            void SetDefaultFolder(); void SetFolder(); void GetFolder(); void GetCurrentSelection(); void SetFileName(); void GetFileName();
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel(); void SetFileNameLabel();
            void GetResult(out IItem item);
        }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
        interface IItem
        {
            void BindToHandler(); void GetParent();
            void GetDisplayName(uint flags, out IntPtr displayName);
        }
        public static string Folder(Window owner,string title)
        {
            var picker = (IDialog)new Picker();
            IItem item=null;
            IntPtr result=IntPtr.Zero;
            try {
                picker.GetOptions(out uint flags);
                picker.SetOptions(flags | 0x20u | 0x40u | 0x800u | 0x2000000u);
                picker.SetTitle(title);
                int status=picker.Show(new WindowInteropHelper(owner).Handle);
                if(status==unchecked((int)0x800704C7)) return null;
                Marshal.ThrowExceptionForHR(status);
                picker.GetResult(out item);
                item.GetDisplayName(0x80058000u,out result);
                return Marshal.PtrToStringUni(result);
            } finally {
                if(result!=IntPtr.Zero) Marshal.FreeCoTaskMem(result);
                if(item!=null) Marshal.ReleaseComObject(item);
                Marshal.ReleaseComObject(picker);
            }
        }
    }
}

