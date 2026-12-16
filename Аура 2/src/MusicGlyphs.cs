using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Aura;

internal sealed partial class Island
{
    private static Geometry? InterfaceGlyph(string name) => name switch
    {
        "aura" => Geometry.Parse("M12,2.8 Q13.8,9.9 21.2,12 Q13.8,14.1 12,21.2 Q10.1,14.1 2.8,12 Q10.1,9.9 12,2.8 Z M18.5,3.5 V7 M16.75,5.25 H20.25"),
        "home" => Geometry.Parse("M3.5,10.5 L12,3.5 L20.5,10.5 M5.5,9.2 V18.5 Q5.5,20 7,20 H9.5 V14.5 H14.5 V20 H17 Q18.5,20 18.5,18.5 V9.2"),
        "timer" => Geometry.Parse("M12,6 A7,7 0 1 0 12.01,6 M10,3 H14 M12,6 V3 M17,8 L19,6 M12,9.5 V13 L14.5,14.5"),
        "focus" => Geometry.Parse("M20.5,15 A8.5,8.5 0 0 1 9,3.5 A8.7,8.7 0 1 0 20.5,15 Z M17,3 V9 M14,6 H20"),
        "report" => Geometry.Parse("M4.5,19.5 H19.5 M6.5,16 V12 M12,16 V8 M17.5,16 V4.5"),
        "system" => Geometry.Parse("M6,5 H18 Q20,5 20,7 V15 Q20,17 18,17 H6 Q4,17 4,15 V7 Q4,5 6,5 Z M8,20 H16 M12,17 V20 M6.5,11 H9 L11,8.5 L13.5,13.5 L15,11 H17.5"),
        "apps" => Geometry.Parse("M5,4 H9 Q10,4 10,5 V9 Q10,10 9,10 H5 Q4,10 4,9 V5 Q4,4 5,4 Z M15,4 H19 Q20,4 20,5 V9 Q20,10 19,10 H15 Q14,10 14,9 V5 Q14,4 15,4 Z M5,14 H9 Q10,14 10,15 V19 Q10,20 9,20 H5 Q4,20 4,19 V15 Q4,14 5,14 Z M14,17 H20 M17,14 V20"),
        "notes" => Geometry.Parse("M7,3.5 H14 L19,8.5 V19 Q19,20.5 17.5,20.5 H7 Q5,20.5 5,18.5 V5.5 Q5,3.5 7,3.5 Z M14,4 V9 H18.5 M8.5,12 H15.5 M8.5,16 H15.5"),
        "settings" => Geometry.Parse("M4.5,6 H8 M12,6 H19.5 M10,4 V8 M4.5,12 H13 M17,12 H19.5 M15,10 V14 M4.5,18 H7 M11,18 H19.5 M9,16 V20"),
        "camera" => Geometry.Parse("M5,7.5 H8 L9.5,5 H14.5 L16,7.5 H19 Q20.5,7.5 20.5,9 V17.5 Q20.5,19 19,19 H5 Q3.5,19 3.5,17.5 V9 Q3.5,7.5 5,7.5 Z M12,10 A3.25,3.25 0 1 0 12.01,10"),
        "weather" => Geometry.Parse("M7,18.5 A3.5,3.5 0 1 1 7.5,11.5 A5.2,5.2 0 0 1 17.5,12.6 A3,3 0 0 1 18,18.5 Z M15,5.5 V3.5 M19,7.5 L20.5,6 M21,11 H22.5"),
        "folder" => Geometry.Parse("M3.5,18 V7 Q3.5,5.5 5,5.5 H9 L11,8 H19 Q20.5,8 20.5,9.5 V18 Q20.5,19.5 19,19.5 H5 Q3.5,19.5 3.5,18 Z"),
        "mic" => Geometry.Parse("M12,14 A2.5,2.5 0 0 0 14.5,11.5 V6.5 A2.5,2.5 0 0 0 9.5,6.5 V11.5 A2.5,2.5 0 0 0 12,14 Z M6.5,11.5 A5.5,5.5 0 0 0 17.5,11.5 M12,17 V20 M8.5,20 H15.5"),
        "collapse" => Geometry.Parse("M6,14.5 L12,8.5 L18,14.5"),
        "volume-down" => Geometry.Parse("M4,9 H7 L11,5 V19 L7,15 H4 Z M14,12 H21"),
        "volume-up" => Geometry.Parse("M4,9 H7 L11,5 V19 L7,15 H4 Z M14,12 H21 M17.5,8.5 V15.5"),
        "shuffle" => Geometry.Parse("M4,6 H6 C11,6 13,18 18,18 H21 M18,15 L21,18 L18,21 M4,18 H6 C11,18 13,6 18,6 H21 M18,3 L21,6 L18,9"),
        "heart" or "heart-filled" => Geometry.Parse("M12,20 C10,18 3.5,14.5 3.5,9.3 C3.5,4.9 8.8,3.4 12,7 C15.2,3.4 20.5,4.9 20.5,9.3 C20.5,14.5 14,18 12,20 Z"),
        "favorites" => Geometry.Parse("M5,6 H19 M5,11 H19 M5,16 H12 M16,16 L20,18.5 L16,21 Z"),
        "repeat" => Geometry.Parse("M4,10 V8 Q4,6 6,6 H20 M17,3 L20,6 L17,9 M20,14 V16 Q20,18 18,18 H4 M7,15 L4,18 L7,21"),
        "repeat-one" => Geometry.Parse("M4,10 V8 Q4,6 6,6 H20 M17,3 L20,6 L17,9 M20,14 V16 Q20,18 18,18 H4 M7,15 L4,18 L7,21 M11,11 L13,10 V15"),
        "previous" => Geometry.Parse("M6,6 V18 M18,6 L9,12 L18,18 Z"),
        "next" => Geometry.Parse("M18,6 V18 M6,6 L15,12 L6,18 Z"),
        "play" => Geometry.Parse("M8,5 L19,12 L8,19 Z"),
        "pause" => Geometry.Parse("M9,6 V18 M15,6 V18"),
        _ => null
    };

