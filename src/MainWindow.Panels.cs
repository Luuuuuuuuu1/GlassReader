using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ShapePath = System.Windows.Shapes.Path;

namespace GlassReader
{
    /// <summary>主窗口的三个弹出面板：设置、目录、最近文件。</summary>
    public partial class MainWindow
    {
        Popup settingsPopup, chapterPopup, recentPopup;

        // ---- 设置面板里的控件（第一次打开时才创建）----
        Segmented tabs;
        FrameworkElement[] tabPages;
        ScrollViewer settingsScroll;
        readonly List<ThemeCard> themeCards = new List<ThemeCard>();
        WrapPanel textSwatches, backSwatches;
        Swatch textCustom, backCustom;
        ColorPicker textPicker, backPicker;
        FrameworkElement textPickerHost, backPickerHost;
        TextBlock textHex, backHex;
        MiniSlider sizeSlider, opacitySlider, lineSlider, paraSlider, marginSlider, wheelSlider, keySlider;
        TextBlock sizeValue, opacityValue, lineValue, paraValue, marginValue, wheelValue, keyValue;
        ToggleSwitch swBold, swIndent, swShadow, swTop, swTaskbar;
        TextBlock fontName;
        ShapePath fontChevron;
        VirtualList fontList;
        List<FontEntry> fonts;
        Segmented wheelMode, globalWheel;
        TextBlock globalHint;
        FrameworkElement wheelLinesRow;
        readonly KeyCap[] keyCaps = new KeyCap[Settings.ActionCount];
        int capturing = -1;                           // 正在等哪个操作的新按键；-1 = 没有

        // ---- 目录、最近文件 ----
        VirtualList chapterList, recentList;
        TextBlock chapterCount, chapterEmpty, recentEmpty;

        const double SettingsWidth = 344;

        class FontEntry
        {
            public string Name, Source;
            public Typeface Face;
        }

        // =====================================================================
        //  弹出面板的公共部分
        // =====================================================================

