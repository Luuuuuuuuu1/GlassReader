using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ShapePath = System.Windows.Shapes.Path;

namespace GlassReader
{
    /// <summary>工具栏和面板里用到的线条图标（矢量，任何缩放比例下都清晰）。画在 16×16 的格子里。</summary>
    public static class Icons
    {
        public const string Open = "M2,4.6 A1.1,1.1 0 0 1 3.1,3.5 H6.1 L7.6,5 H12.9 A1.1,1.1 0 0 1 14,6.1 V11.4 A1.1,1.1 0 0 1 12.9,12.5 H3.1 A1.1,1.1 0 0 1 2,11.4 Z";
        public const string Clock = "M14,8 A6,6 0 1 1 2,8 A6,6 0 1 1 14,8 Z M8,4.6 V8 L10.3,9.4";
        public const string List = "M5.6,4 H13.5 M5.6,8 H13.5 M5.6,12 H13.5 M2.6,4 H2.7 M2.6,8 H2.7 M2.6,12 H2.7";
        public const string Sliders = "M2.5,5 H8.4 M11.6,5 H13.5 M11.6,5 A1.6,1.6 0 1 1 8.4,5 A1.6,1.6 0 1 1 11.6,5 Z M2.5,11 H4.4 M7.6,11 H13.5 M7.6,11 A1.6,1.6 0 1 1 4.4,11 A1.6,1.6 0 1 1 7.6,11 Z";
        public const string Minimize = "M4,8.5 H12";
        public const string Close = "M4.5,4.5 L11.5,11.5 M11.5,4.5 L4.5,11.5";
        public const string Left = "M9.5,4 L5.5,8 L9.5,12";
        public const string Right = "M6.5,4 L10.5,8 L6.5,12";
        public const string Down = "M4.5,6.5 L8,10 L11.5,6.5";
        public const string Plus = "M8,4 V12 M4,8 H12";
    }

