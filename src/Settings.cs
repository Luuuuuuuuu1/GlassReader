using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Input;
using System.Windows.Media;

namespace GlassReader
{
    /// <summary>最近打开的文件及其阅读位置。</summary>
    public class RecentItem
    {
        public string Path;
        public int Paragraph;      // 顶部段落序号
        public double Fraction;    // 顶部段落内已滚过的比例 0..1
        public double Progress;    // 全文进度 0..1（仅用于显示）
    }

    /// <summary>一个按键组合，比如 “↓” 或 “Ctrl+→”。</summary>
    public struct KeyCombo
    {
        public ModifierKeys Mods;
        public Key Key;

        public KeyCombo(ModifierKeys mods, Key key) { Mods = mods; Key = key; }

        public bool Same(KeyCombo o) { return Key == o.Key && Mods == o.Mods; }

        /// <summary>读配置文件里的写法，例如 “Ctrl+Shift+J”。看不懂就用 fallback。</summary>
        public static KeyCombo Parse(string s, KeyCombo fallback)
        {
            if (s == null) return fallback;
            string[] parts = s.Trim().Split('+');
            if (parts.Length == 0 || parts[parts.Length - 1].Trim().Length == 0) return fallback;
            ModifierKeys m = ModifierKeys.None;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                switch (parts[i].Trim().ToLowerInvariant())
                {
                    case "ctrl": m |= ModifierKeys.Control; break;
                    case "alt": m |= ModifierKeys.Alt; break;
                    case "shift": m |= ModifierKeys.Shift; break;
                    default: return fallback;
                }
            }
            Key k;
            try { k = (Key)Enum.Parse(typeof(Key), parts[parts.Length - 1].Trim(), true); }
            catch { return fallback; }
            if (k == Key.None) return fallback;
            return new KeyCombo(m, k);
        }

        public string Store()
        {
            return Prefix("Ctrl+", "Alt+", "Shift+") + Key.ToString();
        }

        /// <summary>显示在键帽上的名字。</summary>
        public string Display()
        {
            return Prefix("Ctrl + ", "Alt + ", "Shift + ") + KeyName(Key);
        }

        string Prefix(string ctrl, string alt, string shift)
        {
            string p = "";
            if ((Mods & ModifierKeys.Control) != 0) p += ctrl;
            if ((Mods & ModifierKeys.Alt) != 0) p += alt;
            if ((Mods & ModifierKeys.Shift) != 0) p += shift;
            return p;
        }

