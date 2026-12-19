using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class IconBuilder
{
    static DrawingContext c;
    static Color Col(string hex)=>(Color)ColorConverter.ConvertFromString("#"+hex);
    static SolidColorBrush B(string hex)=>new SolidColorBrush(Col(hex));
    static LinearGradientBrush G(string colors,double angle=90) {
        var g=new LinearGradientBrush{StartPoint=new Point(.5-.5*Math.Cos(angle*Math.PI/180),.5-.5*Math.Sin(angle*Math.PI/180)),EndPoint=new Point(.5+.5*Math.Cos(angle*Math.PI/180),.5+.5*Math.Sin(angle*Math.PI/180))};
        var stops=colors.Split(' ');
        for(int i=0;i<stops.Length;i++)g.GradientStops.Add(new GradientStop(Col(stops[i]),(double)i/(stops.Length-1)));
        return g;
    }
    static Pen P(string color,double w=1)=>new Pen(B(color),w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
    static void Path(string data,Brush fill,Pen stroke=null)=>c.DrawGeometry(fill,stroke,Geometry.Parse(data));
    static void Box(double x,double y,double w,double h,double r,Brush color,Pen pen=null)=>c.DrawRoundedRectangle(color,pen,new Rect(x,y,w,h),r,r);
    static void Circle(double x,double y,double size,Brush color,Pen pen=null)=>c.DrawEllipse(color,pen,new Point(x,y),size,size);
    static readonly bool LensMode=true;
    static void Icon() {
        Box(2,2,60,60,15,LensMode?G("648AFF 3356E9 213EB7",70):G("FF9C51 FA5928 CE3318",67));
        if(LensMode) {
            Path("M11,23 V20 Q11,16 15,16 H24 L29,21 H45 Q49,21 49,25 V41 Q49,45 45,45 H15 Q11,45 11,41Z",B("FFFFFF"));
            Circle(39,36,13,B("253DAF"));Circle(39,36,8,G("FFFFFF B8E0FF"));
            Path("M47,45 L54,52",null,P("FFFFFF",5));
        } else {
            c.PushTransform(new RotateTransform(-12,32,30));Box(13,15,36,28,5,B("BCFFE5C6"));c.Pop();
            Box(10,23,44,27,6,B("FFFFFF"));
            Path("M23,31 L29,36.5 23,42 M34,31 L40,36.5 34,42",null,P("EA481D",4));
        }
    }
    static byte[] Render(int w,int h,double factor,Action draw){
        var art=new DrawingVisual();
        using(c=art.RenderOpen()){c.PushTransform(new ScaleTransform(factor,factor));draw();c.Pop();}
        var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(art);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var stream=new MemoryStream()){png.Save(stream);return stream.ToArray();}
    }
    [STAThread] static void Main() {
        var sizes=new []{16,20,24,32,40,48,64,128,256};
        var data=new List<byte[]>();
        foreach(int s in sizes) data.Add(Render(s,s,s/64d,Icon));
        using(var output=new BinaryWriter(File.Create(@"work\app.ico"))) {
            output.Write((ushort)0);output.Write((ushort)1);output.Write((ushort)sizes.Length);
            int pos=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){
                output.Write((byte)sizes[i]);output.Write((byte)sizes[i]);output.Write((ushort)0);
                output.Write((ushort)1);output.Write((ushort)32);output.Write(data[i].Length);output.Write(pos);pos+=data[i].Length;
            }
            foreach(var image in data)output.Write(image);
        }
    }
}
