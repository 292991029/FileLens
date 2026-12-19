using System;
using System.Windows;
using System.Windows.Media;

namespace FileLens
{
    internal sealed class Artwork
    {
        readonly DrawingContext c;
        Artwork(DrawingContext canvas){c=canvas;}
        public static DrawingImage Picture()
        {
            var group=new DrawingGroup();
            using(var canvas=group.Open()){
                canvas.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,480,380));
                new Artwork(canvas).Draw();
            }
            var image=new DrawingImage(group);
            image.Freeze();
            return image;
        }
        static Color Col(string hex)=>(Color)ColorConverter.ConvertFromString("#"+hex);
        static SolidColorBrush B(string hex)=>new SolidColorBrush(Col(hex));
        static LinearGradientBrush G(string colors,double angle=90) {
            var g=new LinearGradientBrush{StartPoint=new Point(.5-.5*Math.Cos(angle*Math.PI/180),.5-.5*Math.Sin(angle*Math.PI/180)),EndPoint=new Point(.5+.5*Math.Cos(angle*Math.PI/180),.5+.5*Math.Sin(angle*Math.PI/180))};
            var stops=colors.Split(' ');
            for(int i=0;i<stops.Length;i++)g.GradientStops.Add(new GradientStop(Col(stops[i]),(double)i/(stops.Length-1)));
            return g;
        }
        static Pen P(string color,double w=1)=>new Pen(B(color),w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        void Path(string data,Brush fill,Pen stroke=null)=>c.DrawGeometry(fill,stroke,Geometry.Parse(data));
        void Box(double x,double y,double w,double h,double r,Brush color,Pen pen=null)=>c.DrawRoundedRectangle(color,pen,new Rect(x,y,w,h),r,r);
        void Circle(double x,double y,double size,Brush color,Pen pen=null)=>c.DrawEllipse(color,pen,new Point(x,y),size,size);
        void Glow(double x,double y,double w,double h,string color){
            var brush=new RadialGradientBrush(Col(color),Col("00000000"));
            c.DrawEllipse(brush,null,new Point(x,y),w,h);
        }
        void Shadow(double x,double y,double w,double h,double radius=16) {
            for(int i=0;i<=12;i++)Box(x-i,y-i,w+i*2,h+i*2,radius+i,B("06112551"));
        }
        void Draw()
        {
            Glow(244,335,208,27,"50244393");
            c.PushTransform(new MatrixTransform(1,-.12,0,1,4,29));
            Path("M68,123 Q68,102 89,102 H157 Q168,102 178,114 L192,128 H353 Q374,128 374,149 V303 Q374,321 355,321 H90 Q68,321 68,301 Z",G("253ACC 4269FF 1835A9",50),P("532B48D9",3));
            Path("M70,121 Q70,102 89,102 H157 Q168,102 178,114 L192,128 H353 Q374,128 374,149",null,P("8CAEFF",3));
            c.PushTransform(new RotateTransform(-9,210,210));
            Shadow(112,77,182,179);
            Box(112,73,182,179,14,G("FAFBFF D4DDFF"),P("FFFFFF",2));
            Box(127,91,94,8,4,B("D1DAFB"));
            Box(127,109,76,8,4,B("DCE4FF"));
            c.Pop();
            c.PushTransform(new RotateTransform(12,252,187));
            Shadow(169,61,162,208);
            Box(169,56,162,208,15,G("FFFFFF E8F1FF B0CBFF",64),P("FFFFFF",2));
            Box(185,73,130,92,9,G("5E8BFF B8E6FF",75));
            Circle(280,96,11,B("FFFFFF"));
            Path("M185,138 L217,107 Q220,104 224,107 L260,137 288,118 315,141 V159 Q315,165 308,165 H194 Q185,165 185,159Z",G("5076DE 2B4ED4"));
            Path("M185,141 Q227,118 267,141 T315,140 V159 Q315,165 308,165 H194 Q185,165 185,159Z",G("354BC3 2D4196"));
            c.Pop();
            Path("M76,184 Q78,164 99,164 H353 Q374,164 374,184 V300 Q374,321 354,321 H95 Q76,321 76,302Z",G("D281B4FF 3156F3 1733C4",72),P("1B3CE5",3));
            Path("M78,185 Q78,165 99,165 H353 Q371,165 373,183",null,P("D6EAFF",3.5));
            Path("M77,192 V298 Q77,319 96,319 H350",null,P("6BA9FF",2));
            Box(101,193,68,9,4.5,B("D9F7FFFF"));Box(101,210,45,6,3,B("8DDDF3FF"));
            c.Pop();
            c.PushTransform(new RotateTransform(-6,324,220));
            Glow(325,240,103,105,"8F061982");
            Path("M371,269 L418,318",null,P("41202E61",28));
            Path("M372,263 L418,312",null,P("1B2B52",26));
            Path("M372,261 L418,310",null,new Pen(G("8092C6 25376C 19233B",140),24){EndLineCap=PenLineCap.Round});
            Path("M379,257 L423,304",null,P("8596B3",3));
            Circle(321,212,78,G("F8FDFF B2BFD9 FEFFFF 6278AA",47),P("A61E326F",2));
            Circle(321,209,76,G("FFFFFF FFFFFF B7CDFE FFFFFF",65));
            Circle(321,209,66,G("172FAD 7B94D6",42));
            Circle(321,209,62,G("A2CEFF 5688FF 2149D0",53));
            Path("M267,192 A57,57 0 0 1 319,153",null,P("A9FFFFFF",4));
            Path("M286,171 Q321,148 356,174 L303,240 Q274,235 268,209 Z",B("1BFFFFFF"));
            Path("M293,211 L314,232 351,190",null,P("34293792",16));
            Path("M293,208 L314,229 351,187",null,P("FFFFFF",14));
            c.Pop();
        }
    }
}
