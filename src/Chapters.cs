using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GlassReader
{
    /// <summary>一个章节：标题 + 它在全文里是第几段。</summary>
    public class Chapter
    {
        public int Paragraph;
        public string Title;
    }

    /// <summary>
    /// 从正文里找出章节标题。认得这些常见写法：
    ///   第一章 / 第12章 / 第三回 / 第二卷 / 第5节 / 第一部 / 第3话 …（数字可以是中文、阿拉伯、全角）
    ///   序章、楔子、引子、前言、后记、尾声、终章、番外…
    ///   卷一 / 卷之三
    ///   Chapter 1 / CHAPTER IV / Part Two / Prologue / Epilogue
    ///   Markdown 的 # 标题
    /// 都没找到时，再试试“1、标题”“一、标题”“（三）”这类只有序号的写法。
    /// </summary>
    public static class ChapterFinder
    {
        const int MaxTitleChars = 48;
        const string Num = "[0-9０-９零〇○一二两三四五六七八九十百千万壹贰叁肆伍陆柒捌玖拾佰仟廿卅]";

        // 第X章 …… 后面的“回合”“部分”“节课”之类不是标题，用排除词挡掉
        static readonly Regex RxCn = new Regex(
            "^(?:正文[\\s　]*)?第[\\s　]{0,3}" + Num + "{1,10}[\\s　]{0,3}" +
            "(?:章|节(?![课日目奏省能约])|回(?![合来去头答事到家国忆想应复顾归])|卷(?![入起土走])|集(?![合团中体市训结])|" +
            "部(?![分队门长落署位件下])|篇(?![幅文章])|幕(?![后僚])|话(?![题说音筒语])|折(?![扣叠磨腾返])|册(?![子封])|季(?![度节军])|场(?![合地所面景比])|辑)");

        static readonly Regex RxSpecial = new Regex(
            "^(?:序章|序言|序幕|序曲|楔子|引子|引言|前言|自序|代序|后记|后序|尾声|终章|终曲|最终章|大结局|番外篇|番外|外传|" +
            "完本感言|完结感言|作品相关|内容简介|题记|开篇|写在前面|写在最后|序)(?:$|[\\s　:：·、.．\\-—―（(【\\[\\d一二三四五六七八九十])");

        static readonly Regex RxVolume = new Regex("^卷[之]?[\\s　]{0,2}" + Num + "{1,6}(?:$|[\\s　:：·、.．\\-—―])");

        static readonly Regex RxEn = new Regex(
            "^(?:(?:chapter|chap\\.?|part|book|volume|vol\\.?|section|act|episode)\\s+" +
            "(?:\\d{1,4}|[ivxlcdm]{1,8}|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|" +
            "sixteen|seventeen|eighteen|nineteen|twenty\\S*|thirty\\S*|forty\\S*|fifty\\S*|sixty\\S*|seventy\\S*|eighty\\S*|ninety\\S*)" +
            "(?:$|[\\s.:：\\-—])" +
            "|(?:prologue|epilogue|introduction|preface|foreword|afterword)(?:$|[\\s.:：\\-—]))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static readonly Regex RxMarkdown = new Regex("^#{1,4}[\\s　]+\\S");

        // 只有序号的写法（兜底）
        static readonly Regex RxLooseDigit = new Regex("^[（(【\\[]?[0-9０-９]{1,4}[）)】\\]]?(?:$|[\\s　、.．:：]+\\S)");
        static readonly Regex RxLooseCn = new Regex("^[（(【\\[]?[零〇一二三四五六七八九十百]{1,6}[）)】\\]]?(?:$|[\\s　、.．:：]+\\S)");

        static readonly Regex RxSpaces = new Regex("[\\s　]+");

        public static List<Chapter> Find(List<string> paras)
        {
            List<Chapter> list = new List<Chapter>();
            if (paras == null || paras.Count == 0) return list;

            for (int i = 0; i < paras.Count; i++)
            {
                string title = Match(paras[i], false);
                if (title != null) list.Add(Make(i, title));
            }
            list = DropContentsBlocks(list);

            if (list.Count < 3)
            {
                // 常见写法几乎没有：试试只有序号的标题
                List<Chapter> loose = new List<Chapter>();
                for (int i = 0; i < paras.Count; i++)
                {
                    string title = Match(paras[i], true);
                    if (title != null) loose.Add(Make(i, title));
                }
                loose = DropContentsBlocks(loose);
                // 序号标题容易和正文里的列表混淆：至少 3 个、平均每章 8 段以上才算数
                if (loose.Count >= 3 && loose.Count > list.Count && paras.Count / loose.Count >= 8) list = loose;
            }

            if (list.Count == 0) return list;
            if (list[0].Paragraph > 0) list.Insert(0, Make(0, "开头"));
            return list;
        }

        static Chapter Make(int paragraph, string title)
        {
            Chapter c = new Chapter();
            c.Paragraph = paragraph;
            c.Title = title;
            return c;
        }

        /// <summary>是章节标题就返回整理好的标题，否则返回 null。</summary>
        static string Match(string para, bool loose)
        {
            if (para == null) return null;
            int a = 0, b = para.Length;
            while (a < b && IsBlank(para[a])) a++;
            while (b > a && IsBlank(para[b - 1])) b--;
            if (b - a == 0 || b - a > MaxTitleChars + 30) return null;

            char c = para[a];
            string s;
            bool hit;

            if (!loose && c == '#')
            {
                // Markdown 标题
                s = para.Substring(a, b - a);
                if (!RxMarkdown.IsMatch(s)) return null;
                s = s.TrimStart('#').Trim(' ', '\t', '\u3000');
                return s.Length == 0 || s.Length > 70 ? null : RxSpaces.Replace(s, " ");
            }

            if (!loose)
            {
                // 去掉标题两边的装饰：【第一章】、====第一章====、☆ 第一章 ☆
                while (a < b && IsDecor(para[a])) a++;
                while (b > a && IsDecor(para[b - 1])) b--;
                if (b - a == 0) return null;
                c = para[a];
            }

            // 先看第一个字，绝大多数正文段落在这里就排除了，不必动用正则
            if (!MayStart(c, loose)) return null;

            s = para.Substring(a, b - a);
            if (loose) hit = s.Length <= 32 && (RxLooseDigit.IsMatch(s) || RxLooseCn.IsMatch(s));
            else if (c < 0x80) hit = s.Length <= 70 && RxEn.IsMatch(s);
            else hit = s.Length <= MaxTitleChars && (RxCn.IsMatch(s) || RxSpecial.IsMatch(s) || RxVolume.IsMatch(s));
            if (!hit) return null;

            // 标题不会以逗号、句号结尾，中间也不会有句号；这样能排除“第一章讲的是……。”这种正文句子
            char end = s[s.Length - 1];
            if (end == '，' || end == ',' || end == '。' || end == '；' || end == ';' || end == '、') return null;
            if (s.IndexOf('。') >= 0) return null;
            if (c < 0x80 && end == '.' && s.Length > 28) return null;

            return RxSpaces.Replace(s, " ");
        }

        static bool IsDecor(char c)
        {
            return IsBlank(c) || "=-—―_*~·•●◆◇■□☆★※【】〖〗〔〕[]<>|｜".IndexOf(c) >= 0;
        }

        static bool IsBlank(char c)
        {
            return c == ' ' || c == '\t' || c == '　' || c == ' ' || c == '\r' || c == '﻿';
        }

        static bool MayStart(char c, bool loose)
        {
            if (loose)
            {
                return (c >= '0' && c <= '9') || (c >= '０' && c <= '９') || c == '（' || c == '(' || c == '【' || c == '[' ||
                       "零〇一二三四五六七八九十百".IndexOf(c) >= 0;
            }
            if (c < 0x80)
            {
                switch (char.ToLowerInvariant(c))
                {
                    case 'c': case 'p': case 'b': case 'v': case 's': case 'a': case 'e': case 'i': case 'f':
                        return true;
                    default:
                        return false;
                }
            }
            return "第正序楔引前自代后尾终最大番外完作内题开写卷".IndexOf(c) >= 0;
        }

        /// <summary>
        /// 有些 txt 开头附了一份目录：一连串标题挨在一起，中间没有正文。
        /// 连续 4 行以上都是标题的，当作目录页去掉，免得每章出现两次。
        /// </summary>
        static List<Chapter> DropContentsBlocks(List<Chapter> list)
        {
            if (list.Count < 4) return list;

            // 每个标题最后一次出现在哪：用来判断“这个标题后面还会不会再出现”
            Dictionary<string, int> lastSeen = new Dictionary<string, int>();
            for (int n = 0; n < list.Count; n++) lastSeen[list[n].Title] = n;

            List<Chapter> kept = new List<Chapter>();
            int i = 0;
            while (i < list.Count)
            {
                int j = i;
                while (j + 1 < list.Count && list[j + 1].Paragraph == list[j].Paragraph + 1) j++;
                int run = j - i + 1;
                if (run < 4)
                {
                    for (int k = i; k <= j; k++) kept.Add(list[k]);
                }
                else
                {
                    // 目录页后面常常紧跟着真正的第一章（或“第一卷”+“第一章”、“楔子”），它们和目录连成了一串。
                    // 这一串的最后几行里，目录里列过的（在这一串里重复出现）、或者后文不再出现的，才是真标题。
                    Dictionary<string, bool> inRun = new Dictionary<string, bool>();
                    for (int k = i; k <= j - 3; k++) inRun[list[k].Title] = true;
                    bool[] real = new bool[3];
                    for (int t = 0; t < 3; t++)
                    {
                        int k = j - 2 + t;
                        string title = list[k].Title;
                        real[t] = inRun.ContainsKey(title) || lastSeen[title] <= k;
                        inRun[title] = true;
                    }
                    // 真标题只会出现在这一串的末尾，而且是连着的
                    for (int t = 1; t >= 0; t--) real[t] = real[t] && real[t + 1];
                    for (int t = 0; t < 3; t++)
                        if (real[t]) kept.Add(list[j - 2 + t]);
                }
                i = j + 1;
            }
            // 全文每一行都像标题（比如诗集、歌词）：那就别删了
            return kept.Count == 0 ? list : kept;
        }

        /// <summary>段落 paragraph 属于第几章（没有章节时返回 -1）。</summary>
        public static int IndexAt(List<Chapter> chapters, int paragraph)
        {
            if (chapters == null || chapters.Count == 0) return -1;
            int lo = 0, hi = chapters.Count - 1;
            if (paragraph < chapters[0].Paragraph) return 0;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (chapters[mid].Paragraph <= paragraph) lo = mid; else hi = mid - 1;
            }
            return lo;
        }
    }
}
