using System;
using System.Windows;
using System.Windows.Media;

namespace Glide
{
    // Vector artwork for the overview. All coordinates use device-independent units.
    internal sealed class Layers : FrameworkElement
    {
        static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        static Brush Ink(string hex) { return new SolidColorBrush(C(hex)); }
        static GradientBrush Fade(string from, string to, double angle)
        {
            return new LinearGradientBrush(C(from), C(to), angle);
        }

        static void Glow(DrawingContext dc, double x, double y, double w, double h, string hex)
        {
            Color start = C(hex);
            var brush = new RadialGradientBrush(start, Color.FromArgb(0, start.R, start.G, start.B));
            dc.DrawEllipse(brush, null, new Point(x, y), w, h);
        }

        const string Diamond = "M 0,-51 Q 5,-51 11,-48 L 98,-6 Q 110,0 98,6 L 11,48 Q 0,53 -11,48 L -98,6 Q -110,0 -98,-6 L -11,-48 Q -5,-51 0,-51 Z";
        static Geometry Shape(string path) { return Geometry.Parse(path); }

        static void Layer(DrawingContext dc, double y, int index)
        {
            dc.PushTransform(new TranslateTransform(0, y));
            bool top = index == 0;
            Brush edge = top ? Fade("#8EFFE3", "#32DFAF", 35) : Fade("#378F8E","#2FC9AE", 15);
            var side = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            side.GradientStops.Add(new GradientStop(C("#23796F"), 0));
            side.GradientStops.Add(new GradientStop(C("#123D42"), .08));
            side.GradientStops.Add(new GradientStop(C("#135351"), .46));
            side.GradientStops.Add(new GradientStop(C("#279589"), .5));
            side.GradientStops.Add(new GradientStop(C("#15695E"), .54));
            side.GradientStops.Add(new GradientStop(C("#104244"), .94));
            side.GradientStops.Add(new GradientStop(C("#47BCA5"), 1));
            dc.DrawGeometry(side, new Pen(edge,.75), Shape("M -104,0 L -104,10 Q -104,13 -98,16 L -11,58 Q 0,63 11,58 L 98,16 Q 104,13 104,10 L 104,0 Z"));
            var face = new LinearGradientBrush { StartPoint = new Point(0.1, 0), EndPoint = new Point(.85, .96) };
            face.GradientStops.Add(new GradientStop(C(top ? "#50D9B3" : "#135659"), 0));
            face.GradientStops.Add(new GradientStop(C(top ? "#208F7F" : "#09272E"), .54));
            face.GradientStops.Add(new GradientStop(C(top ? "#0C524F" : "#145C56"), 1));
            dc.DrawGeometry(face, new Pen(edge, top ? 1.7 : 1), Shape(Diamond));
            dc.PushTransform(new ScaleTransform(.9, .88));
            dc.DrawGeometry(null, new Pen(Ink(top ? "#639AFEE2" : "#5734F2C2"), .85), Shape(Diamond));
            dc.Pop();
            if (top)
            {
                Glow(dc, 0, 0, 79, 45, "#9938F5A4");
                dc.PushTransform(new MatrixTransform(1, .49, -1, .49, 0, 0));
                var bolt = Shape("M 2,-40 L -23,5 Q -25,9 -21,9 L -2,9 L -7,39 Q -7,43 -4,39 L 24,-6 Q 26,-9 22,-9 L 3,-9 L 6,-39 Q 6,-44 2,-40 Z");
                dc.DrawGeometry(Fade("#F3FFF0","#87FFCD",85), null, bolt);
                dc.Pop();
            }
            else
            {
                Glow(dc, 0, 36, 82, 16, "#5521ECBB");
                for (int i=0; i<3; i++)
                    dc.DrawEllipse(Ink("#8DFFCE"), null, new Point(74 + i * 6, 20 - i * 2.9), 1.55, 1.8);
            }
            dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.PushClip(new RectangleGeometry(new Rect(0,0,w,h)));
            dc.PushTransform(new TranslateTransform(w - 194, h * .5));
            Glow(dc, 3, 0, 262, 197, "#4121CFAC");
            var dots = Ink("#3923BAAA");
            for (int i=-11; i<10; i++)
                for (int j=-7; j<8; j++)
                    dc.DrawEllipse(dots, null, new Point(i*23+(j%2)*11.5,j*14), .85,.85);
            // Isometric traces radiating from the bottom layer.
            string[] traces = { "M -85,-22 L -148,-53 L -184,-53 L -265,-93",
                "M -78,13 L -172,-33 L -238,-33 L -310,-68",
                "M -93,18 L -169,56 L -222,56 L -321,105",
                "M -74,40 L -190,98 L -247,98 L -314,131",
                "M 86,-11 L 177,-56 L 235,-56",
                "M 95,30 L 150,57 L 176,57 L 265,101",
                "M 65,47 L 190,109 L 297,109",
                "M 74,-34 L 147,-70 L 147,-81 L 218,-116",
                "M 0,53 L -133,119 L -217,119" };
            for (int i = 0; i < traces.Length; i++)
            {
                var stroke = Fade("#001DB593", "#9148DDB6", i < 4 || i == 8 ? 0 : 180);
                dc.DrawGeometry(null, new Pen(stroke, 1), Shape(traces[i]));
            }
            double[] nodes = { -148,-53, -180,56, 147,-70, 150,57, -146,-20, -138,72, 131,-33 };
            for (int i=0; i<nodes.Length; i+=2)
            {
                Glow(dc,nodes[i],nodes[i+1],9,9,"#7F45E3BE");
                dc.DrawEllipse(Ink("#76F4CC"), null, new Point(nodes[i],nodes[i+1]), 2,2);
            }
            dc.PushTransform(new ScaleTransform(1.04,.98));
            Glow(dc,0,45,138,63,"#B507121C");
            dc.PushOpacity(.78);
            Layer(dc,29,2);
            dc.Pop();
            Layer(dc,-2,1);
            Layer(dc,-34,0);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }

    internal sealed class Dial : FrameworkElement
    {
        double percent;
        readonly Pen track = new Pen(new SolidColorBrush(Color.FromRgb(45,55,67)), 5) { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round };
        readonly Pen value;
        public Dial(Brush brush)
        {
            Width = Height = 62;
            value = new Pen(brush,5) { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round };
        }
        public void Set(double n) { percent = Double.IsNaN(n) ? 0 : Math.Max(0,Math.Min(100,n)); InvalidateVisual(); }
        Point PointAt(double angle)
        {
            double theta = Math.PI * angle / 180;
            return new Point(31 + 26 * Math.Cos(theta), 33 + 26 * Math.Sin(theta));
        }
        void Arc(DrawingContext dc, Pen pen, double length)
        {
            var arc = new StreamGeometry();
            using (var ctx = arc.Open())
            {
                ctx.BeginFigure(PointAt(135), false, false);
                ctx.ArcTo(PointAt(135 + length), new Size(26,26),0,length>180,SweepDirection.Clockwise,true,false);
            }
            dc.DrawGeometry(null, pen, arc);
        }
        protected override void OnRender(DrawingContext dc)
        {
            Arc(dc, track, 270);
            if (percent > 0) Arc(dc, value, percent * 2.7);
        }
    }
}