    /// <summary>界面用到的颜色、字体和小部件。</summary>
    public static class Ui
    {
        public static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
        public static readonly Typeface UiFace = new Typeface(UiFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        public static readonly Color AccentColor = Color.FromRgb(0x5B, 0x9B, 0xFF);
        public static readonly Brush Fg = B(0xEE, 0xEE, 0xF0);
        public static readonly Brush FgDim = B(0xA2, 0xA7, 0xB0);
        public static readonly Brush FgFaint = B(0x72, 0x77, 0x80);
        public static readonly Brush Hover = BA(0x18, 0xFF, 0xFF, 0xFF);
        public static readonly Brush Pressed = BA(0x26, 0xFF, 0xFF, 0xFF);
        public static readonly Brush Accent = B(0x5B, 0x9B, 0xFF);
        public static readonly Brush AccentSoft = BA(0x3D, 0x5B, 0x9B, 0xFF);
        public static readonly Brush PanelBg = BA(0xF8, 0x1D, 0x1E, 0x22);
        public static readonly Brush PanelBorder = BA(0x22, 0xFF, 0xFF, 0xFF);
        public static readonly Brush CardBg = BA(0x0D, 0xFF, 0xFF, 0xFF);
        public static readonly Brush Track = BA(0x2A, 0xFF, 0xFF, 0xFF);
        public static readonly Brush Line = BA(0x14, 0xFF, 0xFF, 0xFF);

        public const double ShadowPad = 18;      // 弹出面板四周留给投影的透明边

        public static Brush B(byte r, byte g, byte b) { return BA(0xFF, r, g, b); }

        public static Brush BA(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        public static Brush Solid(Color c)
        {
            SolidColorBrush br = new SolidColorBrush(c);
            br.Freeze();
            return br;
        }

        public static TextBlock Label(string text, Brush fg, double size)
        {
            TextBlock t = new TextBlock();
            t.Text = text;
            t.Foreground = fg;
            t.FontSize = size;
            t.FontFamily = UiFont;
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        /// <summary>自绘控件里用的单行文字。</summary>
        public static FormattedText Text(string s, Typeface face, double size, Brush brush, double maxWidth)
        {
            // 用“显示”模式排字：小字号在 100% 缩放下更锐利，和面板里其它文字一致
#pragma warning disable 618
            FormattedText ft = new FormattedText(s ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush,
                                                 null, TextFormattingMode.Display);
#pragma warning restore 618
            ft.MaxLineCount = 1;
            ft.Trimming = TextTrimming.CharacterEllipsis;
            if (maxWidth > 0) ft.MaxTextWidth = Math.Max(8, maxWidth);
            return ft;
        }

        public static ShapePath Icon(string data, Brush stroke)
        {
            ShapePath p = new ShapePath();
            p.Data = Geometry.Parse(data);
            p.Stroke = stroke;
            p.StrokeThickness = 1.3;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.Width = 16;
            p.Height = 16;
            p.HorizontalAlignment = HorizontalAlignment.Center;
            p.VerticalAlignment = VerticalAlignment.Center;
            p.IsHitTestVisible = false;
            return p;
        }

        // ---------- 按钮 ----------

        static Border ButtonShell(UIElement child, string tip, Action onClick)
        {
            Border b = new Border();
            b.Background = Brushes.Transparent;
            b.CornerRadius = new CornerRadius(6);
            b.Margin = new Thickness(1);
            b.Cursor = Cursors.Hand;
            b.Tag = false;
            b.Child = child;
            if (!string.IsNullOrEmpty(tip)) Tip(b, tip);
            b.MouseEnter += delegate { b.Background = Hover; };
            b.MouseLeave += delegate { b.Background = IsOn(b) ? AccentSoft : Brushes.Transparent; };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { b.Background = Pressed; e.Handled = true; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                b.Background = b.IsMouseOver ? Hover : (IsOn(b) ? AccentSoft : Brushes.Transparent);
                if (onClick != null) onClick();
            };
            return b;
        }

        /// <summary>文字按钮。</summary>
        public static Border Button(string text, string tip, Action onClick)
        {
            Border b = ButtonShell(Label(text, Fg, 12.5), tip, onClick);
            b.Padding = new Thickness(8, 4, 8, 5);
            return b;
        }

        /// <summary>图标按钮。</summary>
        public static Border IconButton(string icon, string tip, Action onClick)
        {
            Border b = ButtonShell(Icon(icon, Fg), tip, onClick);
            b.Width = 30;
            b.Height = 27;
            return b;
        }

        public static bool IsOn(Border b) { return b.Tag is bool && (bool)b.Tag; }

        /// <summary>把按钮标成“已打开”（对应的面板正开着）。</summary>
        public static void SetOn(Border b, bool on)
        {
            if (b == null) return;
            b.Tag = on;
            b.Background = b.IsMouseOver ? Hover : (on ? AccentSoft : Brushes.Transparent);
        }

        public static Border Separator()
        {
            Border b = new Border();
            b.Width = 1;
            b.Height = 14;
            b.Margin = new Thickness(5, 0, 5, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            b.Background = PanelBorder;
            return b;
        }

        // ---------- 面板 ----------

        /// <summary>窗口内的悬浮条（顶部工具栏、底部进度条）。</summary>
        public static Border Panel(UIElement child, Thickness padding)
        {
            Border b = new Border();
            b.Background = PanelBg;
            b.BorderBrush = PanelBorder;
            b.BorderThickness = new Thickness(1);
            b.CornerRadius = new CornerRadius(10);
            b.Padding = padding;
            b.Child = child;
            b.SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(b, TextFormattingMode.Display);
            return b;
        }

        /// <summary>
        /// 弹出面板的外壳。最外层四周各留出 ShadowPad 的透明边给投影用，
        /// 里面那一层（Children[0]）是“投影 + 圆角深色面板”，开场动画加在它上面。
        /// 透明边算在最外层的尺寸里，所以摆放面板时要自己把它扣掉（见 MainWindow 的 Place… 几个方法）。
        /// </summary>
        public static Grid PopupShell(UIElement content, Thickness padding)
        {
            Grid body = new Grid();
            body.Margin = new Thickness(ShadowPad);
            body.Children.Add(new SoftShadow());

            Border panel = new Border();
            panel.Background = PanelBg;
            panel.BorderBrush = PanelBorder;
            panel.BorderThickness = new Thickness(1);
            panel.CornerRadius = new CornerRadius(12);
            panel.Padding = padding;
            panel.Child = content;
            panel.SnapsToDevicePixels = true;
            body.Children.Add(panel);

            Grid outer = new Grid();
            outer.Children.Add(body);
            TextElement.SetFontFamily(outer, UiFont);
            TextOptions.SetTextFormattingMode(outer, TextFormattingMode.Display);
            return outer;
        }

        // ---------- 提示气泡 ----------

        static ControlTemplate tipTemplate;
        static bool tipTemplateTried;

        public static void Tip(FrameworkElement el, string text)
        {
            if (el == null || string.IsNullOrEmpty(text)) return;
            ToolTip t = new ToolTip();
            t.Content = text;
            t.Foreground = Fg;
            t.Background = B(0x2A, 0x2B, 0x30);
            t.BorderBrush = PanelBorder;
            t.FontFamily = UiFont;
            t.FontSize = 12;
            t.HasDropShadow = false;
            if (!tipTemplateTried)
            {
                tipTemplateTried = true;
                try
                {
                    tipTemplate = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
                        "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" TargetType=\"ToolTip\">" +
                        "<Border Background=\"#F52A2B30\" BorderBrush=\"#30FFFFFF\" BorderThickness=\"1\" CornerRadius=\"6\" Padding=\"8,4,8,5\" SnapsToDevicePixels=\"True\">" +
                        "<ContentPresenter/></Border></ControlTemplate>");
                }
                catch { tipTemplate = null; }
            }
            if (tipTemplate != null) t.Template = tipTemplate;
            el.ToolTip = t;
            ToolTipService.SetInitialShowDelay(el, 500);
            ToolTipService.SetShowDuration(el, 8000);
        }

        // ---------- 颜色换算 ----------

        public static Color FromHsv(double h, double s, double v)
        {
            h = ((h % 360) + 360) % 360;
            s = Math.Max(0, Math.Min(1, s));
            v = Math.Max(0, Math.Min(1, v));
            double c = v * s;
            double x = c * (1 - Math.Abs((h / 60) % 2 - 1));
            double m = v - c;
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }

        public static void ToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double d = max - min;
            v = max;
            s = max <= 0 ? 0 : d / max;
            if (d <= 0) h = 0;
            else if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
        }

        public static Color Mix(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(
                (byte)Math.Round(a.A + (b.A - a.A) * t),
                (byte)Math.Round(a.R + (b.R - a.R) * t),
                (byte)Math.Round(a.G + (b.G - a.G) * t),
                (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        /// <summary>表示“透明”的小棋盘格。</summary>
        public static Brush Checker()
        {
            DrawingGroup dg = new DrawingGroup();
            dg.Children.Add(new GeometryDrawing(B(0x3C, 0x3E, 0x44), null, new RectangleGeometry(new Rect(0, 0, 10, 10))));
            GeometryGroup gg = new GeometryGroup();
            gg.Children.Add(new RectangleGeometry(new Rect(0, 0, 5, 5)));
            gg.Children.Add(new RectangleGeometry(new Rect(5, 5, 5, 5)));
            dg.Children.Add(new GeometryDrawing(B(0x2A, 0x2B, 0x30), null, gg));
            DrawingBrush br = new DrawingBrush(dg);
            br.TileMode = TileMode.Tile;
            br.Viewport = new Rect(0, 0, 10, 10);
            br.ViewportUnits = BrushMappingMode.Absolute;
            br.Freeze();
            return br;
        }
    }

    /// <summary>面板四周的柔和投影。自己画一圈圈渐淡的圆角矩形，不用着色器特效，面板内容变化时不会重算。</summary>
    public class SoftShadow : FrameworkElement
    {
        public double Radius = 12;
        const int Layers = 14;
        static readonly Brush Layer = Ui.BA(0x0B, 0, 0, 0);

        public SoftShadow() { IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 1 || h < 1) return;
            for (int i = Layers; i >= 1; i--)
            {
                double y = 2 + i * 0.22;          // 越靠外越往下偏，像光从上方来
                dc.DrawRoundedRectangle(Layer, null, new Rect(-i, -i + y, w + i * 2, h + i * 2), Radius + i, Radius + i);
            }
        }
    }

    /// <summary>细条滑块（自绘）。</summary>
    public class MiniSlider : FrameworkElement
    {
        public double Minimum = 0, Maximum = 1;
        double value = 0;
        public event EventHandler ValueChanged;      // 只在用户拖动时触发
        public event EventHandler DragCompleted;

        static readonly Brush ThumbBrush = Ui.B(0xFF, 0xFF, 0xFF);
        static readonly Pen ThumbPen = MakePen(Color.FromArgb(0x40, 0, 0, 0), 1);

        public MiniSlider()
        {
            Height = 24;
            MinWidth = 40;
            Cursor = Cursors.Hand;
            Focusable = false;
            MouseEnter += delegate { InvalidateVisual(); };
            MouseLeave += delegate { InvalidateVisual(); };
        }

        static Pen MakePen(Color c, double t) { Pen p = new Pen(new SolidColorBrush(c), t); p.Freeze(); return p; }

        public double Value
        {
            get { return value; }
            set
            {
                double v = Math.Max(Minimum, Math.Min(Maximum, value));
                if (double.IsNaN(v)) v = Minimum;
                if (v == this.value) return;
                this.value = v;
                InvalidateVisual();
            }
        }

        public bool IsDragging { get { return IsMouseCaptured; } }

        const double R = 6.5;

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            if (w < R * 2 + 2) return;
            double cy = Math.Round(h / 2);
            double span = w - R * 2;
            double t = Maximum > Minimum ? (value - Minimum) / (Maximum - Minimum) : 0;
            double x = R + span * t;
            dc.DrawRoundedRectangle(Ui.Track, null, new Rect(R - 2, cy - 2, span + 4, 4), 2, 2);
            if (x > R) dc.DrawRoundedRectangle(Ui.Accent, null, new Rect(R - 2, cy - 2, x - R + 2, 4), 2, 2);
            if (IsMouseOver || IsMouseCaptured) dc.DrawEllipse(Ui.AccentSoft, null, new Point(x, cy), R + 4, R + 4);
            dc.DrawEllipse(ThumbBrush, ThumbPen, new Point(x, cy), R, R);
        }

        void SetFromMouse(MouseEventArgs e)
        {
            double span = ActualWidth - R * 2;
            if (span <= 0) return;
            double t = (e.GetPosition(this).X - R) / span;
            t = Math.Max(0, Math.Min(1, t));
            double v = Minimum + (Maximum - Minimum) * t;
            if (v == value) return;
            value = v;
            InvalidateVisual();
            EventHandler h = ValueChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            CaptureMouse();
            SetFromMouse(e);
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (IsMouseCaptured) SetFromMouse(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
                InvalidateVisual();
                EventHandler h = DragCompleted;
                if (h != null) h(this, EventArgs.Empty);
            }
            e.Handled = true;
        }
    }

    /// <summary>开关（药丸形，带滑动动画）。</summary>
    public class ToggleSwitch : FrameworkElement
    {
        public static readonly DependencyProperty KnobProperty = DependencyProperty.Register(
            "Knob", typeof(double), typeof(ToggleSwitch),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        bool on;
        public event EventHandler Toggled;           // 只在用户点击时触发

        static readonly Color OffColor = Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF);
        static readonly Brush KnobBrush = Ui.B(0xFF, 0xFF, 0xFF);

        public ToggleSwitch()
        {
            Width = 38;
            Height = 22;
            Cursor = Cursors.Hand;
            Focusable = false;
            VerticalAlignment = VerticalAlignment.Center;
        }

        public bool IsOn
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                Slide();
            }
        }

        void Slide()
        {
            DoubleAnimation a = new DoubleAnimation(on ? 1.0 : 0.0, TimeSpan.FromMilliseconds(130));
            a.EasingFunction = new QuadraticEase();
            BeginAnimation(KnobProperty, a);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            double k = (double)GetValue(KnobProperty);
            double r = h / 2;
            dc.DrawRoundedRectangle(Ui.Solid(Ui.Mix(OffColor, Ui.AccentColor, k)), null, new Rect(0, 0, w, h), r, r);
            double x = r + (w - h) * k;
            dc.DrawEllipse(KnobBrush, null, new Point(x, r), r - 3, r - 3);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            e.Handled = true;
            on = !on;
            Slide();
            EventHandler h = Toggled;
            if (h != null) h(this, EventArgs.Empty);
        }
    }

