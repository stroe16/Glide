using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Glide
{
    internal sealed partial class Dashboard : Window
    {
        const string Base = "#0D1118", Sidebar = "#11161F", Card = "#161D27", Line = "#26303C",
            White = "#F3F6FB", Mint = "#5EF2BE", Sub = "#A5B1C2", Soft = "#8492A7", Blue = "#78B8FF",
            Lavender = "#B39AFF", Amber = "#F6C57C", Clear = "#00000000";
        static readonly Dictionary<string,Brush> BrushesByColor = new Dictionary<string,Brush>();
        static readonly Dictionary<string,ControlTemplate> Templates = new Dictionary<string,ControlTemplate>();
        static Brush B(string hex)
        {
            Brush brush;
            if (BrushesByColor.TryGetValue(hex, out brush)) return brush;
            brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return BrushesByColor[hex] = brush;
        }

        static T Gap<T>(T element, double left = 0, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement
        {
            element.Margin = new Thickness(left,top,right,bottom);
            return element;
        }
        static TextBlock Text(string text, double size = 14, string color = White, bool bold = false)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = B(color), VerticalAlignment = VerticalAlignment.Center,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
        }
        static TextBlock Body(string text, string color = Sub, double size = 13)
        {
            var t = Text(text, size, color);
            t.TextWrapping = TextWrapping.Wrap;
            t.LineHeight = size * 1.48;
            t.TextTrimming = TextTrimming.None;
            return t;
        }
        static StackPanel Stack(params UIElement[] components)
        {
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var e in components) if (e != null) p.Children.Add(e);
            return p;
        }
        static StackPanel Row(params UIElement[] components)
        {
            var stack = Stack(components);
            stack.Orientation = Orientation.Horizontal;
            return stack;
        }
        static Grid Split(UIElement first, UIElement second, bool leftFixed = false, double gap = 12)
        {
            var panel = new Grid();
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = leftFixed ? GridLength.Auto : new GridLength(1,GridUnitType.Star) });
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = !leftFixed ? GridLength.Auto : new GridLength(1,GridUnitType.Star) });
            Grid.SetColumn(second, 2);
            panel.Children.Add(first); panel.Children.Add(second);
            return panel;
        }
        static Border Box(UIElement child, string fill = Card, double radius = 14, string stroke = Line, double x = 0, double y = 0)
        {
            return new Border { Child = child, Background = B(fill), BorderBrush = B(stroke), BorderThickness = new Thickness(stroke == Clear ? 0 : 1),
                CornerRadius = new CornerRadius(radius), Padding = new Thickness(x,y,x,y) };
        }
        static Border Rule() { return new Border { Height = 1, Background = B(Line) }; }

        // All symbols share a 24-unit view box and round strokes.
        static readonly Dictionary<string,string> Paths = new Dictionary<string,string> {
            {"grid","M4,3H8 Q9,3 9,4V9Q9,10 8,10H4Q3,10 3,9V4Q3,3 4,3Z M15,3H20Q21,3 21,4V6Q21,7 20,7H15Q14,7 14,6V4Q14,3 15,3Z M4,15H8Q9,15 9,16V20Q9,21 8,21H4Q3,21 3,20V16Q3,15 4,15Z M15,12H20Q21,12 21,13V20Q21,21 20,21H15Q14,21 14,20V13Q14,12 15,12Z"},
            {"tune","M3,7H6 M12,7H21 M3,17H12 M18,17H21 M12,7 A3,3 0 1 1 6,7 A3,3 0 1 1 12,7 M18,17 A3,3 0 1 1 12,17 A3,3 0 1 1 18,17"},
            {"pulse","M2,12H7L10,3L14,21L17,12H22"},
            {"speed","M3,18A10,10 0 1 1 21,18H3Z M12,14L17,8 M4,12H6 M12,4V6 M18,12H20"},
            {"find","M17,10A7,7 0 1 1 3,10A7,7 0 1 1 17,10 M15,15L21,21"},
            {"back","M15,5L8,12L15,19"},
            {"next","M9,5L16,12L9,19"},
            {"history","M3,10A9,9 0 1 1 5,18 M3,4V10H9 M12,7V12L16,14"},
            {"cycle","M3,10A9,9 0 0 1 19,6L21,9 M21,3V9H15 M21,14A9,9 0 0 1 5,18L3,15 M3,21V15H9"},
            {"monitor","M4,4H20Q22,4 22,6V16Q22,18 20,18H4Q2,18 2,16V6Q2,4 4,4Z M12,18V21 M8,21H16"},
            {"bolt","M14,2L4,14H11L10,22L20,10H13Z"},
            {"spark","M11,3L13.5,10L20,12L13.5,14L11,21L8.5,14L2,12L8.5,10Z M20,2V7 M17.5,4.5H22.5"},
            {"arrow","M4,12H20 M14,6L20,12L14,18"},
            {"down","M5,9L12,16L19,9"},
            {"up","M5,15L12,8L19,15"},
            {"network","M3,9Q12,1 21,9 M6,13Q12,7 18,13 M9,17Q12,14 15,17 M12,20L12,20.2"},
            {"mouse","M5,9A7,7 0 0 1 19,9V15A7,7 0 0 1 5,15Z M12,6V10"},
            {"ok","M4,12L9,17L20,6"},
            {"shield","M12,2Q17,5 21,5V11Q21,18 12,22Q3,18 3,11V5Q7,5 12,2Z M8,12L11,15L16,9"},
            {"cpu","M5,5H19V19H5Z M9,9H15V15H9Z M9,2V5 M15,2V5 M9,19V22 M15,19V22 M2,9H5 M2,15H5 M19,9H22 M19,15H22"},
            {"memory","M2,6H22V16H2Z M6,10V12 M10,10V12 M14,10V12 M18,10V12 M5,16V19 M10,16V19 M14,16V19 M19,16V19"},
            {"disk","M2,14L6,5H18L22,14V18Q22,20 20,20H4Q2,20 2,18Z M2,14H22 M6,17H6.5 M10,17H10.5"},
            {"windows","M2,6Q2,4 4,4H20Q22,4 22,6V18Q22,20 20,20H4Q2,20 2,18Z M2,9H22 M6,6.6H6.2 M9,6.6H9.2"},
            {"launch","M3,21L7,17 M10,18L11,21L15,17V14 M6,14L3,13L7,9H10 M6,14L10,18L17,11Q21,7 21,3Q17,3 13,7Z M15.5,8.5L15.6,8.5"},
            {"trash","M3,6H21 M9,6V3H15V6 M5,6L6,21H18L19,6 M10,10V17 M14,10V17"},
            {"clock","M21,12A9,9 0 1 1 3,12A9,9 0 1 1 21,12 M12,6V12L16,14"},
            {"undo","M3,10L9,4 M3,10L9,16 M4,10H14Q21,10 21,17V19"},
            {"close","M5,5L19,19M5,19L19,5"},
            {"maximize","M5,5H19V19H5Z"},
            {"restore","M4,8H16V20H4Z M8,8V4H20V16H16"},
            {"minimize","M5,12H19"},
            {"info","M21,12A9,9 0 1 1 3,12A9,9 0 1 1 21,12 M12,11V16 M12,7.5V8"},
            {"care","M12,2V5 M12,19V22 M2,12H5 M19,12H22 M5,5L7,7 M17,17L19,19 M5,19L7,17 M17,7L19,5 M16,12A4,4 0 1 1 8,12A4,4 0 1 1 16,12"}
        };
        new static Viewbox Icon(string id, string color = Sub, double size = 20)
        {
            var surface = new Canvas { Width = 24, Height = 24 };
            surface.Children.Add(new Path { Data=Geometry.Parse(Paths[id]), Stroke=B(color), StrokeThickness = size >= 20 ? 1.8 : 2,
                StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round, StrokeLineJoin=PenLineJoin.Round });
            return new Viewbox { Child=surface, Width=size, Height=size, VerticalAlignment=VerticalAlignment.Center };
        }

        static Border Tile(string icon, string color)
        {
            var tile = Box(Icon(icon,color,19), "#16" + color.Substring(1),10,Clear);
            tile.VerticalAlignment = VerticalAlignment.Center;
            tile.Width = tile.Height = 36;
            return tile;
        }

        static ControlTemplate ButtonStyle(string hover, int radius)
        {
            string key = hover + radius;
            if (!Templates.ContainsKey(key))
            {
                string markup = @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
                  <Border x:Name='surface' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                    BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='" + radius + @"' Padding='{TemplateBinding Padding}'>
                    <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='surface' Property='Background' Value='" + hover + @"'/></Trigger>
                    <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='surface' Property='BorderBrush' Value='#8FEBC9'/></Trigger>
                    <Trigger Property='IsPressed' Value='True'><Setter TargetName='surface' Property='Opacity' Value='.75'/></Trigger>
                    <Trigger Property='IsEnabled' Value='False'><Setter TargetName='surface' Property='Opacity' Value='.46'/></Trigger>
                  </ControlTemplate.Triggers></ControlTemplate>";
                Templates[key] = (ControlTemplate)XamlReader.Parse(markup);
            }
            return Templates[key];
        }

        static Style ScrollStyle()
        {
            return (Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
                <Setter Property='Width' Value='13'/>
                <Setter Property='Template'>
                 <Setter.Value>
                  <ControlTemplate TargetType='ScrollBar'>
                   <Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical' Margin='0,5,4,8'>
                    <Track.DecreaseRepeatButton>
                     <RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0'/>
                    </Track.DecreaseRepeatButton>
                    <Track.Thumb>
                     <Thumb>
                      <Thumb.Template>
                       <ControlTemplate TargetType='Thumb'>
                        <Border Margin='1' Background='#435364' CornerRadius='4'/>
                       </ControlTemplate>
                      </Thumb.Template>
                     </Thumb>
                    </Track.Thumb>
                    <Track.IncreaseRepeatButton>
                     <RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0'/>
                    </Track.IncreaseRepeatButton>
                   </Track>
                  </ControlTemplate>
                 </Setter.Value>
                </Setter>
               </Style>");
        }

        static Button Clicker(string label, UIElement content, Action click, string bg = Clear, string hover = "#202B38", int radius = 8)
        {
            var button = new Button { Content = content, Template = ButtonStyle(hover, radius), Background=B(bg),
                BorderBrush=B(Clear), BorderThickness = new Thickness(1), Cursor=Cursors.Hand,
                HorizontalContentAlignment=HorizontalAlignment.Center, Padding = new Thickness(0) };
            AutomationProperties.SetName(button, label);
            button.Click += (sender,args) => click();
            return button;
        }

        static Button ActionButton(string label, string icon, Action click, bool primary = false)
        {
            var color = primary ? "#08251D" : White;
            var button = Clicker(label, Row(icon == null ? null : Gap(Icon(icon,color,17),0,1,8),Text(label,14,color,true)),
                click, primary ? Mint : Card, primary ? "#89FBD3" : "#202B38", 9);
            button.Padding = new Thickness(primary ? 19 : 14,0,primary ? 19 : 14,0);
            button.Height = primary ? 42 : 36;
            if (!primary) button.BorderBrush = B("#303C4C");
            return button;
        }
        static Button Link(string label, Action click, string color = Mint)
        {
            var b = Clicker(label, Row(Text(label,13,color,true), Gap(Icon("arrow",color,15),7,1)), click,Clear,"#1936CBA4");
            b.Padding = new Thickness(8,5,8,5);
            return b;
        }
        static Button Switch(string label, bool on, Action<bool> update)
        {
            var knob = new Ellipse { Width=16, Height=16, Fill=B(on ? "#0B2925" : "#CFD9E7"),
                HorizontalAlignment=on ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            var track = Box(knob, on ? Mint : "#465569",13,Clear,3,3);
            track.Width = 40;
            var button = Clicker(label + (on ? " on" : " off"),track,()=>update(!on),Clear,"#22303D",15);
            button.Padding = new Thickness(3);
            button.FocusVisualStyle = null;
            button.VerticalAlignment = VerticalAlignment.Center;
            return button;
        }

        static string Number(double n) { return n.ToString("0.#", CultureInfo.CurrentCulture); }
        static string Size(long bytes)
        {
            double n = bytes;
            string[] suffix = {"B","KB","MB","GB","TB"};
            int i = 0;
            while (n >= 1024 && i < 4) { n /= 1024; i++; }
            return Number(n) + " " + suffix[i];
        }
        static string Count(int n, string noun)
        {
            return n + " " + noun + (n == 1 ? "" : "s");
        }
    }
}
