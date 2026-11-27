using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace GlassReader
{
    /// <summary>
    /// 正文区域。只排版并绘制当前可见的段落，所以几十 MB 的小说也能秒开、
    /// 改字号/改窗口大小时不卡。阅读位置 = 顶部段落序号 + 段内已滚过的像素。
    /// </summary>
    public class TextView : FrameworkElement
    {
        List<string> paras = new List<string>();
        long[] charStart = new long[1];       // 每段起始字符的累计位置，用于按字数算进度
        long totalChars = 0;

        int topIndex = 0;
        double topOffset = 0;

        Typeface typeface = new Typeface("Microsoft YaHei");
        double fontSize = 18;
        Brush brush = Brushes.White;
        double lineSpacing = 1.7;
        double paraSpacing = 0.6;
        double marginH = 22;
        bool indent = false;
        const double MarginV = 10;

        readonly Dictionary<int, FormattedText> cache = new Dictionary<int, FormattedText>();
        double layoutWidth = -1;
        double pendingFraction = -1;          // 窗口尚未完成布局时先记下，布局后再应用

        public string EmptyHint = "";
        public event EventHandler PositionChanged;

        public TextView()
        {
            ClipToBounds = true;
            Focusable = false;
        }

        // ---------- 内容 ----------

        public int Count { get { return paras.Count; } }
        public int TopIndex { get { return topIndex; } }

        public void SetContent(List<string> paragraphs, int index, double fraction)
        {
            paras = paragraphs ?? new List<string>();
            charStart = new long[paras.Count + 1];
            long sum = 0;
            for (int i = 0; i < paras.Count; i++) { charStart[i] = sum; sum += paras[i].Length; }
            charStart[paras.Count] = sum;
            totalChars = sum;

            cache.Clear();
            topIndex = 0;
            topOffset = 0;
            if (paras.Count > 0)
            {
                topIndex = Math.Max(0, Math.Min(index, paras.Count - 1));
                if (fraction > 0 && fraction < 1)
                {
                    if (CanLayout) topOffset = SnapToLine(fraction * Layout(topIndex).Height);
                    else pendingFraction = fraction;
                }
            }
            ClampEnd();
            InvalidateVisual();
            RaisePosition();
        }

        // ---------- 样式 ----------

        public void SetStyle(Typeface tf, double size, Brush textBrush, double lineSp, double paraSp, double margin, bool firstLineIndent)
        {
            double frac = TopFraction;
            typeface = tf;
            fontSize = size;
            brush = textBrush;
            lineSpacing = lineSp;
            paraSpacing = paraSp;
            marginH = margin;
            indent = firstLineIndent;
            Relayout(frac);
        }

        void Relayout(double frac)
        {
            // 记下重排前顶部段落的高度：如果重排后折行没变（比如只换了颜色），位置就原样保留，不跳动
            double oldHeight = -1, oldOffset = topOffset;
            FormattedText old;
            if (paras.Count > 0 && cache.TryGetValue(topIndex, out old)) oldHeight = old.Height;

            cache.Clear();
            layoutWidth = ActualWidth;
            if (paras.Count > 0 && CanLayout)
            {
                double h = Layout(topIndex).Height;
                if (oldHeight > 0 && Math.Abs(h - oldHeight) < 0.5) topOffset = oldOffset;
                else topOffset = SnapToLine(frac * h);
            }
            else
                topOffset = 0;
            ClampEnd();
            InvalidateVisual();
            RaisePosition();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            if (info.WidthChanged || layoutWidth < 0)
            {
                // 宽度变了要重新折行；保持顶部段落的相对位置不动
                double frac = pendingFraction >= 0 ? pendingFraction : TopFraction;
                pendingFraction = -1;
                Relayout(frac);
            }
            else
            {
                ClampEnd();
                InvalidateVisual();
                RaisePosition();
            }
        }

        // ---------- 排版 ----------

        bool CanLayout { get { return ActualWidth > 1 && ActualHeight > 1; } }

        double LineHeight { get { return Math.Ceiling(fontSize * lineSpacing); } }
        double ParaGap { get { return Math.Round(fontSize * paraSpacing); } }
        double ViewHeight { get { return Math.Max(1, ActualHeight - MarginV * 2); } }

        FormattedText Layout(int i)
        {
            FormattedText ft;
            if (cache.TryGetValue(i, out ft)) return ft;
            if (cache.Count > 400) cache.Clear();

            string s = paras[i];
            if (indent) s = "\u3000\u3000" + s.TrimStart(' ', '\u3000');
#pragma warning disable 618
            ft = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, fontSize, brush);
#pragma warning restore 618
            ft.MaxTextWidth = Math.Max(fontSize * 2, ActualWidth - marginH * 2);
            ft.LineHeight = LineHeight;
            ft.Trimming = TextTrimming.None;
            cache[i] = ft;
            return ft;
        }

        double ParaHeight(int i) { return Layout(i).Height + ParaGap; }

        double SnapToLine(double offset)
        {
            double lh = LineHeight;
            return Math.Max(0, Math.Floor(offset / lh + 0.001) * lh);
        }

        /// <summary>顶部段落内已滚过的比例（0..1），用来在重排后保持位置。</summary>
        public double TopFraction
        {
            get
            {
                if (paras.Count == 0 || !CanLayout || topOffset <= 0) return 0;
                double h = Layout(topIndex).Height;
                if (h <= 0) return 0;
                return Math.Max(0, Math.Min(0.999, topOffset / h));
            }
        }

        // ---------- 滚动 ----------

        public void ScrollBy(double dy)
        {
            if (paras.Count == 0 || !CanLayout || dy == 0) return;
            topOffset += dy;
            NormalizeUp();
            while (true)
            {
                double h = ParaHeight(topIndex);
                if (topOffset < h) break;
                if (topIndex >= paras.Count - 1) { topOffset = Math.Max(0, h - 1); break; }
                topOffset -= h;
                topIndex++;
            }
            ClampEnd();
            InvalidateVisual();
            RaisePosition();
        }

        public void ScrollLines(double lines) { ScrollBy(lines * LineHeight); }

        public void ScrollPages(double pages)
        {
            double step = Math.Max(LineHeight, ViewHeight - LineHeight);
            ScrollBy(pages * step);
        }

        public void ScrollToStart() { topIndex = 0; topOffset = 0; InvalidateVisual(); RaisePosition(); }

        public void ScrollToEnd()
        {
            if (paras.Count == 0) return;
            topIndex = paras.Count - 1;
            topOffset = 0;
            ClampEnd();
            InvalidateVisual();
            RaisePosition();
        }

        void NormalizeUp()
        {
            while (topOffset < 0)
            {
                if (topIndex == 0) { topOffset = 0; break; }
                topIndex--;
                topOffset += ParaHeight(topIndex);
            }
        }

        /// <summary>滚到底时，让最后一行贴着窗口底部，而不是继续往上滚出空白。</summary>
        void ClampEnd()
        {
            if (paras.Count == 0 || !CanLayout) return;
            if (topIndex >= paras.Count) { topIndex = paras.Count - 1; topOffset = 0; }

            double view = ViewHeight;
            double remain = -topOffset;
            int i = topIndex;
            while (i < paras.Count && remain < view) { remain += ParaHeight(i); i++; }
            if (i >= paras.Count) remain -= ParaGap;        // 最后一段后面不留段距
            if (i >= paras.Count && remain < view)
            {
                topOffset -= (view - remain);
                NormalizeUp();
            }
        }

        // ---------- 进度（按字数） ----------

        public double Progress
        {
            get
            {
                if (paras.Count == 0 || totalChars == 0) return 0;
                if (AtEnd) return 1;
                double chars = charStart[topIndex] + TopFraction * paras[topIndex].Length;
                return Math.Max(0, Math.Min(1, chars / totalChars));
            }
        }

        bool AtEnd
        {
            get
            {
                if (!CanLayout) return false;
                double view = ViewHeight;
                double remain = -topOffset;
                int i = topIndex;
                while (i < paras.Count && remain <= view + 0.5) { remain += ParaHeight(i); i++; }
                if (i >= paras.Count) remain -= ParaGap;
                return i >= paras.Count && remain <= view + 0.5;
            }
        }

        public void JumpToProgress(double p)
        {
            if (paras.Count == 0 || totalChars == 0) return;
            p = Math.Max(0, Math.Min(1, p));
            long target = (long)(p * totalChars);
            int lo = 0, hi = paras.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (charStart[mid] <= target) lo = mid; else hi = mid - 1;
            }
            topIndex = lo;
            topOffset = 0;
            int len = paras[lo].Length;
            if (len > 0 && CanLayout)
            {
                double frac = (double)(target - charStart[lo]) / len;
                topOffset = SnapToLine(frac * Layout(lo).Height);
            }
            ClampEnd();
            InvalidateVisual();
            RaisePosition();
        }

        /// <summary>跳到第 index 段的开头（章节跳转用）。</summary>
        public void JumpToParagraph(int index)
        {
            if (paras.Count == 0) return;
            topIndex = Math.Max(0, Math.Min(index, paras.Count - 1));
            topOffset = 0;
            ClampEnd();
            InvalidateVisual();
            RaisePosition();
        }

        /// <summary>顶部是否正好停在某一段的开头。</summary>
        public bool AtParagraphStart { get { return topOffset < 0.5; } }

        /// <summary>第 index 段在全文里的位置 0..1（按字数）。</summary>
        public double ProgressOf(int index)
        {
            if (paras.Count == 0 || totalChars == 0) return 0;
            index = Math.Max(0, Math.Min(index, paras.Count));
            return (double)charStart[index] / totalChars;
        }

        void RaisePosition()
        {
            EventHandler h = PositionChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        // ---------- 绘制 ----------

        protected override void OnRender(DrawingContext dc)
        {
            // 透明底：保证整个区域都能接收滚轮/拖动
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            if (!CanLayout) return;

            if (paras.Count == 0)
            {
                if (string.IsNullOrEmpty(EmptyHint)) return;
                // 提示语逐行居中
                double size = Math.Min(fontSize, 16);
                double lh = Math.Ceiling(size * 1.9);
                string[] lines = EmptyHint.Split('\n');
                double y0 = Math.Max(8, (ActualHeight - lh * lines.Length) / 2);
                dc.PushOpacity(0.8);
                foreach (string line in lines)
                {
#pragma warning disable 618
                    FormattedText ft = new FormattedText(line, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush);
#pragma warning restore 618
                    ft.MaxTextWidth = Math.Max(40, ActualWidth - 24);
                    ft.MaxLineCount = 1;
                    ft.Trimming = TextTrimming.CharacterEllipsis;
                    dc.DrawText(ft, new Point(Math.Max(12, (ActualWidth - ft.Width) / 2), y0));
                    y0 += lh;
                }
                dc.Pop();
                return;
            }

            double y = MarginV - topOffset;
            double gap = ParaGap;
            for (int i = topIndex; i < paras.Count && y < ActualHeight; i++)
            {
                FormattedText ft = Layout(i);
                dc.DrawText(ft, new Point(marginH, y));
                y += ft.Height + gap;
            }
        }
    }
}