    /// <summary>分段选择（几选一）。</summary>
    public class Segmented : Border
    {
        readonly List<Border> items = new List<Border>();
        int selected = -1;
        public event Action<int> Changed;            // 只在用户点击时触发

        static readonly Brush Well = Ui.BA(0x12, 0xFF, 0xFF, 0xFF);
        static readonly Brush Pill = Ui.BA(0x2B, 0xFF, 0xFF, 0xFF);

        public Segmented(bool large, params string[] labels)
        {
            Background = Well;
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(2);
            UniformGrid grid = new UniformGrid();
            grid.Rows = 1;
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                Border b = new Border();
                b.CornerRadius = new CornerRadius(6);
                b.Background = Brushes.Transparent;
                b.Padding = large ? new Thickness(10, 5, 10, 6) : new Thickness(9, 3, 9, 4);
                b.Cursor = Cursors.Hand;
                TextBlock t = Ui.Label(labels[i], Ui.FgDim, large ? 13 : 12);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                b.Child = t;
                b.MouseEnter += delegate { if (index != selected) t.Foreground = Ui.Fg; };
                b.MouseLeave += delegate { if (index != selected) t.Foreground = Ui.FgDim; };
                b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    if (index == selected) return;
                    Selected = index;
                    Action<int> h = Changed;
                    if (h != null) h(index);
                };
                items.Add(b);
                grid.Children.Add(b);
            }
            Child = grid;
        }