        static string KeyName(Key k)
        {
            if (k >= Key.A && k <= Key.Z) return ((char)('A' + (k - Key.A))).ToString();
            if (k >= Key.D0 && k <= Key.D9) return ((char)('0' + (k - Key.D0))).ToString();
            if (k >= Key.NumPad0 && k <= Key.NumPad9) return "小键盘 " + (char)('0' + (k - Key.NumPad0));
            switch (k)
            {
                case Key.Up: return "↑";
                case Key.Down: return "↓";
                case Key.Left: return "←";
                case Key.Right: return "→";
                case Key.PageUp: return "PgUp";
                case Key.PageDown: return "PgDn";
                case Key.Space: return "空格";
                case Key.Return: return "Enter";
                case Key.Back: return "退格";
                case Key.Tab: return "Tab";
                case Key.Insert: return "Ins";
                case Key.Delete: return "Del";
                case Key.OemPlus: return "=";
                case Key.OemMinus: return "-";
                case Key.OemComma: return ",";
                case Key.OemPeriod: return ".";
                case Key.OemQuestion: return "/";
                case Key.OemSemicolon: return ";";
                case Key.OemQuotes: return "'";
                case Key.OemOpenBrackets: return "[";
                case Key.OemCloseBrackets: return "]";
                case Key.OemPipe: return "\\";
                case Key.OemTilde: return "`";
                case Key.Add: return "小键盘 +";
                case Key.Subtract: return "小键盘 -";
                case Key.Multiply: return "小键盘 *";
                case Key.Divide: return "小键盘 /";
                case Key.Decimal: return "小键盘 .";
                default: return k.ToString();
            }
        }
    }

    /// <summary>所有可调选项。保存为 exe 同目录下的 GlassReader.ini（不可写时退到 %AppData%）。</summary>
    public class Settings
    {
        public double Left = double.NaN, Top = double.NaN, Width = 560, Height = 380;

        public string FontFamily = "Microsoft YaHei";
        public double FontSize = 18;
        public bool Bold = false;
        public Color TextColor = Color.FromRgb(0xE8, 0xE6, 0xE0);

        public Color BackColor = Color.FromRgb(0x1E, 0x1F, 0x22);
        public int BackOpacity = 85;          // 背景不透明度 0..100，0 = 完全透明

        public double LineSpacing = 1.7;      // 行距（字号的倍数）
        public double ParaSpacing = 0.6;      // 段距（字号的倍数）
        public double Margin = 22;            // 左右页边距（像素）
        public bool Indent = false;           // 首行缩进两格
        public bool Shadow = false;           // 文字阴影（透明背景下更易读）
        public bool Topmost = true;           // 窗口置顶
        public bool ShowInTaskbar = false;    // 在任务栏显示按钮；关掉后只留托盘图标

        public int WheelMode = 0;             // 滚轮每格：0 = 滚动若干行，1 = 翻一整页
        public int WheelLines = 3;            // 滚轮每格滚动的行数
        public int KeyLines = 1;              // “向上/向下滚动”键每按一次滚动的行数
        public int GlobalWheel = 1;           // 鼠标不在窗口上时滚轮是否翻页：0 = 否，1 = 阅读窗口在最前时，2 = 始终

        // 可以自定义的按键
        public const int ActLineUp = 0, ActLineDown = 1, ActPageUp = 2, ActPageDown = 3, ActPrevChapter = 4, ActNextChapter = 5;
        public const int ActionCount = 6;
        static readonly string[] ActionIds = { "KeyLineUp", "KeyLineDown", "KeyPageUp", "KeyPageDown", "KeyPrevChapter", "KeyNextChapter" };
        public KeyCombo[] Keys = DefaultKeys();

        public static KeyCombo[] DefaultKeys()
        {
            return new KeyCombo[]
            {
                new KeyCombo(ModifierKeys.None, Key.Up),
                new KeyCombo(ModifierKeys.None, Key.Down),
                new KeyCombo(ModifierKeys.None, Key.PageUp),
                new KeyCombo(ModifierKeys.None, Key.PageDown),
                new KeyCombo(ModifierKeys.Control, Key.Left),
                new KeyCombo(ModifierKeys.Control, Key.Right)
            };
        }

        /// <summary>这个按键组合绑定了哪个操作（先看自定义的，再看默认的）；都不是返回 -1。</summary>
        public int ActionFor(KeyCombo combo)
        {
            for (int i = 0; i < ActionCount; i++)
                if (Keys[i].Same(combo)) return i;
            KeyCombo[] def = DefaultKeys();
            for (int i = 0; i < ActionCount; i++)
                if (def[i].Same(combo)) return i;
            return -1;
        }

        public string LastFile = "";
        public List<RecentItem> Recent = new List<RecentItem>();

        const string FileName = "GlassReader.ini";
        const int MaxRecent = 12;

        static string PortablePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName); }
        }

        /// <summary>数据目录：%AppData%\GlassReader（存放拖进来的文字和备用配置）。</summary>
        public static string DataDir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GlassReader");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        static string RoamingPath { get { return Path.Combine(DataDir, FileName); } }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                string path = File.Exists(PortablePath) ? PortablePath : RoamingPath;
                if (!File.Exists(path)) return s;
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim();
                    string v = raw.Substring(eq + 1);
                    try { s.Apply(k, v); } catch { }
                }
            }
            catch { }
            s.Sanitize();
            return s;
        }

        void Apply(string k, string v)
        {
            switch (k)
            {
                case "Left": Left = D(v); break;
                case "Top": Top = D(v); break;
                case "Width": Width = D(v); break;
                case "Height": Height = D(v); break;
                case "FontFamily": if (v.Trim().Length > 0) FontFamily = v.Trim(); break;
                case "FontSize": FontSize = D(v); break;
                case "Bold": Bold = v == "1"; break;
                case "TextColor": TextColor = ParseColor(v, TextColor); break;
                case "BackColor": BackColor = ParseColor(v, BackColor); break;
                case "BackOpacity": BackOpacity = (int)D(v); break;
                case "LineSpacing": LineSpacing = D(v); break;
                case "ParaSpacing": ParaSpacing = D(v); break;
                case "Margin": Margin = D(v); break;
                case "Indent": Indent = v == "1"; break;
                case "Shadow": Shadow = v == "1"; break;
                case "Topmost": Topmost = v == "1"; break;
                case "ShowInTaskbar": ShowInTaskbar = v == "1"; break;
                case "WheelMode": WheelMode = (int)D(v); break;
                case "WheelLines": WheelLines = (int)D(v); break;
                case "KeyLines": KeyLines = (int)D(v); break;
                case "GlobalWheel": GlobalWheel = (int)D(v); break;
                case "LastFile": LastFile = v; break;
                case "Recent":
                    {
                        // Recent=段落|段内比例|全文进度|路径
                        string[] p = v.Split(new char[] { '|' }, 4);
                        if (p.Length == 4 && p[3].Length > 0)
                        {
                            RecentItem r = new RecentItem();
                            r.Paragraph = (int)D(p[0]);
                            r.Fraction = D(p[1]);
                            r.Progress = D(p[2]);
                            r.Path = p[3];
                            Recent.Add(r);
                        }
                        break;
                    }
                default:
                    {
                        int a = Array.IndexOf(ActionIds, k);
                        if (a >= 0) Keys[a] = KeyCombo.Parse(v, Keys[a]);
                        break;
                    }
            }
        }

        void Sanitize()
        {
            if (!(Width >= 160)) Width = 560;
            if (!(Height >= 60)) Height = 380;
            FontSize = Clamp(FontSize, 8, 96, 18);
            BackOpacity = (int)Clamp(BackOpacity, 0, 100, 85);
            LineSpacing = Clamp(LineSpacing, 1.0, 3.0, 1.7);
            ParaSpacing = Clamp(ParaSpacing, 0, 3.0, 0.6);
            Margin = Clamp(Margin, 0, 120, 22);
            if (WheelMode != 1) WheelMode = 0;
            WheelLines = (int)Clamp(WheelLines, 1, 10, 3);
            KeyLines = (int)Clamp(KeyLines, 1, 10, 1);
            if (GlobalWheel < 0 || GlobalWheel > 2) GlobalWheel = 1;
        }

        static double Clamp(double v, double lo, double hi, double fallback)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return fallback;
            return v < lo ? lo : (v > hi ? hi : v);
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; GlassReader 设置文件，可以直接删除来恢复默认");
            Line(sb, "Left", F(Left)); Line(sb, "Top", F(Top));
            Line(sb, "Width", F(Width)); Line(sb, "Height", F(Height));
            Line(sb, "FontFamily", FontFamily);
            Line(sb, "FontSize", F(FontSize));
            Line(sb, "Bold", Bold ? "1" : "0");
            Line(sb, "TextColor", ColorToHex(TextColor));
            Line(sb, "BackColor", ColorToHex(BackColor));
            Line(sb, "BackOpacity", BackOpacity.ToString(CultureInfo.InvariantCulture));
            Line(sb, "LineSpacing", F(LineSpacing));
            Line(sb, "ParaSpacing", F(ParaSpacing));
            Line(sb, "Margin", F(Margin));
            Line(sb, "Indent", Indent ? "1" : "0");
            Line(sb, "Shadow", Shadow ? "1" : "0");
            Line(sb, "Topmost", Topmost ? "1" : "0");
            Line(sb, "ShowInTaskbar", ShowInTaskbar ? "1" : "0");
            Line(sb, "WheelMode", WheelMode.ToString(CultureInfo.InvariantCulture));
            Line(sb, "WheelLines", WheelLines.ToString(CultureInfo.InvariantCulture));
            Line(sb, "KeyLines", KeyLines.ToString(CultureInfo.InvariantCulture));
            Line(sb, "GlobalWheel", GlobalWheel.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < ActionCount; i++) Line(sb, ActionIds[i], Keys[i].Store());
            Line(sb, "LastFile", LastFile ?? "");
            foreach (RecentItem r in Recent)
                Line(sb, "Recent", r.Paragraph.ToString(CultureInfo.InvariantCulture) + "|" + F(r.Fraction) + "|" + F(r.Progress) + "|" + r.Path);

            string text = sb.ToString();
            try { File.WriteAllText(PortablePath, text, Encoding.UTF8); return; }
            catch { }
            try { File.WriteAllText(RoamingPath, text, Encoding.UTF8); }
            catch { }
        }

        /// <summary>记录某个文件的阅读位置，并把它放到最近列表首位。</summary>
        public void Remember(string path, int paragraph, double fraction, double progress)
        {
            if (string.IsNullOrEmpty(path)) return;
            RecentItem item = null;
            for (int i = 0; i < Recent.Count; i++)
            {
                if (string.Equals(Recent[i].Path, path, StringComparison.OrdinalIgnoreCase))
                {
                    item = Recent[i];
                    Recent.RemoveAt(i);
                    break;
                }
            }
            if (item == null) { item = new RecentItem(); item.Path = path; }
            item.Paragraph = paragraph;
            item.Fraction = fraction;
            item.Progress = progress;
            Recent.Insert(0, item);
            while (Recent.Count > MaxRecent) Recent.RemoveAt(Recent.Count - 1);
            LastFile = path;
        }

        public RecentItem Find(string path)
        {
            foreach (RecentItem r in Recent)
                if (string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase)) return r;
            return null;
        }

        public void Forget(string path)
        {
            for (int i = Recent.Count - 1; i >= 0; i--)
                if (string.Equals(Recent[i].Path, path, StringComparison.OrdinalIgnoreCase)) Recent.RemoveAt(i);
        }

        // ---- 小工具 ----

        static void Line(StringBuilder sb, string k, string v) { sb.Append(k).Append('=').AppendLine(v); }

        static string F(double v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }

        static double D(string v)
        {
            double d;
            if (double.TryParse(v.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return double.NaN;
        }

        public static string ColorToHex(Color c)
        {
            return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        public static Color ParseColor(string v, Color fallback)
        {
            v = v.Trim().TrimStart('#');
            if (v.Length == 8) v = v.Substring(2);   // 忽略 AARRGGBB 里的 AA
            if (v.Length != 6) return fallback;
            int n;
            if (!int.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n)) return fallback;
            return Color.FromRgb((byte)((n >> 16) & 0xFF), (byte)((n >> 8) & 0xFF), (byte)(n & 0xFF));
        }
    }
}
