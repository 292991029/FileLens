using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace FileLens
{
    // Measure only visible cells. Preserve extensions and trailing sequence
    // numbers without cutting a UTF-16 surrogate pair or combining accent.
    internal sealed class MiddleName:IMultiValueConverter
    {
        public object Convert(object[] values,Type target,object parameter,CultureInfo culture)
        {
            if(!(values[0] is string name))return "";
            if(!(values[1] is double width) || double.IsNaN(width) || double.IsInfinity(width) || width<8 || name.Length<6)return name;
            if(!(values[2] is FontFamily family) || !(values[3] is FontWeight weight) || !(values[4] is double size))return name;
            var face=new Typeface(family,FontStyles.Normal,weight,FontStretches.Normal);
            bool Fits(string value) {
                var span=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,face,size,Brushes.Black,null,
                    TextFormattingMode.Display,1.0);
                return span.WidthIncludingTrailingWhitespace<=width-5;
            }
            if(Fits(name))return name;
            var indices=StringInfo.ParseCombiningCharacters(name);
            string best="…";
            int low=2,high=indices.Length-1;
            while(low<=high) {
                int n=(low+high)/2;
                int suffix=Math.Min(13,Math.Max(1,n/2));
                string shorter=name.Substring(0,indices[n-suffix])+"…"+name.Substring(indices[indices.Length-suffix]);
                if(Fits(shorter)){best=shorter;low=n+1;}
                else high=n-1;
            }
            return best;
        }
        public object[] ConvertBack(object value,Type[] t,object parameter,CultureInfo culture)=>throw new NotSupportedException();
    }
}