        Popup MakePopup(UIElement content, Thickness padding)
        {
            Popup p = new Popup();
            p.AllowsTransparency = true;
            p.StaysOpen = true;                      // 开关由鼠标是否离开来控制，见 HoverTick
            p.PopupAnimation = PopupAnimation.None;
            Grid shell = Ui.PopupShell(content, padding);
            FrameworkElement body = (FrameworkElement)shell.Children[0];
            TranslateTransform slide = new TranslateTransform();
            body.RenderTransform = slide;
            p.Child = shell;
            p.Opened += delegate
            {
                // 淡入 + 朝按钮的反方向轻轻滑出来（面板在按钮上方时从下往上）
                double from = p.Placement == PlacementMode.Top ? 6 : -6;
                body.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)));
                DoubleAnimation drop = new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(170));
                drop.EasingFunction = new CubicEase();
                slide.BeginAnimation(TranslateTransform.YProperty, drop);
            };
            return p;
        }

        const double GapBelow = 10;      // 面板在按钮下方时，离按钮多远
        const double GapAbove = 20;      // 面板在按钮上方时，离按钮多远（要越过工具栏和窗口上沿，停在窗口外面）
        const double GapSide = 10;       // 面板在窗口旁边时，离窗口多远
        int popupOpenedTick = 0;

        /// <summary>
        /// 按钮上方、下方各有多高的地方能放面板（已经扣掉间距和投影）。
        /// 阅读窗口常常摆在屏幕底部，下面放不下时面板要改放到上面，不能让它压在按钮上。
        /// </summary>
        void SpaceAround(FrameworkElement button, out double above, out double below)
        {
            above = 0;
            below = 480;
            try
            {
                Point top = button.PointToScreen(new Point(0, 0));
                Point bottom = button.PointToScreen(new Point(0, button.ActualHeight));
                System.Drawing.Rectangle area = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
                double scale = CurrentScale();
                above = (top.Y - area.Top) / scale - GapAbove - Ui.ShadowPad;
                below = (area.Bottom - bottom.Y) / scale - GapBelow - Ui.ShadowPad;
            }
            catch { }
        }

        /// <summary>
        /// 面板贴着某个按钮放：below = true 在它正下方，否则在它正上方（阅读窗口的上面）。
        /// 面板最外层带着一圈给投影用的透明边，这里的偏移量把它扣掉了；
        /// 就算系统因为屏幕放不下把面板翻到另一侧，这样算出来也只会离按钮更远，不会盖住按钮。
        /// </summary>
        void PlaceByButton(Popup p, UIElement button, bool below)
        {
            p.PlacementTarget = button;
            p.Placement = below ? PlacementMode.Bottom : PlacementMode.Top;
            p.HorizontalOffset = -6 - Ui.ShadowPad;
            p.VerticalOffset = below ? GapBelow - Ui.ShadowPad : Ui.ShadowPad - GapAbove;
        }

        /// <summary>
        /// 面板放在阅读窗口旁边（右边放不下就放左边），这样调字体、颜色时正文不会被挡住，改了立刻能看到效果。
        /// 两边都放不下（窗口几乎占满屏幕）时返回 false，由调用的地方改成贴着按钮放。
        /// </summary>
        bool PlaceBeside(Popup p, double panelWidth)
        {
            bool fitsRight = true, fitsLeft = false;
            try
            {
                Native.RECT r;
                if (hwnd != IntPtr.Zero && Native.GetWindowRect(hwnd, out r))
                {
                    System.Drawing.Rectangle area = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
                    double need = (panelWidth + GapSide + Ui.ShadowPad) * CurrentScale();
                    fitsRight = r.Right + need <= area.Right;
                    fitsLeft = r.Left - need >= area.Left;
                }
            }
            catch { }
            if (!fitsRight && !fitsLeft) return false;

            p.PlacementTarget = rootGrid;
            p.Placement = fitsRight ? PlacementMode.Right : PlacementMode.Left;
            p.HorizontalOffset = fitsRight ? GapSide - Ui.ShadowPad : Ui.ShadowPad - GapSide;
            p.VerticalOffset = -Ui.ShadowPad;
            return true;
        }

        void OpenPopup(Popup p, Border button)
        {
            p.IsOpen = true;
            Ui.SetOn(button, true);
            popupOpenedTick = Environment.TickCount;
        }

        /// <summary>刚打开不到半秒又点了一下（多半是习惯性双击）：不当成“关闭”。</summary>
        bool JustOpened(Popup p)
        {
            return p != null && p.IsOpen && unchecked(Environment.TickCount - popupOpenedTick) < 450;
        }

        void ClosePopups()
        {
            StopCapture();
            if (settingsPopup != null && settingsPopup.IsOpen) settingsPopup.IsOpen = false;
            if (chapterPopup != null && chapterPopup.IsOpen) chapterPopup.IsOpen = false;
            if (recentPopup != null && recentPopup.IsOpen) recentPopup.IsOpen = false;
            Ui.SetOn(btnSettings, false);
            Ui.SetOn(btnToc, false);
            Ui.SetOn(btnRecent, false);
        }

        static bool PopupHovered(Popup p)
        {
            return p != null && p.IsOpen && p.Child != null && p.Child.IsMouseOver;
        }

        bool AnyPopupOpen()
        {
            return (settingsPopup != null && settingsPopup.IsOpen) || (chapterPopup != null && chapterPopup.IsOpen) ||
                   (recentPopup != null && recentPopup.IsOpen);
        }

        bool AnyPopupHovered()
        {
            return PopupHovered(settingsPopup) || PopupHovered(chapterPopup) || PopupHovered(recentPopup);
        }

        // ---- 面板里的排版小零件 ----

        static Grid SectionHead(string title, string linkText, Action onLink)
        {
            Grid g = new Grid();
            g.Margin = new Thickness(4, 12, 4, 6);
            g.Children.Add(Ui.Label(title, Ui.FgFaint, 11.5));
            if (linkText != null)
            {
                TextBlock link = Ui.Label(linkText, Ui.FgDim, 11.5);
                link.HorizontalAlignment = HorizontalAlignment.Right;
                link.Cursor = Cursors.Hand;
                link.Background = Brushes.Transparent;
                link.MouseEnter += delegate { link.Foreground = Ui.Accent; };
                link.MouseLeave += delegate { link.Foreground = Ui.FgDim; };
                link.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                link.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (onLink != null) onLink(); };
                g.Children.Add(link);
            }
            return g;
        }

        static Border Card(params UIElement[] rows)
        {
            StackPanel sp = new StackPanel();
            foreach (UIElement r in rows) sp.Children.Add(r);
            Border b = new Border();
            b.Background = Ui.CardBg;
            b.CornerRadius = new CornerRadius(10);
            b.Padding = new Thickness(12, 5, 12, 5);
            b.Child = sp;
            return b;
        }

        static Grid Row(string label, UIElement content, double labelWidth)
        {
            Grid g = new Grid();
            g.MinHeight = 34;
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(Ui.Label(label, Ui.FgDim, 12.5));
            FrameworkElement fe = content as FrameworkElement;
            if (fe != null) fe.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(content, 1);
            g.Children.Add(content);
            return g;
        }

        /// <summary>一行滑块：标签 + 滑块 + 数值。restyle = 改动后是否需要重新排版正文。</summary>
        Grid SliderRow(string label, double labelWidth, double min, double max, bool restyle,
                       out MiniSlider slider, out TextBlock value, Action<double> onChange)
        {
            Grid inner = new Grid();
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            MiniSlider s = new MiniSlider();
            s.Minimum = min;
            s.Maximum = max;
            s.ValueChanged += delegate
            {
                onChange(s.Value);
                if (restyle) ApplyStyle(); else RefreshControls();
                ScheduleSave();
            };
            inner.Children.Add(s);
            TextBlock v = Ui.Label("", Ui.Fg, 12);
            v.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(v, 1);
            inner.Children.Add(v);
            slider = s;
            value = v;
            return Row(label, inner, labelWidth);
        }

        /// <summary>一行开关：左边名称和一句说明，右边开关。</summary>
        static Grid SwitchRow(string label, string hint, out ToggleSwitch sw, Action<bool> onToggle)
        {
            Grid g = new Grid();
            g.MinHeight = 34;
            StackPanel text = new StackPanel();
            text.Orientation = Orientation.Horizontal;
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Children.Add(Ui.Label(label, Ui.FgDim, 12.5));
            if (hint != null)
            {
                TextBlock h = Ui.Label(hint, Ui.FgFaint, 11.5);
                h.Margin = new Thickness(10, 0, 0, 0);
                text.Children.Add(h);
            }
            g.Children.Add(text);
            ToggleSwitch t = new ToggleSwitch();
            t.HorizontalAlignment = HorizontalAlignment.Right;
            t.Toggled += delegate { onToggle(t.IsOn); };
            g.Children.Add(t);
            sw = t;
            return g;
        }

        // =====================================================================
        //  设置面板
        // =====================================================================

        void ToggleSettings()
        {
            if (JustOpened(settingsPopup)) return;
            bool wasOpen = settingsPopup != null && settingsPopup.IsOpen;
            ClosePopups();
            if (wasOpen) return;
            if (settingsPopup == null) BuildSettingsPopup();

            // 面板里除了可滚动的内容，还有分页条和上下留白，大约 70 高
            const double Fixed = 70;
            if (PlaceBeside(settingsPopup, SettingsWidth + 26))
            {
                settingsScroll.MaxHeight = Math.Max(200, ScreenHeightDip() - 2 * Ui.ShadowPad - Fixed);
            }
            else
            {
                double above, below;
                SpaceAround(btnSettings, out above, out below);
                bool down = below >= above;
                PlaceByButton(settingsPopup, btnSettings, down);
                settingsScroll.MaxHeight = Math.Max(200, (down ? below : above) - Fixed);
            }
            RefreshControls();
            OpenPopup(settingsPopup, btnSettings);
        }

        void BuildSettingsPopup()
        {
            StackPanel root = new StackPanel();
            root.Width = SettingsWidth;

            tabs = new Segmented(true, "外观", "排版", "操作");
            tabs.Changed += delegate(int i) { ShowTab(i); };
            root.Children.Add(tabs);

            tabPages = new FrameworkElement[] { BuildLookTab(), BuildTypeTab(), BuildControlTab() };
            StackPanel pages = new StackPanel();
            foreach (FrameworkElement page in tabPages) pages.Children.Add(page);

            // 屏幕很矮（或缩放比例很大）放不下整页设置时，可以用滚轮上下滚
            settingsScroll = new ScrollViewer();
            settingsScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            settingsScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            settingsScroll.Focusable = false;
            settingsScroll.Content = pages;
            root.Children.Add(settingsScroll);

            settingsPopup = MakePopup(root, new Thickness(12, 12, 12, 14));
            tabs.Selected = 0;
            ShowTab(0);
        }

        /// <summary>窗口所在屏幕的可用高度（已按缩放比例换算）。</summary>
        double ScreenHeightDip()
        {
            try
            {
                if (hwnd != IntPtr.Zero)
                    return System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea.Height / CurrentScale();
            }
            catch { }
            return SystemParameters.WorkArea.Height;
        }

        void ShowTab(int index)
        {
            StopCapture();
            if (settingsScroll != null) settingsScroll.ScrollToVerticalOffset(0);
            for (int i = 0; i < tabPages.Length; i++)
                tabPages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---------- 外观 ----------

        FrameworkElement BuildLookTab()
        {
            StackPanel sp = new StackPanel();

            sp.Children.Add(SectionHead("主题", null, null));
            UniformGrid themes = new UniformGrid();
            themes.Rows = 1;
            AddTheme(themes, "夜间", "深色底、浅色字", "#1E1F22", "#E8E6E0", 85, false);
            AddTheme(themes, "纸张", "米色底、褐色字", "#F5F1E6", "#3B3228", 96, false);
            AddTheme(themes, "护眼", "豆沙绿底", "#C7EDCC", "#22302A", 96, false);
            AddTheme(themes, "半透明", "半透明深色底", "#000000", "#F2F2F2", 45, false);
            AddTheme(themes, "全透明", "背景完全透明，只剩文字", "#000000", "#F2F2F2", 0, true);
            Border themeCard = Card(themes);
            themeCard.Padding = new Thickness(8, 10, 8, 9);
            sp.Children.Add(themeCard);

            sp.Children.Add(SectionHead("颜色", null, null));
            string[] textColors = { "#FFFFFF", "#E8E6E0", "#C0C4C8", "#8A9099", "#3B3228", "#000000", "#F9E2AF", "#A6E3A1" };
            string[] backColors = { "#000000", "#1E1F22", "#2B2D31", "#0F1B2D", "#3B3228", "#FFFFFF", "#F5F1E6", "#C7EDCC" };
            textSwatches = SwatchRow(textColors, true, out textCustom);
            backSwatches = SwatchRow(backColors, false, out backCustom);
            textPickerHost = PickerHost(out textPicker, out textHex, delegate(Color c) { st.TextColor = c; Changed(); });
            backPickerHost = PickerHost(out backPicker, out backHex, delegate(Color c) { st.BackColor = c; Changed(); });

            sp.Children.Add(Card(
                Row("文字", textSwatches, 62),
                textPickerHost,
                Row("背景", backSwatches, 62),
                backPickerHost,
                SliderRow("不透明度", 62, 0, 100, true, out opacitySlider, out opacityValue, delegate(double v) { st.BackOpacity = (int)Math.Round(v); }),
                SwitchRow("文字描影", "背景透明时更容易看清", out swShadow, delegate(bool on) { st.Shadow = on; Changed(); })));

            return sp;
        }

        void AddTheme(Panel host, string name, string tip, string back, string fore, int opacity, bool shadow)
        {
            ThemeCard card = new ThemeCard(name, tip, back, fore, opacity, shadow, delegate(ThemeCard t)
            {
                st.BackColor = t.Back;
                st.TextColor = t.Fore;
                st.BackOpacity = t.Opacity100;
                st.Shadow = t.Shadow;
                ShowPicker(true, false);
                ShowPicker(false, false);
                Changed();
            });
            themeCards.Add(card);
            host.Children.Add(card);
        }

        WrapPanel SwatchRow(string[] hexes, bool forText, out Swatch custom)
        {
            WrapPanel wp = new WrapPanel();
            wp.HorizontalAlignment = HorizontalAlignment.Right;
            foreach (string hex in hexes)
            {
                Swatch s = new Swatch(Settings.ParseColor(hex, Colors.White), false, delegate(Swatch picked)
                {
                    if (forText) st.TextColor = picked.Color; else st.BackColor = picked.Color;
                    ShowPicker(forText, false);
                    Changed();
                });
                wp.Children.Add(s);
            }
            Swatch c = new Swatch(Colors.White, true, delegate(Swatch picked)
            {
                bool open = (forText ? textPickerHost : backPickerHost).Visibility == Visibility.Visible;
                ShowPicker(!forText, false);
                ShowPicker(forText, !open);
                RefreshControls();
            });
            Ui.Tip(c, "自定义颜色");
            wp.Children.Add(c);
            custom = c;
            return wp;
        }

        FrameworkElement PickerHost(out ColorPicker picker, out TextBlock hex, Action<Color> apply)
        {
            ColorPicker pk = new ColorPicker();
            pk.ColorChanged += delegate { apply(pk.Color); };

            Grid foot = new Grid();
            foot.Margin = new Thickness(0, 8, 0, 0);
            foot.Children.Add(Ui.Label("拖动选取任意颜色", Ui.FgFaint, 11.5));
            TextBlock hx = Ui.Label("", Ui.FgDim, 11.5);
            hx.HorizontalAlignment = HorizontalAlignment.Right;
            foot.Children.Add(hx);

            StackPanel sp = new StackPanel();
            sp.Margin = new Thickness(0, 4, 0, 10);
            sp.Children.Add(pk);
            sp.Children.Add(foot);
            sp.Visibility = Visibility.Collapsed;

            picker = pk;
            hex = hx;
            return sp;
        }

        void ShowPicker(bool forText, bool show)
        {
            FrameworkElement host = forText ? textPickerHost : backPickerHost;
            if (host == null) return;
            host.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---------- 排版 ----------

        FrameworkElement BuildTypeTab()
        {
            StackPanel sp = new StackPanel();

            sp.Children.Add(SectionHead("字体", null, null));

            fontName = Ui.Label("", Ui.Fg, 13);
            fontName.TextTrimming = TextTrimming.CharacterEllipsis;
            fontChevron = Ui.Icon(Icons.Down, Ui.FgDim);
            fontChevron.HorizontalAlignment = HorizontalAlignment.Right;
            fontChevron.RenderTransformOrigin = new Point(0.5, 0.5);
            Grid fieldGrid = new Grid();
            fieldGrid.Children.Add(fontName);
            fieldGrid.Children.Add(fontChevron);
            fontName.Margin = new Thickness(0, 0, 22, 0);

            Border field = new Border();
            field.Background = Ui.BA(0x12, 0xFF, 0xFF, 0xFF);
            field.CornerRadius = new CornerRadius(7);
            field.Padding = new Thickness(10, 5, 8, 6);
            field.Cursor = Cursors.Hand;
            field.Child = fieldGrid;
            Ui.Tip(field, "从系统已安装的全部字体里选");
            field.MouseEnter += delegate { field.Background = Ui.BA(0x1E, 0xFF, 0xFF, 0xFF); };
            field.MouseLeave += delegate { field.Background = Ui.BA(0x12, 0xFF, 0xFF, 0xFF); };
            field.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            field.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; ToggleFontList(); };

            fontList = new VirtualList();
            fontList.RowHeight = 30;
            fontList.Height = 30 * 6;
            fontList.Margin = new Thickness(0, 4, 0, 6);
            fontList.Visibility = Visibility.Collapsed;
            fontList.TextOf = delegate(int i) { return fonts[i].Name; };
            fontList.RightOf = delegate(int i) { return "阅读 Aa"; };
            fontList.RightFaceOf = delegate(int i)
            {
                FontEntry fe = fonts[i];
                if (fe.Face == null)
                {
                    try { fe.Face = new Typeface(new FontFamily(fe.Source + ", Microsoft YaHei UI, Microsoft YaHei"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal); }
                    catch { fe.Face = Ui.UiFace; }
                }
                return fe.Face;
            };
            fontList.ItemClicked += delegate(int i)
            {
                st.FontFamily = fonts[i].Source;
                Changed();
            };

            sp.Children.Add(Card(
                Row("字体", field, 62),
                fontList,
                SliderRow("字号", 62, 10, 60, true, out sizeSlider, out sizeValue, delegate(double v) { st.FontSize = Math.Round(v); }),
                SwitchRow("加粗", null, out swBold, delegate(bool on) { st.Bold = on; Changed(); })));

            sp.Children.Add(SectionHead("段落", null, null));
            sp.Children.Add(Card(
                SliderRow("行距", 62, 1.0, 3.0, true, out lineSlider, out lineValue, delegate(double v) { st.LineSpacing = Math.Round(v * 20) / 20; }),
                SliderRow("段距", 62, 0, 2.0, true, out paraSlider, out paraValue, delegate(double v) { st.ParaSpacing = Math.Round(v * 10) / 10; }),
                SliderRow("页边距", 62, 0, 80, true, out marginSlider, out marginValue, delegate(double v) { st.Margin = Math.Round(v); }),
                SwitchRow("首行缩进", "每段开头空两格", out swIndent, delegate(bool on) { st.Indent = on; Changed(); })));

            return sp;
        }

        // 常见中文阅读字体：显示名 + 可能的字体族名（系统里装了的排在列表最前面）
        static readonly string[][] FontCandidates = new string[][]
        {
            new string[] { "微软雅黑", "Microsoft YaHei" },
            new string[] { "宋体", "SimSun" },
            new string[] { "黑体", "SimHei" },
            new string[] { "楷体", "KaiTi", "KaiTi_GB2312" },
            new string[] { "仿宋", "FangSong", "FangSong_GB2312" },
            new string[] { "等线", "DengXian" },
            new string[] { "华文中宋", "STZhongsong" },
            new string[] { "华文楷体", "STKaiti" },
            new string[] { "思源宋体", "Source Han Serif SC", "Source Han Serif CN", "Noto Serif CJK SC", "Noto Serif SC" },
            new string[] { "思源黑体", "Source Han Sans SC", "Source Han Sans CN", "Noto Sans CJK SC", "Noto Sans SC" },
            new string[] { "霞鹜文楷", "LXGW WenKai", "LXGW WenKai GB" },
            new string[] { "方正书宋", "FZShuSong-Z01", "FZShuSong-Z01S" },
            new string[] { "Georgia", "Georgia" },
            new string[] { "Consolas", "Consolas" }
        };

        /// <summary>读取系统里装的全部字体（第一次展开字体列表时才做，要花一点时间）。</summary>
        void EnsureFonts()
        {
            if (fonts != null) return;
            fonts = new List<FontEntry>();
            List<FontEntry> all = new List<FontEntry>();
            Dictionary<string, FontEntry> byName = new Dictionary<string, FontEntry>(StringComparer.OrdinalIgnoreCase);
            try
            {
                XmlLanguage zh = XmlLanguage.GetLanguage("zh-cn"), en = XmlLanguage.GetLanguage("en-us");
                foreach (FontFamily f in Fonts.SystemFontFamilies)
                {
                    string src = f.Source;
                    if (string.IsNullOrEmpty(src)) continue;
                    string name = null;
                    try
                    {
                        if (!f.FamilyNames.TryGetValue(zh, out name)) f.FamilyNames.TryGetValue(en, out name);
                    }
                    catch { name = null; }
                    FontEntry fe = new FontEntry();
                    fe.Source = src;
                    fe.Name = string.IsNullOrEmpty(name) ? src : name;
                    all.Add(fe);
                    if (!byName.ContainsKey(src)) byName[src] = fe;
                    try
                    {
                        foreach (KeyValuePair<XmlLanguage, string> kv in f.FamilyNames)
                            if (!string.IsNullOrEmpty(kv.Value) && !byName.ContainsKey(kv.Value)) byName[kv.Value] = fe;
                    }
                    catch { }
                }
            }
            catch { }

            List<FontEntry> first = new List<FontEntry>();
            foreach (string[] cand in FontCandidates)
            {
                FontEntry fe = null;
                for (int i = 1; i < cand.Length && fe == null; i++) byName.TryGetValue(cand[i], out fe);
                if (fe == null || first.Contains(fe)) continue;
                fe.Name = cand[0];
                first.Add(fe);
            }
            // 中文名的字体排在前面（看中文书主要选它们），其余按名称排
            all.Sort(delegate(FontEntry a, FontEntry b)
            {
                bool ca = a.Name.Length > 0 && a.Name[0] >= 0x2E80, cb = b.Name.Length > 0 && b.Name[0] >= 0x2E80;
                if (ca != cb) return ca ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
            });
            fonts.AddRange(first);
            foreach (FontEntry fe in all)
                if (!first.Contains(fe)) fonts.Add(fe);
        }

        void ToggleFontList()
        {
            bool show = fontList.Visibility != Visibility.Visible;
            if (show)
            {
                EnsureFonts();
                fontList.Count = fonts.Count;
                fontList.Selected = FontIndex(st.FontFamily);
                if (fontList.Selected >= 0) fontList.CenterOn(fontList.Selected);
            }
            fontList.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            fontChevron.RenderTransform = show ? new RotateTransform(180) : null;
        }

        int FontIndex(string family)
        {
            if (fonts == null || string.IsNullOrEmpty(family)) return -1;
            for (int i = 0; i < fonts.Count; i++)
                if (string.Equals(fonts[i].Source, family, StringComparison.OrdinalIgnoreCase)) return i;
            for (int i = 0; i < fonts.Count; i++)
                if (string.Equals(fonts[i].Name, family, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        string FontDisplayName(string family)
        {
            if (string.IsNullOrEmpty(family)) return "";
            int i = FontIndex(family);
            if (i >= 0) return fonts[i].Name;
            foreach (string[] cand in FontCandidates)
                for (int k = 1; k < cand.Length; k++)
                    if (string.Equals(cand[k], family, StringComparison.OrdinalIgnoreCase)) return cand[0];
            return family;
        }

        // ---------- 操作 ----------

        FrameworkElement BuildControlTab()
        {
            StackPanel sp = new StackPanel();
            const double LW = 80;

            sp.Children.Add(SectionHead("滚轮", null, null));
            wheelMode = new Segmented(false, "逐行滚动", "整页翻页");
            wheelMode.Changed += delegate(int i) { st.WheelMode = i; wheelAccum = 0; RefreshControls(); ScheduleSave(); };
            wheelLinesRow = SliderRow("每格行数", LW, 1, 10, false, out wheelSlider, out wheelValue, delegate(double v) { st.WheelLines = (int)Math.Round(v); });
            globalWheel = new Segmented(false, "关闭", "在最前时", "始终");
            globalWheel.Changed += delegate(int i) { st.GlobalWheel = i; UpdateHook(); RefreshControls(); ScheduleSave(); };
            globalHint = Ui.Label("", Ui.FgFaint, 11.5);
            globalHint.TextWrapping = TextWrapping.Wrap;
            globalHint.LineHeight = 17;
            globalHint.Margin = new Thickness(0, 2, 0, 7);
            globalHint.MinHeight = 34;
            sp.Children.Add(Card(
                Row("每格滚动", wheelMode, LW),
                wheelLinesRow,
                Row("鼠标移开后", globalWheel, LW),
                globalHint));

            sp.Children.Add(SectionHead("按键", "恢复默认", delegate
            {
                StopCapture();
                st.Keys = Settings.DefaultKeys();
                RefreshControls();
                ScheduleSave();
            }));
            Grid keys = new Grid();
            keys.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            keys.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            keys.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            string[] names = { "向上滚动", "向下滚动", "上一页", "下一页", "上一章", "下一章" };
            for (int i = 0; i < Settings.ActionCount; i++)
            {
                if (i % 2 == 0) keys.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
                int action = i;
                Grid cell = new Grid();
                cell.Children.Add(Ui.Label(names[i], Ui.FgDim, 12.5));
                KeyCap cap = new KeyCap(delegate { ToggleCapture(action); });
                cap.MaxWidth = 104;
                keyCaps[i] = cap;
                cell.Children.Add(cap);
                Grid.SetRow(cell, i / 2);
                Grid.SetColumn(cell, (i % 2) * 2);
                keys.Children.Add(cell);
            }
            sp.Children.Add(Card(
                keys,
                SliderRow("每次滚动", LW, 1, 10, false, out keySlider, out keyValue, delegate(double v) { st.KeyLines = (int)Math.Round(v); })));

            sp.Children.Add(SectionHead("窗口", null, null));
            sp.Children.Add(Card(
                SwitchRow("窗口置顶", "始终显示在其它窗口上面", out swTop, delegate(bool on) { st.Topmost = on; Changed(); UpdateHook(); }),
                SwitchRow("任务栏按钮", "关掉后只留右下角的托盘图标", out swTaskbar, delegate(bool on)
                {
                    st.ShowInTaskbar = on;
                    ApplyTaskbarButton();
                    ScheduleSave();
                })));

            TextBlock tips = Ui.Label("空格 / ← → 翻页 · Home / End 首尾 · Ctrl+滚轮 调字号 · Esc 隐藏", Ui.FgFaint, 11);
            tips.TextWrapping = TextWrapping.Wrap;
            tips.Margin = new Thickness(4, 10, 4, 0);
            sp.Children.Add(tips);

            return sp;
        }

        void ToggleCapture(int action)
        {
            bool same = capturing == action;
            StopCapture();
            if (same) return;
            capturing = action;
            keyCaps[action].SetCapturing(true);
            try { Activate(); } catch { }
        }

        void StopCapture()
        {
            if (capturing >= 0 && keyCaps[capturing] != null) keyCaps[capturing].SetCapturing(false);
            capturing = -1;
        }

        void AssignKey(int action, KeyCombo combo)
        {
            // 这个键原来属于别的操作：两者对调，谁也不会落空
            for (int i = 0; i < Settings.ActionCount; i++)
                if (i != action && st.Keys[i].Same(combo)) st.Keys[i] = st.Keys[action];
            st.Keys[action] = combo;
            StopCapture();
            RefreshControls();
            ScheduleSave();
        }

        // ---------- 把当前设置同步到面板上 ----------

        void RefreshControls()
        {
            if (settingsPopup == null) return;

            if (!sizeSlider.IsDragging) sizeSlider.Value = st.FontSize;
            if (!opacitySlider.IsDragging) opacitySlider.Value = st.BackOpacity;
            if (!lineSlider.IsDragging) lineSlider.Value = st.LineSpacing;
            if (!paraSlider.IsDragging) paraSlider.Value = st.ParaSpacing;
            if (!marginSlider.IsDragging) marginSlider.Value = st.Margin;
            if (!wheelSlider.IsDragging) wheelSlider.Value = st.WheelLines;
            if (!keySlider.IsDragging) keySlider.Value = st.KeyLines;

            sizeValue.Text = st.FontSize.ToString("0");
            opacityValue.Text = st.BackOpacity == 0 ? "全透明" : st.BackOpacity + "%";
            lineValue.Text = st.LineSpacing.ToString("0.00");
            paraValue.Text = st.ParaSpacing.ToString("0.0");
            marginValue.Text = st.Margin.ToString("0");
            wheelValue.Text = st.WheelLines + " 行";
            keyValue.Text = st.KeyLines + " 行";

            swBold.IsOn = st.Bold;
            swIndent.IsOn = st.Indent;
            swShadow.IsOn = st.Shadow;
            swTop.IsOn = st.Topmost;
            swTaskbar.IsOn = st.ShowInTaskbar;

            foreach (ThemeCard card in themeCards)
                card.SetSelected(card.Back == st.BackColor && card.Fore == st.TextColor && card.Opacity100 == st.BackOpacity);

            MarkSwatches(textSwatches, textCustom, st.TextColor, textPickerHost, textPicker, textHex);
            MarkSwatches(backSwatches, backCustom, st.BackColor, backPickerHost, backPicker, backHex);

            fontName.Text = FontDisplayName(st.FontFamily);
            try { fontName.FontFamily = new FontFamily(st.FontFamily + ", Microsoft YaHei UI, Microsoft YaHei"); } catch { }
            if (fontList.Visibility == Visibility.Visible)
            {
                fontList.Selected = FontIndex(st.FontFamily);
                fontList.Refresh();
            }

            wheelMode.Selected = st.WheelMode;
            bool lines = st.WheelMode == 0;
            wheelLinesRow.Opacity = lines ? 1 : 0.35;
            wheelLinesRow.IsHitTestVisible = lines;
            globalWheel.Selected = st.GlobalWheel;
            switch (st.GlobalWheel)
            {
                case 0:
                    globalHint.Text = "只有鼠标停在阅读窗口上时，滚轮才会翻动正文。";
                    break;
                case 1:
                    globalHint.Text = "阅读窗口是当前窗口时，鼠标移到别处照样能用滚轮翻页；点到别的程序后，滚轮自动还给它。";
                    break;
                default:
                    globalHint.Text = st.Topmost
                        ? "只要阅读窗口开着，滚轮在哪儿都是翻页，别的程序收不到滚轮。按 Esc 隐藏窗口即可暂停。"
                        : "需要同时打开下面的“窗口置顶”才会始终生效；现在只在阅读窗口是当前窗口时生效。";
                    break;
            }

            for (int i = 0; i < Settings.ActionCount; i++)
                if (keyCaps[i] != null) keyCaps[i].SetText(st.Keys[i].Display());
        }

        static void MarkSwatches(WrapPanel panel, Swatch custom, Color current, FrameworkElement pickerHost, ColorPicker picker, TextBlock hexLabel)
        {
            string hex = Settings.ColorToHex(current);
            bool matched = false;
            foreach (UIElement el in panel.Children)
            {
                Swatch s = el as Swatch;
                if (s == null || s == custom) continue;
                bool on = !matched && string.Equals(s.Hex, hex, StringComparison.OrdinalIgnoreCase);
                s.SetSelected(on);
                if (on) matched = true;
            }
            bool pickerOpen = pickerHost.Visibility == Visibility.Visible;
            if (matched && !pickerOpen)
            {
                custom.ClearColor();
                custom.SetSelected(false);
            }
            else
            {
                custom.SetColor(current);
                custom.SetSelected(!matched);
            }
            if (pickerOpen)
            {
                picker.Color = current;
                hexLabel.Text = hex;
            }
        }

        // =====================================================================
        //  目录
        // =====================================================================

        void ToggleChapters()
        {
            if (JustOpened(chapterPopup)) return;
            bool wasOpen = chapterPopup != null && chapterPopup.IsOpen;
            ClosePopups();
            if (wasOpen) return;
            if (chapterPopup == null) BuildChapterPopup();

            // 下面放得下就放下面；放不下（窗口在屏幕底部）就放到窗口上面，并按能用的高度决定显示几行
            const double Fixed = 60;                // 标题栏和上下留白
            double above, below;
            SpaceAround(btnToc, out above, out below);
            int want = Math.Max(3, Math.Min(13, chapters.Count));
            bool down = below >= Fixed + want * 30 || below >= above;
            int fit = (int)Math.Floor(((down ? below : above) - Fixed) / 30);

            bool any = chapters.Count > 0;
            chapterList.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            chapterEmpty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            if (any)
            {
                int rows = Math.Max(3, Math.Min(want, fit));
                chapterList.Height = rows * chapterList.RowHeight;
                chapterList.Count = chapters.Count;
                chapterList.Selected = currentChapter;
                if (currentChapter >= 0) chapterList.CenterOn(currentChapter);
            }
            else
            {
                chapterEmpty.Text = view.Count == 0
                    ? "还没有打开文件。"
                    : "这个文件里没有找到章节标题。\n\n能认出的写法：第一章、第12回、第三卷、卷一、序章、楔子、番外、Chapter 1、# 标题 等，标题要单独占一行。";
            }
            UpdateChapterCount();

            PlaceByButton(chapterPopup, btnToc, down);
            OpenPopup(chapterPopup, btnToc);
        }

        void BuildChapterPopup()
        {
            StackPanel sp = new StackPanel();
            sp.Width = 296;

            Grid head = new Grid();
            head.Margin = new Thickness(6, 0, 0, 6);
            StackPanel titleRow = new StackPanel();
            titleRow.Orientation = Orientation.Horizontal;
            titleRow.VerticalAlignment = VerticalAlignment.Center;
            TextBlock title = Ui.Label("目录", Ui.Fg, 14);
            title.FontWeight = FontWeights.SemiBold;
            titleRow.Children.Add(title);
            chapterCount = Ui.Label("", Ui.FgFaint, 11.5);
            chapterCount.Margin = new Thickness(10, 1, 0, 0);
            titleRow.Children.Add(chapterCount);
            head.Children.Add(titleRow);

            StackPanel nav = new StackPanel();
            nav.Orientation = Orientation.Horizontal;
            nav.HorizontalAlignment = HorizontalAlignment.Right;
            nav.Children.Add(Ui.IconButton(Icons.Left, "上一章", delegate { StepChapter(-1); }));
            nav.Children.Add(Ui.IconButton(Icons.Right, "下一章", delegate { StepChapter(1); }));
            head.Children.Add(nav);
            sp.Children.Add(head);

            chapterList = new VirtualList();
            chapterList.RowHeight = 30;
            chapterList.TextOf = delegate(int i) { return i < chapters.Count ? chapters[i].Title : ""; };
            chapterList.RightOf = delegate(int i)
            {
                return i < chapters.Count ? (view.ProgressOf(chapters[i].Paragraph) * 100).ToString("0") + "%" : "";
            };
            chapterList.DimOf = delegate(int i) { return i < currentChapter; };      // 读过的章节颜色淡一些
            chapterList.ItemClicked += delegate(int i)
            {
                JumpToChapter(i);
                ClosePopups();
                HoldChrome(true);          // 让刚跳到的章节标题露出来
            };
            sp.Children.Add(chapterList);

            chapterEmpty = Ui.Label("", Ui.FgDim, 12);
            chapterEmpty.TextWrapping = TextWrapping.Wrap;
            chapterEmpty.LineHeight = 19;
            chapterEmpty.Margin = new Thickness(6, 4, 8, 4);
            sp.Children.Add(chapterEmpty);

            chapterPopup = MakePopup(sp, new Thickness(8, 8, 6, 8));
        }

        void UpdateChapterCount()
        {
            if (chapterCount == null) return;
            if (chapters.Count == 0) { chapterCount.Text = ""; return; }
            chapterCount.Text = (Math.Max(0, currentChapter) + 1) + " / " + chapters.Count;
        }

        /// <summary>正文滚到了另一章：目录开着的话，让高亮跟过去。</summary>
        void SyncChapterPanel()
        {
            if (chapterPopup == null || !chapterPopup.IsOpen || chapterList == null) return;
            chapterList.Selected = currentChapter;
            if (currentChapter >= 0) chapterList.CenterOn(currentChapter);
            chapterList.Refresh();
            UpdateChapterCount();
        }

        // =====================================================================
        //  最近文件
        // =====================================================================

        void ToggleRecent()
        {
            if (JustOpened(recentPopup)) return;
            bool wasOpen = recentPopup != null && recentPopup.IsOpen;
            ClosePopups();
            if (wasOpen) return;
            RememberPosition();
            if (recentPopup == null) BuildRecentPopup();

            const double Fixed = 60;
            double above, below;
            SpaceAround(btnRecent, out above, out below);
            int want = Math.Max(1, st.Recent.Count);
            bool down = below >= Fixed + want * 30 || below >= above;
            int fit = (int)Math.Floor(((down ? below : above) - Fixed) / 30);

            bool any = st.Recent.Count > 0;
            recentList.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            recentEmpty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            if (any)
            {
                recentList.Height = Math.Max(1, Math.Min(want, fit)) * recentList.RowHeight;
                recentList.Count = st.Recent.Count;
                recentList.Selected = -1;
                for (int i = 0; i < st.Recent.Count; i++)
                    if (string.Equals(st.Recent[i].Path, currentFile, StringComparison.OrdinalIgnoreCase)) recentList.Selected = i;
            }

            PlaceByButton(recentPopup, btnRecent, down);
            OpenPopup(recentPopup, btnRecent);
        }

        void BuildRecentPopup()
        {
            StackPanel sp = new StackPanel();
            sp.Width = 296;

            TextBlock title = Ui.Label("最近读过", Ui.Fg, 14);
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(6, 3, 0, 9);
            sp.Children.Add(title);

            recentList = new VirtualList();
            recentList.RowHeight = 30;
            recentList.TextOf = delegate(int i)
            {
                if (i >= st.Recent.Count) return "";
                try { return Path.GetFileNameWithoutExtension(st.Recent[i].Path); }
                catch { return st.Recent[i].Path; }
            };
            recentList.RightOf = delegate(int i)
            {
                return i < st.Recent.Count ? (st.Recent[i].Progress * 100).ToString("0.0") + "%" : "";
            };
            recentList.ItemClicked += delegate(int i)
            {
                if (i >= st.Recent.Count) return;
                string path = st.Recent[i].Path;
                ClosePopups();
                if (!File.Exists(path))
                {
                    st.Forget(path);
                    ScheduleSave();
                    Message("文件已经不在原来的位置了：\n" + path);
                    return;
                }
                OpenFile(path, true);
            };
            sp.Children.Add(recentList);

            recentEmpty = Ui.Label("还没有阅读记录。", Ui.FgDim, 12);
            recentEmpty.Margin = new Thickness(6, 0, 8, 6);
            sp.Children.Add(recentEmpty);

            recentPopup = MakePopup(sp, new Thickness(8, 8, 6, 8));
        }
    }
}