    private DrawingImage DrawInterfaceGlyph(string asset, Geometry glyph, bool onAccent)
    {
        if(!onAccent && ColorSymbol(asset) is {} symbol)return symbol;
        Brush brush = onAccent ? Paint("#1A1820") : Spectrum(asset switch{
            "heart" or "heart-filled"=>1,"next" or "previous"=>2,"mic" or "play"=>3,"repeat" or "shuffle"=>4,_=>0});
        var pen = new Pen(brush, asset == "pause" ? 2.8 : 1.65)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null,
            new RectangleGeometry(new Rect(0, 0, 24, 24))));
        drawing.Children.Add(new GeometryDrawing(asset is "play" or "heart-filled" ? brush : null, pen, glyph));
        return new DrawingImage(drawing);
    }

    static LinearGradientBrush Spectrum(int i){
        var (a,b)=(i%6) switch{
          1=>("#FFDD86","#FF608E"),2=>("#7AFFF0","#5599FF"),3=>("#DEFF84","#35D9AD"),
          4=>("#FFAEF2","#9682FF"),5=>("#FFF092","#FF832E"),_=>("#A1EBFF","#A991FF")};
        return new LinearGradientBrush(Paint(a).Color,Paint(b).Color,65);
    }
    static DrawingImage? ColorSymbol(string key){
        var g=new DrawingGroup();
        using(var d=g.Open()){
          void Fill(Brush b,string path)=>d.DrawGeometry(b,null,Geometry.Parse(path));
          void Box(Brush b,double x,double y,double w,double h,double r)=>d.DrawRoundedRectangle(b,null,new Rect(x,y,w,h),r,r);
          void Dot(Brush b,double x,double y,double r)=>d.DrawEllipse(b,null,new Point(x,y),r,r);
          var white=Brushes.White;var dark=Paint("#2A3158");
          Box(Brushes.Transparent,0,0,24,24,0);
          switch(key){
           case "home":
            Box(Spectrum(2),4,9,16,13,3);Box(white,10,14,5,8,1);
            Fill(Spectrum(1),"M1,10 L11,1 Q12,0 13,1 L23,10 L21,13 L12,6 L3,13Z");break;
           case "timer":
            Box(Spectrum(5),9,0,6,5,2);Dot(Spectrum(1),12,13,10);Dot(dark,12,13,7);
            Fill(white,"M11,8 H13 V12 L17,14 L16,16 L11,14Z");break;
           case "focus":
            Fill(Spectrum(4),"M12,2 A10,10 0 1 0 22,14 Q10,16 12,2Z");
            Fill(Spectrum(5),"M18,1 L19.5,5.5 L24,7 L19.5,8.5 L18,13 L16.5,8.5 L12,7 L16.5,5.5Z");break;
           case "report":
            Box(Spectrum(3),1,12,6,10,2);Box(Spectrum(5),9,6,6,16,2);Box(Spectrum(1),17,2,6,20,2);break;
           case "apps":
            for(int j=0;j<4;j++)Box(Spectrum(j+1),1+j%2*12,1+j/2*12,10,10,3);break;
           case "notes":
            Box(Spectrum(5),3,2,18,21,4);Box(white,3,5,18,15,3);
            Box(dark,6,9,12,2,1);Box(dark,6,13,8,2,1);Box(Spectrum(1),7,0,10,5,2);break;
           case "settings":
            for(int j=0;j<3;j++){Box(white,2,4+j*7,20,2,1);Dot(Spectrum(j+1),j==1?16:8,5+j*7,4);}break;
           case "camera":
            Box(Spectrum(1),7,2,10,7,2);Box(Spectrum(4),1,6,22,15,4);Dot(dark,12,13,6);Dot(Spectrum(2),12,13,4);Dot(white,11,12,1.5);break;
           case "system":
            Box(Spectrum(2),1,2,22,16,3);Box(dark,3,4,18,12,2);Box(white,7,20,10,2,1);
            Fill(Spectrum(3),"M4,10 H8 L11,5 L14,12 L16,9 H20 V11 H17 L14,15 L11,9 L9,12 H4Z");break;
           case "weather":
            Dot(Spectrum(5),16,8,7);Dot(white,9,14,6);Box(Spectrum(2),1,12,22,9,5);break;
           default:return null;
          }
        }
        g.Freeze();return new DrawingImage(g);
    }

    private void SetMusicGlyph(Button button, string name)
    {
        var icon = ThemedIcon(name);
        if (button.Content is Image current) current.Source = icon;
        else button.Content = AssetIcon(name);
    }
}