        public int Selected
        {
            get { return selected; }
            set
            {
                selected = value;
                for (int i = 0; i < items.Count; i++)
                {
                    bool on = i == selected;
                    items[i].Background = on ? Pill : Brushes.Transparent;
                    TextBlock t = items[i].Child as TextBlock;
                    if (t != null)
                    {
                        t.Foreground = on ? Ui.Fg : (items[i].IsMouseOver ? Ui.Fg : Ui.FgDim);
                        t.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                    }
                }
            }
        }
    }

    /// <summary>圆形色块。选中时外面多一圈高亮。</summary>
    public class Swatch : Grid
    {
        readonly Border ring, dot;
        readonly ShapePath plus;
        bool selected;
        public Color Color;
        public string Hex = "";

        static readonly Brush RingHover = Ui.BA(0x66, 0xFF, 0xFF, 0xFF);
        static readonly Brush DotEdge = Ui.BA(0x40, 0xFF, 0xFF, 0xFF);

        /// <param name="custom">true = “自定义颜色”色块：没选颜色时显示一个加号。</param>
        public Swatch(Color c, bool custom, Action<Swatch> onClick)
        {
            Width = 26;
            Height = 26;
            Margin = new Thickness(1, 0, 1, 0);
            Cursor = Cursors.Hand;
            Background = Brushes.Transparent;

            ring = new Border();
            ring.CornerRadius = new CornerRadius(13);
            ring.BorderThickness = new Thickness(1.5);
            ring.BorderBrush = Brushes.Transparent;
            Children.Add(ring);

            dot = new Border();
            dot.Width = 18;
            dot.Height = 18;
            dot.CornerRadius = new CornerRadius(9);
            dot.BorderThickness = new Thickness(1);
            dot.BorderBrush = DotEdge;
            Children.Add(dot);

            if (custom)
            {
                plus = Ui.Icon(Icons.Plus, Ui.FgDim);
                Children.Add(plus);
                dot.Background = Brushes.Transparent;
            }
            else
            {
                SetColor(c);
            }

            MouseEnter += delegate { if (!selected) ring.BorderBrush = RingHover; };
            MouseLeave += delegate { if (!selected) ring.BorderBrush = Brushes.Transparent; };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick(this);
            };
        }

        public void SetColor(Color c)
        {
            Color = c;
            Hex = Settings.ColorToHex(c);
            dot.Background = Ui.Solid(c);
            if (plus != null) plus.Visibility = Visibility.Collapsed;
        }

        /// <summary>“自定义”色块恢复成加号。</summary>
        public void ClearColor()
        {
            Hex = "";
            dot.Background = Brushes.Transparent;
            if (plus != null) plus.Visibility = Visibility.Visible;
        }

        public void SetSelected(bool on)
        {
            selected = on;
            ring.BorderBrush = on ? Ui.Accent : (IsMouseOver ? RingHover : Brushes.Transparent);
        }
    }

    /// <summary>主题预览卡片：用主题自己的底色和字色画一个“文”字。</summary>
    public class ThemeCard : StackPanel
    {
        readonly Border ring;
        readonly TextBlock caption;
        bool selected;
        public Color Back, Fore;
        public int Opacity100;
        public bool Shadow;

        static readonly Brush RingHover = Ui.BA(0x55, 0xFF, 0xFF, 0xFF);
        static readonly Brush CheckerBrush = Ui.Checker();

        public ThemeCard(string name, string tip, string back, string fore, int opacity, bool shadow, Action<ThemeCard> onClick)
        {
            Back = Settings.ParseColor(back, Colors.Black);
            Fore = Settings.ParseColor(fore, Colors.White);
            Opacity100 = opacity;
            Shadow = shadow;
            Cursor = Cursors.Hand;
            Background = Brushes.Transparent;
            Margin = new Thickness(2, 0, 2, 0);
            Ui.Tip(this, tip);

            ring = new Border();
            ring.CornerRadius = new CornerRadius(10);
            ring.BorderThickness = new Thickness(1.5);
            ring.BorderBrush = Brushes.Transparent;
            ring.Padding = new Thickness(2);

            Grid g = new Grid();
            g.Height = 36;
            Border checker = new Border();
            checker.CornerRadius = new CornerRadius(7);
            checker.Background = CheckerBrush;
            g.Children.Add(checker);

            Border fill = new Border();
            fill.CornerRadius = new CornerRadius(7);
            fill.BorderThickness = new Thickness(1);
            fill.BorderBrush = Ui.BA(0x26, 0xFF, 0xFF, 0xFF);
            byte a = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(opacity * 2.55)));
            fill.Background = Ui.Solid(Color.FromArgb(a, Back.R, Back.G, Back.B));
            TextBlock sample = Ui.Label("文", Ui.Solid(Fore), 15);
            sample.HorizontalAlignment = HorizontalAlignment.Center;
            fill.Child = sample;
            g.Children.Add(fill);

            ring.Child = g;
            Children.Add(ring);

            caption = Ui.Label(name, Ui.FgDim, 11.5);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            caption.Margin = new Thickness(0, 4, 0, 0);
            Children.Add(caption);

            MouseEnter += delegate { if (!selected) ring.BorderBrush = RingHover; };
            MouseLeave += delegate { if (!selected) ring.BorderBrush = Brushes.Transparent; };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick(this);
            };
        }

        public void SetSelected(bool on)
        {
            selected = on;
            ring.BorderBrush = on ? Ui.Accent : (IsMouseOver ? RingHover : Brushes.Transparent);
            caption.Foreground = on ? Ui.Fg : Ui.FgDim;
        }
    }

    /// <summary>键帽：显示某个操作当前绑定的按键，点一下进入“等待按键”状态。</summary>
    public class KeyCap : Border
    {
        readonly TextBlock label;
        string text = "";
        bool capturing;

        static readonly Brush CapBg = Ui.BA(0x16, 0xFF, 0xFF, 0xFF);
        static readonly Brush CapBgHover = Ui.BA(0x24, 0xFF, 0xFF, 0xFF);
        static readonly Brush CapEdge = Ui.BA(0x30, 0xFF, 0xFF, 0xFF);

        public KeyCap(Action onClick)
        {
            MinWidth = 46;
            Height = 25;
            CornerRadius = new CornerRadius(6);
            Background = CapBg;
            BorderBrush = CapEdge;
            BorderThickness = new Thickness(1, 1, 1, 2);
            Padding = new Thickness(8, 0, 8, 0);
            Cursor = Cursors.Hand;
            HorizontalAlignment = HorizontalAlignment.Right;
            VerticalAlignment = VerticalAlignment.Center;
            Ui.Tip(this, "点一下，再按想用的键（可带 Ctrl / Alt / Shift）。Esc 取消");

            label = Ui.Label("", Ui.Fg, 12);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            Child = label;

            MouseEnter += delegate { if (!capturing) Background = CapBgHover; };
            MouseLeave += delegate { if (!capturing) Background = CapBg; };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
        }

        public void SetText(string t)
        {
            text = t ?? "";
            if (!capturing) label.Text = text;
        }

        public void SetCapturing(bool on)
        {
            capturing = on;
            label.Text = on ? "请按键…" : text;
            label.Foreground = on ? Ui.Accent : Ui.Fg;
            BorderBrush = on ? Ui.Accent : CapEdge;
            Background = on ? Ui.AccentSoft : (IsMouseOver ? CapBgHover : CapBg);
        }
    }

    /// <summary>
    /// 调色板：上面一块选“鲜艳度/明暗”，下面一条选“色相”。直接嵌在设置面板里，不再弹系统的调色对话框。
    /// </summary>
    public class ColorPicker : FrameworkElement
    {
        double hue = 210, sat = 0.5, val = 0.9;
        int dragging = 0;                            // 1 = 上面的色块，2 = 色相条
        public event EventHandler ColorChanged;      // 只在用户拖动时触发

        const double HueH = 12, Gap = 12, Knob = 6;

        static readonly Brush WhiteFade = MakeFade(Colors.White, true);
        static readonly Brush BlackFade = MakeFade(Colors.Black, false);
        static readonly Brush HueBrush = MakeHue();
        static readonly Pen KnobPen = MakePen(Colors.White, 2);
        static readonly Pen KnobEdge = MakePen(Color.FromArgb(0x70, 0, 0, 0), 1);

        public ColorPicker()
        {
            Height = 132;
            Cursor = Cursors.Cross;
            Focusable = false;
        }

        static Pen MakePen(Color c, double t) { Pen p = new Pen(new SolidColorBrush(c), t); p.Freeze(); return p; }

        static Brush MakeFade(Color c, bool horizontal)
        {
            Color clear = Color.FromArgb(0, c.R, c.G, c.B);
            LinearGradientBrush b = horizontal
                ? new LinearGradientBrush(c, clear, new Point(0, 0), new Point(1, 0))
                : new LinearGradientBrush(clear, c, new Point(0, 0), new Point(0, 1));
            b.Freeze();
            return b;
        }

        static Brush MakeHue()
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0, 0);
            b.EndPoint = new Point(1, 0);
            for (int i = 0; i <= 6; i++) b.GradientStops.Add(new GradientStop(Ui.FromHsv(i * 60, 1, 1), i / 6.0));
            b.Freeze();
            return b;
        }

        public Color Color
        {
            get { return Ui.FromHsv(hue, sat, val); }
            set
            {
                if (dragging != 0) return;
                if (value == Ui.FromHsv(hue, sat, val)) return;
                double h, s, v;
                Ui.ToHsv(value, out h, out s, out v);
                if (s > 0.001 && v > 0.001) hue = h;      // 黑白灰没有色相，保留原来的，免得滑块乱跳
                sat = s;
                val = v;
                InvalidateVisual();
            }
        }

        public bool IsDragging { get { return dragging != 0; } }

        Rect SvRect { get { return new Rect(0, 0, ActualWidth, Math.Max(10, ActualHeight - HueH - Gap)); } }
        Rect HueRect { get { return new Rect(Knob, ActualHeight - HueH - 1, Math.Max(10, ActualWidth - Knob * 2), HueH); } }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            if (w < 30 || h < 40) return;

            Rect sv = SvRect;
            Brush pure = Ui.Solid(Ui.FromHsv(hue, 1, 1));
            dc.PushClip(new RectangleGeometry(sv, 8, 8));
            dc.DrawRectangle(pure, null, sv);
            dc.DrawRectangle(WhiteFade, null, sv);
            dc.DrawRectangle(BlackFade, null, sv);
            Point p = new Point(sv.X + sat * sv.Width, sv.Y + (1 - val) * sv.Height);
            dc.DrawEllipse(Ui.Solid(Color), KnobPen, p, Knob, Knob);
            dc.DrawEllipse(null, KnobEdge, p, Knob + 1.5, Knob + 1.5);
            dc.Pop();

            Rect hr = HueRect;
            dc.DrawRoundedRectangle(HueBrush, null, new Rect(hr.X - Knob, hr.Y, hr.Width + Knob * 2, hr.Height), HueH / 2, HueH / 2);
            Point q = new Point(hr.X + hue / 360.0 * hr.Width, hr.Y + HueH / 2);
            dc.DrawEllipse(pure, KnobPen, q, Knob + 1, Knob + 1);
            dc.DrawEllipse(null, KnobEdge, q, Knob + 2.5, Knob + 2.5);
        }

        void SetFromMouse(MouseEventArgs e)
        {
            Point m = e.GetPosition(this);
            if (dragging == 1)
            {
                Rect sv = SvRect;
                sat = Math.Max(0, Math.Min(1, (m.X - sv.X) / sv.Width));
                val = 1 - Math.Max(0, Math.Min(1, (m.Y - sv.Y) / sv.Height));
            }
            else if (dragging == 2)
            {
                Rect hr = HueRect;
                hue = Math.Max(0, Math.Min(359.9, (m.X - hr.X) / hr.Width * 360));
            }
            InvalidateVisual();
            EventHandler h = ColorChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            e.Handled = true;
            Point m = e.GetPosition(this);
            dragging = m.Y > SvRect.Bottom + Gap / 2 ? 2 : 1;
            CaptureMouse();
            SetFromMouse(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging != 0 && IsMouseCaptured) SetFromMouse(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            e.Handled = true;
            dragging = 0;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            dragging = 0;
        }
    }

    /// <summary>
    /// 自绘列表：只画看得见的那几行，几千个章节也不卡。目录、最近文件、字体列表都用它。
    /// </summary>
    public class VirtualList : FrameworkElement
    {
        int count;
        double scroll;
        int hover = -1, pressRow = -1;
        int pendingCenter = -1;
        bool draggingBar;
        double dragGrab;

        public double RowHeight = 30;
        public int Selected = -1;
        public Func<int, string> TextOf;             // 每行左边的文字
        public Func<int, string> RightOf;            // 每行右边的小字（可为空）
        public Func<int, Typeface> RightFaceOf;      // 右边小字用的字体（字体列表里用来做样张）
        public Func<int, bool> DimOf;                // 这一行是否用暗一点的颜色
        public event Action<int> ItemClicked;

        const double Gutter = 10;                    // 右侧留给滚动条的宽度
        static readonly Brush BarBrush = Ui.BA(0x3A, 0xFF, 0xFF, 0xFF);
        static readonly Brush BarBrushHot = Ui.BA(0x70, 0xFF, 0xFF, 0xFF);

        public VirtualList()
        {
            ClipToBounds = true;
            Focusable = false;
            Cursor = Cursors.Hand;
        }

        public int Count
        {
            get { return count; }
            set
            {
                count = Math.Max(0, value);
                hover = -1;
                Clamp();
                InvalidateVisual();
            }
        }

        double MaxScroll { get { return Math.Max(0, count * RowHeight - ActualHeight); } }

        void Clamp()
        {
            if (scroll > MaxScroll) scroll = MaxScroll;
            if (scroll < 0) scroll = 0;
        }

        /// <summary>把某一行滚到列表中间。</summary>
        public void CenterOn(int index)
        {
            pendingCenter = index;
            ApplyCenter();
        }

        void ApplyCenter()
        {
            if (pendingCenter < 0 || ActualHeight < 1) return;
            scroll = pendingCenter * RowHeight - (ActualHeight - RowHeight) / 2;
            pendingCenter = -1;
            Clamp();
            InvalidateVisual();
        }

        public void Refresh() { Clamp(); InvalidateVisual(); }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            ApplyCenter();
            Clamp();
            InvalidateVisual();
        }

        double ThumbHeight
        {
            get
            {
                double total = count * RowHeight;
                if (total <= 0) return 0;
                return Math.Max(26, ActualHeight * ActualHeight / total);
            }
        }

        double ThumbTop
        {
            get
            {
                double max = MaxScroll;
                if (max <= 0) return 0;
                return scroll / max * (ActualHeight - ThumbHeight);
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            if (w < 30 || h < 4 || count == 0) return;

            bool scrollable = MaxScroll > 0;
            double rowW = w - (scrollable ? Gutter : 0);
            int first = Math.Max(0, (int)Math.Floor(scroll / RowHeight));
            int last = Math.Min(count - 1, (int)Math.Floor((scroll + h) / RowHeight));

            for (int i = first; i <= last; i++)
            {
                double y = i * RowHeight - scroll;
                Rect r = new Rect(0, y + 1, rowW, RowHeight - 2);
                bool sel = i == Selected;
                if (sel) dc.DrawRoundedRectangle(Ui.AccentSoft, null, r, 6, 6);
                else if (i == hover) dc.DrawRoundedRectangle(Ui.Hover, null, r, 6, 6);
                if (sel) dc.DrawRoundedRectangle(Ui.Accent, null, new Rect(0, y + 8, 3, RowHeight - 16), 1.5, 1.5);

                double left = 12, right = rowW - 10;
                string rt = RightOf != null ? RightOf(i) : null;
                if (!string.IsNullOrEmpty(rt))
                {
                    Typeface face = RightFaceOf != null ? (RightFaceOf(i) ?? Ui.UiFace) : Ui.UiFace;
                    FormattedText rf = Ui.Text(rt, face, RightFaceOf != null ? 13 : 11.5, sel ? Ui.FgDim : Ui.FgFaint, rowW * 0.45);
                    dc.DrawText(rf, new Point(right - rf.Width, y + (RowHeight - rf.Height) / 2));
                    right -= rf.Width + 10;
                }

                string s = TextOf != null ? TextOf(i) : "";
                bool dim = !sel && DimOf != null && DimOf(i);
                FormattedText ft = Ui.Text(s, Ui.UiFace, 12.5, dim ? Ui.FgDim : Ui.Fg, right - left);
                dc.DrawText(ft, new Point(left, y + (RowHeight - ft.Height) / 2));
            }

            if (scrollable)
                dc.DrawRoundedRectangle(draggingBar ? BarBrushHot : BarBrush, null, new Rect(w - 6, ThumbTop + 2, 4, Math.Max(4, ThumbHeight - 4)), 2, 2);
        }

        int RowAt(Point p)
        {
            if (p.X < 0 || p.X > ActualWidth || p.Y < 0 || p.Y > ActualHeight) return -1;
            if (MaxScroll > 0 && p.X > ActualWidth - Gutter) return -1;
            int i = (int)Math.Floor((p.Y + scroll) / RowHeight);
            return i >= 0 && i < count ? i : -1;
        }

        void SetHover(int row)
        {
            if (row == hover) return;
            hover = row;
            InvalidateVisual();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            e.Handled = true;
            scroll -= e.Delta / 120.0 * RowHeight * 3;
            Clamp();
            hover = RowAt(e.GetPosition(this));
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = e.GetPosition(this);
            if (draggingBar)
            {
                double track = ActualHeight - ThumbHeight;
                if (track > 0)
                {
                    scroll = (p.Y - dragGrab) / track * MaxScroll;
                    Clamp();
                    InvalidateVisual();
                }
                return;
            }
            SetHover(RowAt(p));
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (!draggingBar) SetHover(-1);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            e.Handled = true;
            Point p = e.GetPosition(this);
            if (MaxScroll > 0 && p.X > ActualWidth - Gutter)
            {
                double top = ThumbTop, th = ThumbHeight;
                dragGrab = (p.Y >= top && p.Y <= top + th) ? p.Y - top : th / 2;   // 点在滑块外：让滑块中心跳到鼠标处
                draggingBar = true;
                CaptureMouse();
                double track = ActualHeight - th;
                if (track > 0) scroll = (p.Y - dragGrab) / track * MaxScroll;
                Clamp();
                InvalidateVisual();
                return;
            }
            pressRow = RowAt(p);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            e.Handled = true;
            if (draggingBar)
            {
                draggingBar = false;
                ReleaseMouseCapture();
                InvalidateVisual();
                return;
            }
            int row = RowAt(e.GetPosition(this));
            if (row >= 0 && row == pressRow)
            {
                Action<int> h = ItemClicked;
                if (h != null) h(row);
            }
            pressRow = -1;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            draggingBar = false;
        }
    }
}
