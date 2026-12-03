using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using ShapePath = System.Windows.Shapes.Path;

namespace GlassReader
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentProcessId();
    }

    /// <summary>
    /// 主窗口。这个文件管：窗口本身、工具栏、悬停显示/隐藏、打开文件、滚轮和按键。
    /// 设置面板、目录、最近文件这几个弹出面板在 MainWindow.Panels.cs 里。
    /// </summary>
    public partial class MainWindow : Window
    {
        readonly Settings st;
        readonly string startupFile;

        Grid rootGrid;
        TextView view;
        Border bg, topBar, bottomBar;
        ShapePath grip;
        TextBlock fileLabel, percentLabel;
        MiniSlider progressSlider;
        Border btnSettings, btnRecent, btnToc, btnMin, btnClose;
        WrapPanel leftGroup;
        StackPanel rightGroup;
        bool topBarNarrow = false;

        IntPtr hwnd = IntPtr.Zero;
        uint myPid = 0;
        double dpi = 1.0;
        DispatcherTimer hoverTimer, saveTimer;
        bool chromeVisible = false;
        int outsideTicks = 0;
        int modalDepth = 0;
        string currentFile = null;
        string currentName = "";                  // 显示用的名字：EPUB 用书名，其它用文件名

        List<Chapter> chapters = new List<Chapter>();
        int currentChapter = -1;

        WheelHook hook;
        bool hookWanted = false;
        int wheelAccum = 0;
        // 滚轮钩子跑在另一条线程上，不能直接读界面状态；界面线程把它需要的几样东西抄在这里
        volatile int hkMode;
        volatile bool hkTopmost, hkReady;

        // 跳章节、翻页之后先把工具栏收起来（不然会盖住刚翻到的第一行），鼠标动一下再显示
        bool chromeHeld = false;
        Native.POINT chromeHeldAt;

        const string AppName = "GlassReader";

        public MainWindow(string fileFromCommandLine)
        {
            st = Settings.Load();
            startupFile = fileFromCommandLine;

            Title = AppName;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResize;
            ShowInTaskbar = true;                      // 有了托盘图标之后按设置改，见 ApplyTaskbarButton
            MinWidth = 160;
            MinHeight = 60;
            AllowDrop = true;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = Ui.UiFont;
            // 阅读窗口不需要打字：关掉输入法，字母键才能直接当快捷键用
            InputMethod.SetIsInputMethodEnabled(this, false);

            Width = st.Width;
            Height = st.Height;
            if (PositionIsUsable())
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = st.Left;
                Top = st.Top;
            }
            else
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            BuildUi();
            ApplyStyle();
            CreateTray();
            ApplyTaskbarButton();
            ListenForWake();

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closing += delegate { if (hook != null) hook.Shutdown(); SaveAll(); };
            Closed += delegate { RemoveTray(); };
            IsVisibleChanged += delegate { UpdateHook(); };
            LocationChanged += delegate { BoundsChanged(); };
            SizeChanged += delegate { LayoutTopBar(); BoundsChanged(); };
            Activated += delegate { RefreshHook(); };
            Deactivated += delegate { UpdateHook(); };
            StateChanged += delegate { OnStateChanged(); };
            MouseEnter += delegate { if (modalDepth == 0 && !chromeHeld) SetChrome(true); };
            MouseWheel += OnWheel;
            PreviewKeyDown += OnKey;
            DragOver += OnDragOver;
            Drop += OnDrop;
        }

        bool PositionIsUsable()
        {
            if (double.IsNaN(st.Left) || double.IsNaN(st.Top)) return false;
            double l = SystemParameters.VirtualScreenLeft, t = SystemParameters.VirtualScreenTop;
            double r = l + SystemParameters.VirtualScreenWidth, b = t + SystemParameters.VirtualScreenHeight;
            // 至少要有一块露在屏幕里，避免换显示器后窗口“丢了”
            return st.Left + st.Width > l + 60 && st.Left < r - 60 && st.Top > t - 10 && st.Top < b - 40;
        }

        // =====================================================================
        //  界面
        // =====================================================================

        void BuildUi()
        {
            Grid root = new Grid();
            rootGrid = root;
            // 整个窗口矩形铺一层 1/255 的底：肉眼看不见，但保证四个角和边缘都能被鼠标“碰到”
            // （完全透明的像素会让点击穿透到后面的程序）
            root.Background = Ui.BA(1, 0, 0, 0);

            bg = new Border();
            bg.CornerRadius = new CornerRadius(10);
            root.Children.Add(bg);

            view = new TextView();
            view.EmptyHint = "把 TXT 或 EPUB 文件拖到这里\n或者把鼠标移上来，点左上角的文件夹";
            view.PositionChanged += delegate { OnPositionChanged(); };
            view.MouseLeftButtonDown += StartDrag;
            root.Children.Add(view);

            // ---- 顶部工具栏 ----
            WrapPanel left = new WrapPanel();
            left.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(Ui.IconButton(Icons.Open, "打开 TXT / EPUB  Ctrl+O", delegate { OpenDialog(); }));
            btnRecent = Ui.IconButton(Icons.Clock, "最近读过的", delegate { ToggleRecent(); });
            left.Children.Add(btnRecent);
            btnToc = Ui.IconButton(Icons.List, "目录 · 跳转到章节", delegate { ToggleChapters(); });
            left.Children.Add(btnToc);
            left.Children.Add(Ui.Separator());
            left.Children.Add(Ui.Button("A−", "字号减小  Ctrl+−", delegate { SetFontSize(st.FontSize - 1); }));
            left.Children.Add(Ui.Button("A+", "字号增大  Ctrl++", delegate { SetFontSize(st.FontSize + 1); }));
            left.Children.Add(Ui.Separator());
            btnSettings = Ui.IconButton(Icons.Sliders, "设置 · 外观、排版、滚轮和按键", delegate { ToggleSettings(); });
            left.Children.Add(btnSettings);

            leftGroup = left;
            StackPanel right = new StackPanel();
            rightGroup = right;
            right.Orientation = Orientation.Horizontal;
            right.VerticalAlignment = VerticalAlignment.Top;
            btnMin = Ui.IconButton(Icons.Minimize, "最小化  Esc", delegate { HideWindow(); });
            right.Children.Add(btnMin);
            btnClose = Ui.IconButton(Icons.Close, "关闭", delegate { Close(); });
            right.Children.Add(btnClose);

            DockPanel dock = new DockPanel();
            DockPanel.SetDock(right, Dock.Right);
            dock.Children.Add(right);
            dock.Children.Add(left);

            topBar = Ui.Panel(dock, new Thickness(4, 3, 4, 3));
            topBar.VerticalAlignment = VerticalAlignment.Top;
            topBar.Margin = new Thickness(8, 8, 8, 0);
            topBar.MouseLeftButtonDown += StartDrag;
            root.Children.Add(topBar);

            // ---- 底部进度栏 ----
            Grid bottom = new Grid();
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            fileLabel = Ui.Label("未打开文件", Ui.FgDim, 12);
            fileLabel.MaxWidth = 190;
            fileLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            fileLabel.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(fileLabel, 0);
            bottom.Children.Add(fileLabel);

            progressSlider = new MiniSlider();
            Ui.Tip(progressSlider, "拖动跳转到全文任意位置");
            progressSlider.ValueChanged += delegate { view.JumpToProgress(progressSlider.Value); };
            Grid.SetColumn(progressSlider, 1);
            bottom.Children.Add(progressSlider);

            percentLabel = Ui.Label("0.0%", Ui.Fg, 12);
            percentLabel.Margin = new Thickness(8, 0, 0, 0);
            percentLabel.MinWidth = 42;
            percentLabel.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(percentLabel, 2);
            bottom.Children.Add(percentLabel);

            bottomBar = Ui.Panel(bottom, new Thickness(12, 2, 12, 2));
            bottomBar.VerticalAlignment = VerticalAlignment.Bottom;
            bottomBar.Margin = new Thickness(8, 0, 18, 8);
            bottomBar.MouseLeftButtonDown += StartDrag;
            root.Children.Add(bottomBar);

            // ---- 右下角缩放手柄（只是提示，真正的缩放由窗口边缘命中测试完成）----
            grip = new ShapePath();
            grip.Data = Geometry.Parse("M 11,1 L 11,11 L 1,11 Z");
            grip.Fill = Ui.BA(0xB0, 0xC8, 0xC8, 0xC8);
            grip.HorizontalAlignment = HorizontalAlignment.Right;
            grip.VerticalAlignment = VerticalAlignment.Bottom;
            grip.Margin = new Thickness(0, 0, 3, 3);
            grip.IsHitTestVisible = false;
            root.Children.Add(grip);

            topBar.Opacity = 0; topBar.IsHitTestVisible = false;
            bottomBar.Opacity = 0; bottomBar.IsHitTestVisible = false;
            grip.Opacity = 0;

            Content = root;
        }

        /// <summary>窗口很窄时，把右侧的“最小化/关闭”并到左边一起折行，工具栏能少占一行。</summary>
        void LayoutTopBar()
        {
            if (fileLabel != null && ActualWidth > 0) fileLabel.MaxWidth = Math.Max(48, Math.Min(220, ActualWidth * 0.36));
            if (leftGroup == null || rightGroup == null) return;
            bool narrow = ActualWidth > 0 && ActualWidth < 330;
            if (narrow == topBarNarrow) return;
            topBarNarrow = narrow;
            Panel source = narrow ? (Panel)rightGroup : leftGroup;
            Panel target = narrow ? (Panel)leftGroup : rightGroup;
            UIElement[] move = { btnMin, btnClose };
            foreach (UIElement el in move) source.Children.Remove(el);
            foreach (UIElement el in move) target.Children.Add(el);
        }

        /// <summary>鼠标移入显示工具栏，移开只剩正文。</summary>
        void SetChrome(bool show)
        {
            if (show) outsideTicks = 0;
            if (chromeVisible == show) return;
            chromeVisible = show;
            Fade(topBar, show, true);
            Fade(bottomBar, show, true);
            Fade(grip, show, false);
            if (!show) ClosePopups();
        }

        /// <summary>
        /// 暂时收起工具栏，直到鼠标挪动一小段距离。
        /// 用在翻页、跳章节之后：鼠标还停在窗口上，但这时想看的是正文，工具栏会盖住顶上那一行。
        /// 有面板开着（比如正在调设置）时不收，除非 force。
        /// </summary>
        void HoldChrome(bool force)
        {
            if (!chromeVisible) return;
            if (!force && AnyPopupOpen()) return;
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return;
            chromeHeld = true;
            chromeHeldAt = p;
            SetChrome(false);
        }

        static void Fade(UIElement el, bool show, bool hitTest)
        {
            if (hitTest) el.IsHitTestVisible = show;
            DoubleAnimation a = new DoubleAnimation(show ? 1.0 : 0.0, TimeSpan.FromMilliseconds(show ? 110 : 200));
            el.BeginAnimation(UIElement.OpacityProperty, a);
        }

        void HoverTick(object sender, EventArgs e)
        {
            if (hwnd == IntPtr.Zero || modalDepth > 0) return;
            if (!WindowShown)
            {
                if (chromeVisible) SetChrome(false);
                return;
            }

            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return;

            if (chromeHeld)
            {
                int still = (int)Math.Round(10 * CurrentScale());
                if (Math.Abs(p.X - chromeHeldAt.X) <= still && Math.Abs(p.Y - chromeHeldAt.Y) <= still) return;
                chromeHeld = false;
            }

            // 鼠标底下是不是阅读器自己的窗口：阅读窗口本身，或者它弹出的面板。
            // 面板四周那圈投影也算——它属于面板的窗口，只是面板里的控件感觉不到鼠标在上面；
            // 以前只问控件，鼠标停在投影上就被当成“离开了”，面板会在 0.3 秒后自己关掉。
            bool over = false;
            IntPtr w = Native.WindowFromPoint(p);
            if (w != IntPtr.Zero)
            {
                if (Native.GetAncestor(w, 2) == hwnd)
                {
                    over = true;
                }
                else
                {
                    uint pid;
                    Native.GetWindowThreadProcessId(w, out pid);
                    over = pid == myPid;
                }
            }
            if (!over) over = AnyPopupHovered();

            if (over)
            {
                SetChrome(true);
            }
            else if (chromeVisible)
            {
                bool buttonDown = (Native.GetAsyncKeyState(1) & 0x8000) != 0;
                if (buttonDown || Mouse.Captured != null) return;      // 正在拖动窗口、缩放或拖滑块
                if (capturing >= 0) return;                            // 正在等用户按下新的快捷键
                outsideTicks++;
                if (outsideTicks >= 3) SetChrome(false);
            }
        }

        // =====================================================================
        //  样式应用
        // =====================================================================

        void ApplyStyle()
        {
            FontFamily ff;
            try { ff = new FontFamily(st.FontFamily + ", Microsoft YaHei, SimSun, Segoe UI"); }
            catch { ff = new FontFamily("Microsoft YaHei, SimSun, Segoe UI"); }
            Typeface tf = new Typeface(ff, FontStyles.Normal, st.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);

            SolidColorBrush text = new SolidColorBrush(st.TextColor);
            text.Freeze();
            view.SetStyle(tf, st.FontSize, text, st.LineSpacing, st.ParaSpacing, st.Margin, st.Indent);

            if (st.Shadow)
            {
                double lum = 0.299 * st.TextColor.R + 0.587 * st.TextColor.G + 0.114 * st.TextColor.B;
                DropShadowEffect fx = new DropShadowEffect();
                fx.Color = lum > 140 ? Colors.Black : Colors.White;
                fx.BlurRadius = 4;
                fx.ShadowDepth = 1;
                fx.Opacity = 1;
                view.Effect = fx;
            }
            else
            {
                view.Effect = null;
            }

            int a = (int)Math.Round(st.BackOpacity * 2.55);
            if (a < 0) a = 0;
            if (a > 255) a = 255;
            SolidColorBrush back = new SolidColorBrush(Color.FromArgb((byte)a, st.BackColor.R, st.BackColor.G, st.BackColor.B));
            back.Freeze();
            bg.Background = back;

            if (Topmost != st.Topmost) Topmost = st.Topmost;
            RefreshControls();
        }

        void Changed()
        {
            ApplyStyle();
            ScheduleSave();
        }

        void SetFontSize(double size)
        {
            st.FontSize = Math.Max(8, Math.Min(96, Math.Round(size)));
            Changed();
        }

        // =====================================================================
        //  打开 / 导入
        // =====================================================================

        static readonly string[] BinaryExt =
        {
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".mobi", ".azw", ".azw3", ".kfx", ".djvu",
            ".zip", ".rar", ".7z", ".exe", ".dll", ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".mp3", ".mp4"
        };

        void OpenDialog()
        {
            ClosePopups();
            modalDepth++;
            UpdateHook();
            try
            {
                Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
                dlg.Title = "打开";
                dlg.Filter = "文本和电子书|*.txt;*.epub;*.text;*.md;*.log;*.lrc;*.srt;*.csv;*.json;*.xml;*.ini" +
                             "|EPUB 电子书|*.epub|文本文件|*.txt;*.text;*.md;*.log;*.lrc;*.srt;*.csv;*.json;*.xml;*.ini|所有文件|*.*";
                try
                {
                    if (!string.IsNullOrEmpty(currentFile)) dlg.InitialDirectory = Path.GetDirectoryName(currentFile);
                }
                catch { }
                bool? ok = dlg.ShowDialog(this);
                if (ok == true) OpenFile(dlg.FileName, true);
            }
            finally { modalDepth--; UpdateHook(); }
        }

        void OpenFile(string path, bool restorePosition)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { path = Path.GetFullPath(path); } catch { }
            string ext = "";
            try { ext = Path.GetExtension(path).ToLowerInvariant(); } catch { }
            if (Array.IndexOf(BinaryExt, ext) >= 0)
            {
                Message("目前支持纯文本（txt、md、log 等）和 EPUB 电子书，不支持 " + ext + " 格式。");
                return;
            }

            bool epub = ext == ".epub";
            List<string> paras;
            List<Chapter> found = null;
            string bookTitle = "";
            try
            {
                if (epub)
                {
                    EpubLoader.Book book = EpubLoader.Load(path);
                    paras = book.Paragraphs;
                    found = book.Chapters;                 // 书自带的目录
                    bookTitle = book.Title;
                }
                else
                {
                    paras = TextLoader.LoadFile(path);
                }
            }
            catch (EpubException ex)
            {
                Message("打不开这本 EPUB：\n" + path + "\n\n" + ex.Message);
                return;
            }
            catch (Exception ex)
            {
                st.Forget(path);
                Message("打不开这个文件：\n" + path + "\n\n" + ex.Message);
                return;
            }
            if (paras.Count == 0)
            {
                Message(epub
                    ? "这本 EPUB 里没有可以显示的文字（可能是漫画、扫描版，或者版式固定的图文书）：\n" + path
                    : "这个文件里没有可显示的文字：\n" + path);
                return;
            }

            RememberPosition();
            ClosePopups();
            currentFile = path;
            currentName = bookTitle;
            if (currentName.Length == 0)
            {
                try { currentName = Path.GetFileNameWithoutExtension(path); } catch { currentName = path; }
            }
            if (found != null)
            {
                chapters = found;
            }
            else
            {
                try { chapters = ChapterFinder.Find(paras); }
                catch { chapters = new List<Chapter>(); }
            }
            currentChapter = -2;                       // 强制刷新底部的章节名
            RecentItem r = restorePosition ? st.Find(path) : null;
            view.SetContent(paras, r != null ? r.Paragraph : 0, r != null ? r.Fraction : 0);

            Title = currentName + " - " + AppName;
            RememberPosition();
            ScheduleSave();
            UpdateHook();
        }

        void ImportText(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return;
            string path = Path.Combine(Settings.DataDir, "拖入的文字.txt");
            File.WriteAllText(path, text, new UTF8Encoding(true));
            st.Forget(path);
            if (string.Equals(currentFile, path, StringComparison.OrdinalIgnoreCase)) currentFile = null;
            OpenFile(path, false);
        }

        void OnDragOver(object sender, DragEventArgs e)
        {
            bool ok = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText);
            e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        void OnDrop(object sender, DragEventArgs e)
        {
            try
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0) OpenFile(files[0], true);
                }
                else if (e.Data.GetDataPresent(DataFormats.UnicodeText))
                {
                    ImportText(e.Data.GetData(DataFormats.UnicodeText) as string);
                }
            }
            catch (Exception ex) { Message("导入失败：" + ex.Message); }
            e.Handled = true;
        }

        // =====================================================================
        //  阅读位置、章节、保存
        // =====================================================================

        void OnPositionChanged()
        {
            double p = view.Progress;
            if (progressSlider != null && !progressSlider.IsDragging) progressSlider.Value = p;
            if (percentLabel != null) percentLabel.Text = (p * 100).ToString("0.0") + "%";

            int c = ChapterFinder.IndexAt(chapters, view.TopIndex);
            if (c != currentChapter)
            {
                currentChapter = c;
                UpdateTitleLabel();
                SyncChapterPanel();
            }
            ScheduleSave();
        }

        /// <summary>底部左侧：有章节时显示当前章节名，否则显示文件名。</summary>
        void UpdateTitleLabel()
        {
            if (fileLabel == null) return;
            if (currentFile == null)
            {
                fileLabel.Text = "未打开文件";
                fileLabel.ToolTip = null;
                return;
            }
            string name = currentName;
            string chapter = null;
            if (currentChapter >= 0 && currentChapter < chapters.Count)
            {
                Chapter ch = chapters[currentChapter];
                if (!(currentChapter == 0 && ch.Title == "开头")) chapter = ch.Title;
            }
            fileLabel.Text = chapter ?? name;
            Ui.Tip(fileLabel, chapter != null ? name + "\n" + chapter + "\n" + currentFile : currentFile);
        }

        void JumpToChapter(int index)
        {
            if (index < 0 || index >= chapters.Count) return;
            view.JumpToParagraph(chapters[index].Paragraph);
        }

        /// <summary>上一章 / 下一章。读到一章中间时按“上一章”，先回到本章开头。</summary>
        void StepChapter(int dir)
        {
            if (chapters.Count == 0) return;
            int cur = ChapterFinder.IndexAt(chapters, view.TopIndex);
            int target;
            if (dir < 0)
            {
                bool atStart = view.TopIndex == chapters[cur].Paragraph && view.AtParagraphStart;
                target = atStart ? cur - 1 : cur;
            }
            else
            {
                target = cur + 1;
            }
            JumpToChapter(target);
        }

        void RememberPosition()
        {
            if (currentFile == null || view.Count == 0) return;
            st.Remember(currentFile, view.TopIndex, view.TopFraction, view.Progress);
        }

        void CaptureBounds()
        {
            if (!IsLoaded || WindowState != WindowState.Normal) return;
            if (double.IsNaN(Left) || double.IsNaN(Top) || ActualWidth < 1 || ActualHeight < 1) return;
            st.Left = Left;
            st.Top = Top;
            st.Width = ActualWidth;
            st.Height = ActualHeight;
        }

        void BoundsChanged()
        {
            if (!IsLoaded || WindowState != WindowState.Normal) return;
            ScheduleSave();
        }

        void ScheduleSave()
        {
            if (saveTimer == null) return;
            saveTimer.Stop();
            saveTimer.Start();
        }

        void SaveAll()
        {
            if (saveTimer != null) saveTimer.Stop();
            CaptureBounds();
            RememberPosition();
            st.Save();
        }

        // =====================================================================
        //  窗口行为：拖动、缩放
        // =====================================================================

        void OnSourceInitialized(object sender, EventArgs e)
        {
            hwnd = new WindowInteropHelper(this).Handle;
            myPid = Native.GetCurrentProcessId();
            HwndSource src = HwndSource.FromHwnd(hwnd);
            if (src != null)
            {
                src.AddHook(WndProc);
                if (src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
            }
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            saveTimer = new DispatcherTimer();
            saveTimer.Interval = TimeSpan.FromMilliseconds(1200);
            saveTimer.Tick += delegate { saveTimer.Stop(); CaptureBounds(); RememberPosition(); st.Save(); };

            hoverTimer = new DispatcherTimer();
            hoverTimer.Interval = TimeSpan.FromMilliseconds(100);
            hoverTimer.Tick += HoverTick;
            hoverTimer.Start();

            hook = new WheelHook();
            hook.Wheel = OnHookWheel;
            UpdateHook();

            string file = startupFile;
            if (string.IsNullOrEmpty(file) && !string.IsNullOrEmpty(st.LastFile) && File.Exists(st.LastFile)) file = st.LastFile;
            if (!string.IsNullOrEmpty(file)) OpenFile(file, true);
        }

        /// <summary>当前显示器的缩放比例（1.0 = 100%）。窗口拖到另一块缩放不同的显示器后仍然准确。</summary>
        double CurrentScale()
        {
            try
            {
                HwndSource src = hwnd == IntPtr.Zero ? null : HwndSource.FromHwnd(hwnd);
                if (src != null && src.CompositionTarget != null) return src.CompositionTarget.TransformToDevice.M11;
            }
            catch { }
            return dpi;
        }

        /// <summary>无边框窗口没有系统边框可拖，这里告诉系统：窗口四周几像素就是“边框”。</summary>
        IntPtr WndProc(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_NCHITTEST = 0x0084;
            if (msg != WM_NCHITTEST || WindowState != WindowState.Normal) return IntPtr.Zero;

            int lp = unchecked((int)lParam.ToInt64());
            int x = (short)(lp & 0xFFFF);
            int y = (short)((lp >> 16) & 0xFFFF);
            Native.RECT r;
            if (!Native.GetWindowRect(h, out r)) return IntPtr.Zero;

            double scale = CurrentScale();
            int edge = (int)Math.Round(6 * scale);
            int corner = (int)Math.Round(16 * scale);
            bool L = x < r.Left + edge, R = x >= r.Right - edge, T = y < r.Top + edge, B = y >= r.Bottom - edge;
            bool cl = x < r.Left + corner, cr = x >= r.Right - corner, ct = y < r.Top + corner, cb = y >= r.Bottom - corner;

            int hit = 0;
            if ((T && cl) || (L && ct)) hit = 13;           // HTTOPLEFT
            else if ((T && cr) || (R && ct)) hit = 14;      // HTTOPRIGHT
            else if ((B && cl) || (L && cb)) hit = 16;      // HTBOTTOMLEFT
            else if ((B && cr) || (R && cb)) hit = 17;      // HTBOTTOMRIGHT
            else if (L) hit = 10;                           // HTLEFT
            else if (R) hit = 11;                           // HTRIGHT
            else if (T) hit = 12;                           // HTTOP
            else if (B) hit = 15;                           // HTBOTTOM

            if (hit == 0) return IntPtr.Zero;
            handled = true;
            return new IntPtr(hit);
        }

        void StartDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            ClosePopups();
            try { DragMove(); } catch { }
        }

        // =====================================================================
        //  滚轮
        // =====================================================================

        void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
                SetFontSize(st.FontSize + (e.Delta > 0 ? 1 : -1));
            else
            {
                DoWheel(e.Delta);
                HoldChrome(false);
            }
            e.Handled = true;
        }

        /// <summary>滚轮转了 delta（一格 = ±120，向下为负）。按设置滚动若干行，或者翻一整页。</summary>
        void DoWheel(int delta)
        {
            if (delta == 0) return;
            if (st.WheelMode == 1)
            {
                // 触控板和高精度滚轮一格会分成很多小份发过来：攒够一格再翻页
                if ((wheelAccum > 0) != (delta > 0)) wheelAccum = 0;
                wheelAccum += delta;
                while (wheelAccum >= 120) { view.ScrollPages(-1); wheelAccum -= 120; }
                while (wheelAccum <= -120) { view.ScrollPages(1); wheelAccum += 120; }
            }
            else
            {
                view.ScrollLines(-delta / 120.0 * st.WheelLines);
            }
        }

        /// <summary>
        /// 全局滚轮钩子问：这一下滚轮归阅读器吗？（在钩子线程上调用，只能读上面那几个 hk 开头的状态）
        /// 鼠标就在阅读器自己的窗口上时不插手（走正常流程）；否则按设置决定，归阅读器就翻页并拦下来。
        /// </summary>
        bool OnHookWheel(Native.POINT pt, int delta)
        {
            int mode = hkMode;
            if (mode == 0 || !hkReady || hwnd == IntPtr.Zero) return false;

            IntPtr under = Native.WindowFromPoint(pt);
            if (under != IntPtr.Zero)
            {
                uint pid;
                Native.GetWindowThreadProcessId(under, out pid);
                if (pid == myPid) return false;
            }

            bool front = Native.GetForegroundWindow() == hwnd;
            if (!front && !(mode == 2 && hkTopmost)) return false;
            if ((Native.GetAsyncKeyState(0x11) & 0x8000) != 0) return false;     // Ctrl+滚轮留给别的程序（缩放）

            Dispatcher.BeginInvoke(new Action(delegate { DoWheel(delta); }));
            return true;
        }

        /// <summary>按设置安装或卸载滚轮钩子：用不到的时候不装。设置、窗口状态一变就调用它。</summary>
        void UpdateHook()
        {
            if (hook == null) return;
            bool shown = WindowShown;
            hkMode = st.GlobalWheel;
            hkTopmost = st.Topmost;
            hkReady = shown && modalDepth == 0 && view.Count > 0;

            bool want;
            if (st.GlobalWheel == 2) want = shown && (st.Topmost || IsActive);
            else if (st.GlobalWheel == 1) want = shown && IsActive;
            else want = false;
            if (want == hookWanted) return;
            hookWanted = want;
            if (want) hook.Install(); else hook.Uninstall();
        }

        /// <summary>窗口被激活时重装一次：万一系统把钩子摘掉了，这里能自动恢复。</summary>
        void RefreshHook()
        {
            if (hook == null) return;
            bool was = hookWanted;
            UpdateHook();
            if (was && hookWanted) hook.Reinstall();
        }

        // =====================================================================
        //  键盘
        // =====================================================================

        static bool IsModifierKey(Key k)
        {
            return k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftShift || k == Key.RightShift ||
                   k == Key.LeftAlt || k == Key.RightAlt || k == Key.LWin || k == Key.RWin || k == Key.System ||
                   k == Key.ImeProcessed || k == Key.None || k == Key.Capital || k == Key.NumLock || k == Key.Scroll;
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            Key key = e.Key;
            if (key == Key.System) key = e.SystemKey;
            else if (key == Key.ImeProcessed) key = e.ImeProcessedKey;

            ModifierKeys mods = Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift);

            // 设置面板里正在等用户给某个操作指定新按键
            if (capturing >= 0)
            {
                e.Handled = true;
                if (IsModifierKey(key)) return;
                if (key == Key.Escape && mods == ModifierKeys.None) { StopCapture(); return; }
                AssignKey(capturing, new KeyCombo(mods, key));
                return;
            }

            if (IsModifierKey(key)) return;

            int action = st.ActionFor(new KeyCombo(mods, key));
            if (action >= 0)
            {
                RunAction(action);
                HoldChrome(false);
                e.Handled = true;
                return;
            }

            bool ctrl = mods == ModifierKeys.Control;
            bool shift = mods == ModifierKeys.Shift;
            bool plain = mods == ModifierKeys.None;
            bool done = true;

            if (ctrl)
            {
                switch (key)
                {
                    case Key.O: OpenDialog(); break;
                    case Key.OemPlus: case Key.Add: SetFontSize(st.FontSize + 1); break;
                    case Key.OemMinus: case Key.Subtract: SetFontSize(st.FontSize - 1); break;
                    case Key.Home: view.ScrollToStart(); break;
                    case Key.End: view.ScrollToEnd(); break;
                    default: done = false; break;
                }
            }
            else if (plain || shift)
            {
                switch (key)
                {
                    case Key.Right: if (plain) { view.ScrollPages(1); HoldChrome(false); } else done = false; break;
                    case Key.Left: if (plain) { view.ScrollPages(-1); HoldChrome(false); } else done = false; break;
                    case Key.Space: view.ScrollPages(shift ? -1 : 1); HoldChrome(false); break;
                    case Key.Home: if (plain) view.ScrollToStart(); else done = false; break;
                    case Key.End: if (plain) view.ScrollToEnd(); else done = false; break;
                    case Key.Escape: if (plain) HideWindow(); else done = false; break;
                    default: done = false; break;
                }
            }
            else
            {
                done = false;
            }
            if (done) e.Handled = true;
        }

        void RunAction(int action)
        {
            switch (action)
            {
                case Settings.ActLineUp: view.ScrollLines(-st.KeyLines); break;
                case Settings.ActLineDown: view.ScrollLines(st.KeyLines); break;
                case Settings.ActPageUp: view.ScrollPages(-1); break;
                case Settings.ActPageDown: view.ScrollPages(1); break;
                case Settings.ActPrevChapter: StepChapter(-1); break;
                case Settings.ActNextChapter: StepChapter(1); break;
            }
        }

        void Message(string text)
        {
            modalDepth++;
            UpdateHook();
            try { MessageBox.Show(this, text, AppName, MessageBoxButton.OK, MessageBoxImage.Information); }
            catch { }
            finally { modalDepth--; UpdateHook(); }
        }
    }
}
