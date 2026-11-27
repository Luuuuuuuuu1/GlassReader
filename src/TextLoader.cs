using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GlassReader
{
    /// <summary>读取纯文本文件：自动识别编码（UTF-8 / UTF-16 / GBK·GB18030），并拆成段落。EPUB 见 EpubLoader。</summary>
    public static class TextLoader
    {
        const int MaxParagraphChars = 2000;   // 超长无换行的段落切块，保证排版速度

        public static List<string> LoadFile(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            return Split(Decode(bytes));
        }

        public static string Decode(byte[] b)
        {
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
                return Encoding.UTF8.GetString(b, 3, b.Length - 3);
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE)
                return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);

            // 无 BOM 的 UTF-16：英文/数字会产生大量 0 字节
            int sample = Math.Min(b.Length, 4096);
            if (sample >= 16)
            {
                int zeroEven = 0, zeroOdd = 0;
                for (int i = 0; i < sample; i++)
                {
                    if (b[i] == 0) { if ((i & 1) == 0) zeroEven++; else zeroOdd++; }
                }
                if (zeroOdd > sample / 8 && zeroEven < sample / 64) return Encoding.Unicode.GetString(b);
                if (zeroEven > sample / 8 && zeroOdd < sample / 64) return Encoding.BigEndianUnicode.GetString(b);
            }

            // 严格按 UTF-8 解码；失败说明是本地编码（中文环境下基本就是 GBK/GB18030）
            try
            {
                return new UTF8Encoding(false, true).GetString(b);
            }
            catch (ArgumentException) { }

            try { return Encoding.GetEncoding("GB18030").GetString(b); }
            catch { }
            try { return Encoding.GetEncoding(936).GetString(b); }
            catch { }
            return Encoding.Default.GetString(b);
        }

        public static List<string> Split(string text)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(text)) return list;

            int start = 0, n = text.Length;
            while (start <= n)
            {
                int end = text.IndexOf('\n', start);
                if (end < 0) end = n;
                AddLine(list, text, start, end);
                start = end + 1;
            }
            return list;
        }

        static void AddLine(List<string> list, string text, int start, int end)
        {
            // 去掉行尾空白（含 \r 和全角空格）
            while (end > start && IsTrailing(text[end - 1])) end--;
            if (end <= start) return;                       // 空行不占段落，段距由设置控制

            string line = text.Substring(start, end - start).Replace('\t', ' ').Replace("\0", "");
            if (line.Trim(' ', '\u3000').Length == 0) return;
            AddParagraph(list, line);
        }

        /// <summary>加一段；太长的（几千字不换行）切成几块，保证排版速度。</summary>
        public static void AddParagraph(List<string> list, string line)
        {
            while (line.Length > MaxParagraphChars)
            {
                int cut = MaxParagraphChars;
                // 不把代理对（生僻字、emoji）从中间切开
                if (char.IsHighSurrogate(line[cut - 1])) cut--;
                list.Add(line.Substring(0, cut));
                line = line.Substring(cut);
            }
            if (line.Length > 0) list.Add(line);
        }

        static bool IsTrailing(char c)
        {
            return c == '\r' || c == ' ' || c == '\t' || c == '\u3000' || c == '\u00A0' || c == '\uFEFF';
        }
    }
}
