using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace GlassReader
{
    /// <summary>EPUB 读不了时给用户看的说明（比如加了 DRM、不是有效的 EPUB）。</summary>
    public class EpubException : Exception
    {
        public EpubException(string message) : base(message) { }
    }

    /// <summary>
    /// 读 EPUB 电子书。
    /// EPUB 其实是一个 zip 压缩包：里面一个个网页（XHTML）是正文，一份清单（.opf）写明阅读顺序，
    /// 一份目录（toc.ncx 或 nav.xhtml）写明每章在哪。这里把网页里的文字按段落抽出来，
    /// 交给和 txt 一样的排版去显示；图片、字体、样式都不要。
    /// </summary>
    public static class EpubLoader
    {
        public class Book
        {
            public List<string> Paragraphs = new List<string>();
            public List<Chapter> Chapters = new List<Chapter>();
            public string Title = "";
        }

        class TocItem
        {
            public string Title, Path, Fragment;
        }

        class Heading
        {
            public int Paragraph, Level;
            public string Text;
        }

        const long MaxEntryBytes = 64L * 1024 * 1024;

        public static Book Load(string path)
        {
            Book book = new Book();
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                ZipArchive zip;
                try { zip = new ZipArchive(fs, ZipArchiveMode.Read, false, Encoding.UTF8); }
                catch (InvalidDataException) { throw new EpubException("它不是有效的 EPUB 文件（文件损坏，或者只是改了扩展名）。"); }

                using (zip)
                {
                    Dictionary<string, ZipArchiveEntry> files = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        string name = e.FullName.Replace('\\', '/').TrimStart('/');
                        if (name.Length > 0 && !name.EndsWith("/") && !files.ContainsKey(name)) files[name] = e;
                    }

                    // ---- 1. 找到清单（.opf），读出正文文件的阅读顺序 ----
                    string opfPath = FindOpf(files);
                    List<string> spine = new List<string>();
                    string ncxPath = null, navPath = null;
                    if (opfPath != null) ParseOpf(ReadText(files, opfPath), DirOf(opfPath), files, spine, book, out ncxPath, out navPath);
                    if (spine.Count == 0)
                    {
                        // 没有清单或者清单是坏的：把压缩包里的网页按文件名顺序当正文
                        foreach (string name in files.Keys)
                            if (IsHtmlName(name) && !name.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase)) spine.Add(name);
                        spine.Sort(NaturalCompare);
                    }
                    if (spine.Count == 0) throw new EpubException("这个 EPUB 里没有找到正文。");

                    // ---- 2. 按顺序把每个网页的文字抽出来 ----
                    HashSet<string> locked = ReadEncrypted(files);
                    Dictionary<string, int> fileStart = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    Dictionary<string, int> anchors = new Dictionary<string, int>(StringComparer.Ordinal);
                    HashSet<string> empty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);     // 没有文字的页（封面图之类）
                    List<Heading> headings = new List<Heading>();
                    int lockedDocs = 0;
                    foreach (string doc in spine)
                    {
                        if (fileStart.ContainsKey(doc)) continue;
                        int before = book.Paragraphs.Count;
                        fileStart[doc] = before;
                        if (locked.Contains(doc)) { lockedDocs++; empty.Add(doc); continue; }
                        string html = ReadText(files, doc);
                        if (html != null) new HtmlText(book.Paragraphs, anchors, headings, doc.ToLowerInvariant()).Read(html);
                        if (book.Paragraphs.Count == before) empty.Add(doc);
                    }
                    if (book.Paragraphs.Count == 0)
                    {
                        if (lockedDocs > 0) throw new EpubException("这本书带 DRM 版权加密，正文读不出来。");
                        return book;
                    }

                    // ---- 3. 目录 ----
                    List<TocItem> toc = new List<TocItem>();
                    if (ncxPath != null) ParseNcx(ReadText(files, ncxPath), ncxPath, toc);
                    if (toc.Count == 0 && navPath != null) ParseNav(ReadText(files, navPath), navPath, toc);
                    book.Chapters = BuildChapters(book.Paragraphs, toc, fileStart, empty, anchors, headings);
                }
            }
            return book;
        }

        // =====================================================================
        //  压缩包里的文件
        // =====================================================================

        static string ReadText(Dictionary<string, ZipArchiveEntry> files, string path)
        {
            ZipArchiveEntry e;
            if (path == null || !files.TryGetValue(path, out e)) return null;
            try
            {
                if (e.Length > MaxEntryBytes) return null;
                using (Stream s = e.Open())
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return DecodeMarkup(ms.ToArray());
                }
            }
            catch (EpubException) { throw; }
            catch { return null; }          // 个别文件坏了就跳过，别让整本书打不开
        }

        static readonly Regex RxEncoding = new Regex("encoding\\s*=\\s*[\"']([A-Za-z0-9_\\-]+)[\"']", RegexOptions.IgnoreCase);

        /// <summary>网页文件的编码：有 BOM 看 BOM，其次看开头声明的 encoding，都没有就按 UTF-8（不行再按 GBK）。</summary>
        static string DecodeMarkup(byte[] b)
        {
            bool bom = (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) ||
                       (b.Length >= 2 && ((b[0] == 0xFF && b[1] == 0xFE) || (b[0] == 0xFE && b[1] == 0xFF)));
            if (!bom && b.Length > 0)
            {
                Match m = RxEncoding.Match(Encoding.ASCII.GetString(b, 0, Math.Min(b.Length, 300)));
                if (m.Success)
                {
                    string name = m.Groups[1].Value.ToLowerInvariant();
                    if (name != "utf-8" && name != "utf8")
                    {
                        try { return Encoding.GetEncoding(name).GetString(b); }
                        catch { }
                    }
                }
            }
            return TextLoader.Decode(b);
        }

        static bool IsHtmlName(string name)
        {
            string n = name.ToLowerInvariant();
            return n.EndsWith(".xhtml") || n.EndsWith(".html") || n.EndsWith(".htm") || n.EndsWith(".xht");
        }

        static string DirOf(string path)
        {
            int i = path.LastIndexOf('/');
            return i < 0 ? "" : path.Substring(0, i);
        }

        /// <summary>把清单、目录里写的相对地址换成压缩包里的完整路径（处理 ../、%20 这类写法）。</summary>
        static string Resolve(string dir, string href)
        {
            string h = href ?? "";
            int cut = h.IndexOfAny(new char[] { '#', '?' });
            if (cut >= 0) h = h.Substring(0, cut);
            try { h = Uri.UnescapeDataString(h); } catch { }
            h = h.Replace('\\', '/');
            string full = h.StartsWith("/") || dir.Length == 0 ? h : dir + "/" + h;
            List<string> parts = new List<string>();
            foreach (string seg in full.Split('/'))
            {
                if (seg.Length == 0 || seg == ".") continue;
                if (seg == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; }
                parts.Add(seg);
            }
            return string.Join("/", parts.ToArray());
        }

        /// <summary>文件名比较：数字按大小排，chapter2 排在 chapter10 前面。</summary>
        static int NaturalCompare(string a, string b)
        {
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    string na = a.Substring(si, i - si).TrimStart('0'), nb = b.Substring(sj, j - sj).TrimStart('0');
                    if (na.Length != nb.Length) return na.Length < nb.Length ? -1 : 1;
                    int c = string.CompareOrdinal(na, nb);
                    if (c != 0) return c;
                }
                else
                {
                    char ca = char.ToLowerInvariant(a[i]), cb = char.ToLowerInvariant(b[j]);
                    if (ca != cb) return ca < cb ? -1 : 1;
                    i++;
                    j++;
                }
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }

        /// <summary>带 DRM 的书会在 META-INF/encryption.xml 里列出被加密的文件。</summary>
        static HashSet<string> ReadEncrypted(Dictionary<string, ZipArchiveEntry> files)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string xml = ReadText(files, "META-INF/encryption.xml");
            if (xml == null) return set;
            MarkupScanner sc = new MarkupScanner(xml);
            while (sc.Next())
            {
                if (!sc.IsTag || sc.IsClose || sc.Name != "cipherreference") continue;
                string uri = sc.Attr("uri");
                if (!string.IsNullOrEmpty(uri)) set.Add(Resolve("", uri));
            }
            return set;
        }

        // =====================================================================
        //  清单（.opf）
        // =====================================================================

        static string FindOpf(Dictionary<string, ZipArchiveEntry> files)
        {
            string container = ReadText(files, "META-INF/container.xml");
            if (container != null)
            {
                MarkupScanner sc = new MarkupScanner(container);
                while (sc.Next())
                {
                    if (!sc.IsTag || sc.IsClose || sc.Name != "rootfile") continue;
                    string full = sc.Attr("full-path");
                    if (string.IsNullOrEmpty(full)) continue;
                    string p = Resolve("", full);
                    if (files.ContainsKey(p)) return p;
                }
            }
            foreach (string name in files.Keys)
                if (name.EndsWith(".opf", StringComparison.OrdinalIgnoreCase)) return name;
            return null;
        }

        class ManifestItem
        {
            public string Path = "", Type = "", Props = "";
        }

        static void ParseOpf(string xml, string dir, Dictionary<string, ZipArchiveEntry> files, List<string> spine, Book book,
                             out string ncxPath, out string navPath)
        {
            ncxPath = null;
            navPath = null;
            if (xml == null) return;

            Dictionary<string, ManifestItem> manifest = new Dictionary<string, ManifestItem>(StringComparer.Ordinal);
            List<string> order = new List<string>();
            string tocId = null;
            bool inTitle = false;
            StringBuilder title = new StringBuilder();

            MarkupScanner sc = new MarkupScanner(xml);
            while (sc.Next())
            {
                if (!sc.IsTag)
                {
                    if (inTitle) title.Append(sc.IsRawText ? sc.Text : MarkupScanner.Decode(sc.Text));
                    continue;
                }
                switch (sc.Name)
                {
                    case "title":                         // <dc:title>
                        if (sc.IsClose)
                        {
                            if (inTitle && book.Title.Length == 0) book.Title = Squeeze(title.ToString());
                            inTitle = false;
                        }
                        else if (!sc.IsSelfClose && book.Title.Length == 0)
                        {
                            inTitle = true;
                            title.Length = 0;
                        }
                        break;
                    case "item":
                        if (!sc.IsClose)
                        {
                            string id = sc.Attr("id"), href = sc.Attr("href");
                            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(href) && !manifest.ContainsKey(id))
                            {
                                ManifestItem it = new ManifestItem();
                                it.Path = Resolve(dir, href);
                                it.Type = (sc.Attr("media-type") ?? "").ToLowerInvariant();
                                it.Props = (sc.Attr("properties") ?? "").ToLowerInvariant();
                                manifest[id] = it;
                            }
                        }
                        break;
                    case "spine":
                        if (!sc.IsClose) tocId = sc.Attr("toc");
                        break;
                    case "itemref":
                        if (!sc.IsClose)
                        {
                            string idref = sc.Attr("idref");
                            if (!string.IsNullOrEmpty(idref)) order.Add(idref);
                        }
                        break;
                }
            }

            foreach (string id in order)
            {
                ManifestItem it;
                if (!manifest.TryGetValue(id, out it)) continue;
                bool html = it.Type.IndexOf("html", StringComparison.Ordinal) >= 0 || IsHtmlName(it.Path);
                if (html && files.ContainsKey(it.Path)) spine.Add(it.Path);
            }

            ManifestItem ncx;
            if (tocId != null && manifest.TryGetValue(tocId, out ncx) && files.ContainsKey(ncx.Path)) ncxPath = ncx.Path;
            foreach (ManifestItem it in manifest.Values)
            {
                if (ncxPath == null && (it.Type == "application/x-dtbncx+xml" || it.Path.EndsWith(".ncx", StringComparison.OrdinalIgnoreCase)) &&
                    files.ContainsKey(it.Path)) ncxPath = it.Path;
                if (navPath == null && (" " + it.Props + " ").IndexOf(" nav ", StringComparison.Ordinal) >= 0 && files.ContainsKey(it.Path))
                    navPath = it.Path;
            }
        }

        // =====================================================================
        //  目录
        // =====================================================================

        static void AddToc(List<TocItem> toc, string title, string tocPath, string href)
        {
            if (string.IsNullOrEmpty(href)) return;
            string t = Squeeze(title);
            if (t.Length == 0) return;
            TocItem item = new TocItem();
            item.Title = t.Length > 80 ? t.Substring(0, 80) : t;
            int hash = href.IndexOf('#');
            string file = hash >= 0 ? href.Substring(0, hash) : href;
            item.Path = file.Trim().Length == 0 ? tocPath : Resolve(DirOf(tocPath), file);
            item.Fragment = "";
            if (hash >= 0)
            {
                string frag = href.Substring(hash + 1);
                try { frag = Uri.UnescapeDataString(frag); } catch { }
                item.Fragment = frag;
            }
            toc.Add(item);
        }

        /// <summary>EPUB 2 的目录文件 toc.ncx：只取 navMap 里的条目（pageList 是页码，不要）。</summary>
        static void ParseNcx(string xml, string ncxPath, List<TocItem> toc)
        {
            if (xml == null) return;
            MarkupScanner sc = new MarkupScanner(xml);
            bool inMap = false, inLabel = false, inText = false;
            string label = null;
            StringBuilder text = new StringBuilder();
            while (sc.Next())
            {
                if (!sc.IsTag)
                {
                    if (inText) text.Append(sc.IsRawText ? sc.Text : MarkupScanner.Decode(sc.Text));
                    continue;
                }
                switch (sc.Name)
                {
                    case "navmap":
                        inMap = !sc.IsClose;
                        break;
                    case "navlabel":
                        inLabel = !sc.IsClose && !sc.IsSelfClose;
                        break;
                    case "text":
                        if (sc.IsClose)
                        {
                            if (inText) label = text.ToString();
                            inText = false;
                        }
                        else
                        {
                            inText = inMap && inLabel && !sc.IsSelfClose;
                            text.Length = 0;
                        }
                        break;
                    case "content":
                        if (!sc.IsClose && inMap && label != null)
                        {
                            AddToc(toc, label, ncxPath, sc.Attr("src"));
                            label = null;
                        }
                        break;
                }
            }
        }

        /// <summary>EPUB 3 的目录文件 nav.xhtml：取标了 epub:type="toc" 的那个 nav 里的链接；没标的话取第一个 nav。</summary>
        static void ParseNav(string html, string navPath, List<TocItem> toc)
        {
            if (html == null) return;
            for (int pass = 0; pass < 2 && toc.Count == 0; pass++)
            {
                MarkupScanner sc = new MarkupScanner(html);
                bool inNav = false, inLink = false;
                string href = null;
                StringBuilder text = new StringBuilder();
                while (sc.Next())
                {
                    if (!sc.IsTag)
                    {
                        if (inLink) text.Append(sc.IsRawText ? sc.Text : MarkupScanner.Decode(sc.Text));
                        continue;
                    }
                    if (sc.Name == "nav")
                    {
                        if (sc.IsClose)
                        {
                            if (inNav) break;
                        }
                        else
                        {
                            string type = (sc.Attr("epub:type") ?? sc.Attr("type") ?? "") + " " + (sc.Attr("role") ?? "");
                            inNav = pass == 1 || type.IndexOf("toc", StringComparison.OrdinalIgnoreCase) >= 0;
                        }
                    }
                    else if (inNav && sc.Name == "a")
                    {
                        if (sc.IsClose)
                        {
                            if (inLink) AddToc(toc, text.ToString(), navPath, href);
                            inLink = false;
                        }
                        else
                        {
                            href = sc.Attr("href");
                            inLink = !sc.IsSelfClose;
                            text.Length = 0;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 把目录条目对到正文的段落上。书自带的目录不能用（没有、条目都指向同一处、粗得只有一两条）时，
        /// 退回去用正文里的标题（h1/h2），或者像 txt 那样从文字里认“第 X 章”。
        /// </summary>
        static List<Chapter> BuildChapters(List<string> paras, List<TocItem> toc, Dictionary<string, int> fileStart,
                                           HashSet<string> empty, Dictionary<string, int> anchors, List<Heading> headings)
        {
            List<Chapter> fromToc = new List<Chapter>();
            foreach (TocItem t in toc)
            {
                int at;
                if (!fileStart.TryGetValue(t.Path, out at)) continue;
                if (empty.Contains(t.Path)) continue;          // 指向封面图这类没有文字的页：跳过去也没东西可看
                if (t.Fragment.Length > 0)
                {
                    int a;
                    if (anchors.TryGetValue(t.Path.ToLowerInvariant() + "#" + t.Fragment, out a)) at = a;
                }
                if (at >= paras.Count) continue;
                fromToc.Add(MakeChapter(at, t.Title));
            }
            fromToc = Tidy(fromToc);

            int distinct = Distinct(fromToc);
            bool tocUsable = distinct >= 2 && distinct * 2 >= fromToc.Count;

            List<Chapter> best = tocUsable ? fromToc : new List<Chapter>();
            if (!tocUsable || distinct < 3)
            {
                List<Chapter> byText;
                try { byText = ChapterFinder.Find(paras); }
                catch { byText = new List<Chapter>(); }
                if (byText.Count > 0 && byText[0].Title == "开头") byText.RemoveAt(0);

                List<Chapter> byHeading = new List<Chapter>();
                for (int level = 2; level <= 3 && byHeading.Count < 2; level++)
                {
                    byHeading.Clear();
                    foreach (Heading h in headings)
                        if (h.Level <= level && h.Paragraph < paras.Count) byHeading.Add(MakeChapter(h.Paragraph, h.Text));
                }
                byHeading = Tidy(byHeading);

                List<Chapter> other = byText.Count >= byHeading.Count ? byText : byHeading;
                // 自带目录还能用时，只有别的办法明显更细（多出一倍以上）才换掉它
                if (Distinct(other) >= 2 && (!tocUsable || Distinct(other) >= Math.Max(5, distinct * 2))) best = other;
                else if (!tocUsable && fromToc.Count > 0 && Distinct(other) < 2) best = fromToc;
            }

            if (best.Count > 0 && best[0].Paragraph > 0) best.Insert(0, MakeChapter(0, "开头"));
            return best;
        }

        static Chapter MakeChapter(int paragraph, string title)
        {
            Chapter c = new Chapter();
            c.Paragraph = paragraph;
            c.Title = title;
            return c;
        }

        /// <summary>按位置排好（位置相同的保持原来的先后），去掉完全重复的条目。</summary>
        static List<Chapter> Tidy(List<Chapter> list)
        {
            List<Chapter> sorted = new List<Chapter>(list.Count);
            foreach (Chapter c in list)
            {
                int i = sorted.Count;
                while (i > 0 && sorted[i - 1].Paragraph > c.Paragraph) i--;
                if (i > 0 && sorted[i - 1].Paragraph == c.Paragraph && sorted[i - 1].Title == c.Title) continue;
                sorted.Insert(i, c);
            }
            return sorted;
        }

        static int Distinct(List<Chapter> list)
        {
            int n = 0, last = -1;
            foreach (Chapter c in list)
            {
                if (c.Paragraph != last) n++;
                last = c.Paragraph;
            }
            return n;
        }

        static readonly Regex RxSpace = new Regex("[\\s\\u00A0\\u3000]+");

        static string Squeeze(string s)
        {
            return s == null ? "" : RxSpace.Replace(s, " ").Trim();
        }

        // =====================================================================
        //  网页 → 段落
        // =====================================================================

        /// <summary>把一个网页的正文拆成段落，顺便记下每个 id 落在第几段（目录跳转用）和各级标题。</summary>
        sealed class HtmlText
        {
            readonly List<string> paras;
            readonly Dictionary<string, int> anchors;
            readonly List<Heading> headings;
            readonly string fileKey;

            readonly StringBuilder cur = new StringBuilder();
            readonly StringBuilder headText = new StringBuilder();
            bool pendingSpace, pendingNewline;
            int preDepth, headLevel, headStart;
            string skip;                 // 正在整段跳过的标签（脚本、样式、注音等）
            int skipDepth;

            // 这些标签一开始、一结束都意味着换段
            static readonly HashSet<string> Block = new HashSet<string>
            {
                "p", "div", "h1", "h2", "h3", "h4", "h5", "h6", "li", "ul", "ol", "dl", "dt", "dd", "tr", "table", "thead", "tbody",
                "tfoot", "caption", "blockquote", "section", "article", "aside", "header", "footer", "nav", "main", "figure",
                "figcaption", "pre", "address", "center", "body", "html", "hr", "br", "form", "fieldset", "details", "summary"
            };

            // 这些标签里面的东西不是正文：rt/rp 是日文注音，混进正文会读不通
            static readonly HashSet<string> Skipped = new HashSet<string>
            {
                "head", "script", "style", "svg", "math", "rt", "rp", "template", "object", "iframe", "audio", "video"
            };

            public HtmlText(List<string> paragraphs, Dictionary<string, int> anchorMap, List<Heading> headingList, string fileKeyLower)
            {
                paras = paragraphs;
                anchors = anchorMap;
                headings = headingList;
                fileKey = fileKeyLower;
            }

            public void Read(string html)
            {
                MarkupScanner sc = new MarkupScanner(html);
                while (sc.Next())
                {
                    if (skip != null)
                    {
                        if (!sc.IsTag) continue;
                        if (sc.Name == skip)
                        {
                            if (sc.IsClose) { if (--skipDepth <= 0) skip = null; }
                            else if (!sc.IsSelfClose) skipDepth++;
                        }
                        else if (skip == "head" && sc.Name == "body" && !sc.IsClose)
                        {
                            skip = null;           // 有些文件漏写了 </head>
                        }
                        continue;
                    }

                    if (!sc.IsTag)
                    {
                        Append(sc.IsRawText ? sc.Text : MarkupScanner.Decode(sc.Text));
                        continue;
                    }

                    string name = sc.Name;
                    if (!sc.IsClose && Skipped.Contains(name))
                    {
                        if (!sc.IsSelfClose) { skip = name; skipDepth = 1; }
                        continue;
                    }

                    bool block = Block.Contains(name);
                    if (block) Flush();

                    if (!sc.IsClose)
                    {
                        string id = sc.Attr("id");
                        if (!string.IsNullOrEmpty(id)) Mark(id);
                        if (name == "a")
                        {
                            string nm = sc.Attr("name");
                            if (!string.IsNullOrEmpty(nm)) Mark(nm);
                        }
                    }

                    if (name == "pre")
                    {
                        if (sc.IsClose) { if (preDepth > 0) preDepth--; }
                        else if (!sc.IsSelfClose) preDepth++;
                    }
                    else if (name == "td" || name == "th")
                    {
                        pendingSpace = true;       // 表格的格子之间留个空
                    }
                    else if (name.Length == 2 && name[0] == 'h' && name[1] >= '1' && name[1] <= '6')
                    {
                        if (sc.IsClose)
                        {
                            if (headLevel > 0)
                            {
                                string t = Squeeze(headText.ToString());
                                if (t.Length > 0 && t.Length <= 80 && paras.Count > headStart)
                                {
                                    Heading h = new Heading();
                                    h.Paragraph = headStart;
                                    h.Level = headLevel;
                                    h.Text = t;
                                    headings.Add(h);
                                }
                            }
                            headLevel = 0;
                        }
                        else if (!sc.IsSelfClose)
                        {
                            headLevel = name[1] - '0';
                            headStart = paras.Count;
                            headText.Length = 0;
                        }
                    }
                }
                Flush();
                preDepth = 0;
                headLevel = 0;
            }

            void Mark(string id)
            {
                string key = fileKey + "#" + id;
                if (!anchors.ContainsKey(key)) anchors[key] = paras.Count;
            }

            void Append(string t)
            {
                for (int i = 0; i < t.Length; i++)
                {
                    char c = t[i];
                    if (c == '\u200B' || c == '\uFEFF' || c == '\u00AD' || c == '\0') continue;      // 零宽字符、软连字符
                    bool white = c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f' || c == '\u00A0';
                    if (white)
                    {
                        if (preDepth > 0)
                        {
                            if (c == '\n') Flush();
                            else if (c != '\r') cur.Append(' ');
                            continue;
                        }
                        pendingSpace = true;
                        if (c == '\n') pendingNewline = true;
                        continue;
                    }
                    if (pendingSpace)
                    {
                        if (cur.Length > 0)
                        {
                            // 网页源码里为了排版在一段中间换行：英文之间算一个空格，汉字之间不该多出空格
                            bool glue = pendingNewline && cur[cur.Length - 1] >= 0x2E80 && c >= 0x2E80;
                            if (!glue) cur.Append(' ');
                        }
                        pendingSpace = false;
                        pendingNewline = false;
                    }
                    cur.Append(c);
                }
            }

            void Flush()
            {
                pendingSpace = false;
                pendingNewline = false;
                if (cur.Length == 0) return;
                string s = cur.ToString().TrimEnd(' ', '\u3000');
                cur.Length = 0;
                if (preDepth == 0) s = s.TrimStart(' ');
                if (s.Trim(' ', '\u3000').Length == 0) return;
                if (headLevel > 0)
                {
                    if (headText.Length > 0) headText.Append(' ');
                    headText.Append(s);
                }
                TextLoader.AddParagraph(paras, s);
            }
        }
    }

    /// <summary>
    /// 一个很宽容的标记扫描器：把 XML / HTML 文本切成“标签”和“文字”两种片段。
    /// 不用系统的 XML 解析器，是因为电子书里的文件常常不规范（缺声明、用了 &amp;nbsp;、标签没闭合），
    /// 严格的解析器遇到一处就整本报错。
    /// </summary>
    sealed class MarkupScanner
    {
        readonly string s;
        int pos;
        int attrStart, attrEnd;

        public bool IsTag, IsClose, IsSelfClose;
        public bool IsRawText;           // 这段文字来自 CDATA，不要再做 &amp; 之类的转换
        public string Name = "";         // 标签名：小写，去掉了“dc:”这类前缀
        public string Text = "";

        public MarkupScanner(string text) { s = text ?? ""; }

        bool At(string token)
        {
            return string.CompareOrdinal(s, pos, token, 0, token.Length) == 0;
        }

        /// <summary>读下一个片段；到头了返回 false。</summary>
        public bool Next()
        {
            int n = s.Length;
            while (pos < n)
            {
                if (s[pos] != '<') return ReadText(pos);

                if (At("<!--"))
                {
                    int e = s.IndexOf("-->", pos + 4, StringComparison.Ordinal);
                    pos = e < 0 ? n : e + 3;
                    continue;
                }
                if (At("<![CDATA["))
                {
                    int e = s.IndexOf("]]>", pos + 9, StringComparison.Ordinal);
                    int end = e < 0 ? n : e;
                    Text = s.Substring(pos + 9, end - pos - 9);
                    pos = e < 0 ? n : e + 3;
                    if (Text.Length == 0) continue;
                    IsTag = false;
                    IsRawText = true;
                    return true;
                }
                if (At("<?"))
                {
                    int e = s.IndexOf("?>", pos + 2, StringComparison.Ordinal);
                    pos = e < 0 ? n : e + 2;
                    continue;
                }
                if (At("<!"))
                {
                    // <!DOCTYPE …>，里面可能带一段 [ … ]
                    int depth = 0, i = pos + 2;
                    for (; i < n; i++)
                    {
                        char c = s[i];
                        if (c == '[') depth++;
                        else if (c == ']') depth--;
                        else if (c == '>' && depth <= 0) break;
                    }
                    pos = i < n ? i + 1 : n;
                    continue;
                }
                if (pos + 1 < n && (char.IsLetter(s[pos + 1]) || s[pos + 1] == '/' || s[pos + 1] == '_'))
                {
                    if (ReadTag()) return true;
                    continue;
                }
                return ReadText(pos + 1);      // 一个孤零零的 “<”：当普通文字
            }
            return false;
        }

        bool ReadText(int searchFrom)
        {
            int e = searchFrom < s.Length ? s.IndexOf('<', searchFrom) : -1;
            if (e < 0) e = s.Length;
            Text = s.Substring(pos, e - pos);
            pos = e;
            IsTag = false;
            IsRawText = false;
            return true;
        }

        bool ReadTag()
        {
            int n = s.Length, i = pos + 1;
            bool close = false;
            if (s[i] == '/') { close = true; i++; }
            int nameStart = i;
            while (i < n && !char.IsWhiteSpace(s[i]) && s[i] != '>' && s[i] != '/') i++;
            string name = s.Substring(nameStart, i - nameStart);
            int colon = name.LastIndexOf(':');
            if (colon >= 0) name = name.Substring(colon + 1);

            attrStart = i;
            char quote = '\0';
            for (; i < n; i++)
            {
                char c = s[i];
                if (quote != '\0') { if (c == quote) quote = '\0'; }
                else if (c == '"' || c == '\'') quote = c;
                else if (c == '>') break;
            }
            if (i >= n) { pos = n; return false; }      // 没写完的标签：到此为止

            attrEnd = i;
            IsSelfClose = !close && i > attrStart && s[i - 1] == '/';
            if (IsSelfClose) attrEnd = i - 1;
            pos = i + 1;
            if (name.Length == 0) return false;

            Name = name.ToLowerInvariant();
            IsTag = true;
            IsClose = close;
            IsRawText = false;
            Text = "";
            return true;
        }

        /// <summary>取当前标签的某个属性（名字不分大小写）；没有返回 null。</summary>
        public string Attr(string wanted)
        {
            int i = attrStart, end = attrEnd;
            while (i < end)
            {
                while (i < end && (char.IsWhiteSpace(s[i]) || s[i] == '/')) i++;
                int ns = i;
                while (i < end && !char.IsWhiteSpace(s[i]) && s[i] != '=' && s[i] != '/') i++;
                if (i == ns) { i++; continue; }
                int nameLen = i - ns;
                while (i < end && char.IsWhiteSpace(s[i])) i++;

                string value = "";
                if (i < end && s[i] == '=')
                {
                    i++;
                    while (i < end && char.IsWhiteSpace(s[i])) i++;
                    if (i < end && (s[i] == '"' || s[i] == '\''))
                    {
                        char q = s[i++];
                        int vs = i;
                        while (i < end && s[i] != q) i++;
                        value = s.Substring(vs, i - vs);
                        if (i < end) i++;
                    }
                    else
                    {
                        int vs = i;
                        while (i < end && !char.IsWhiteSpace(s[i])) i++;
                        value = s.Substring(vs, i - vs);
                    }
                }
                if (nameLen == wanted.Length && string.Compare(s, ns, wanted, 0, nameLen, StringComparison.OrdinalIgnoreCase) == 0)
                    return Decode(value);
            }
            return null;
        }

        // ---------- &xxx; 转义 ----------

        static readonly Dictionary<string, string> Entities = MakeEntities();

        static Dictionary<string, string> MakeEntities()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            string[] pairs =
            {
                "amp", "&", "lt", "<", "gt", ">", "quot", "\"", "apos", "'", "nbsp", "\u00A0", "ensp", " ", "emsp", "\u3000",
                "thinsp", " ", "zwnj", "", "zwj", "", "shy", "", "mdash", "—", "ndash", "–", "hellip", "…", "lsquo", "‘",
                "rsquo", "’", "ldquo", "“", "rdquo", "”", "sbquo", "‚", "bdquo", "„", "laquo", "«", "raquo", "»",
                "lsaquo", "‹", "rsaquo", "›", "middot", "·", "bull", "•", "copy", "©", "reg", "®", "trade", "™",
                "times", "×", "divide", "÷", "deg", "°", "plusmn", "±", "sect", "§", "para", "¶", "dagger", "†",
                "Dagger", "‡", "prime", "′", "Prime", "″", "permil", "‰", "euro", "€", "pound", "£", "yen", "¥",
                "cent", "¢", "frac12", "½", "frac14", "¼", "frac34", "¾", "larr", "←", "rarr", "→", "uarr", "↑",
                "darr", "↓", "minus", "−", "le", "≤", "ge", "≥", "ne", "≠", "infin", "∞", "iexcl", "¡", "iquest", "¿",
                "agrave", "à", "aacute", "á", "acirc", "â", "atilde", "ã", "auml", "ä", "aring", "å", "aelig", "æ",
                "ccedil", "ç", "egrave", "è", "eacute", "é", "ecirc", "ê", "euml", "ë", "igrave", "ì", "iacute", "í",
                "icirc", "î", "iuml", "ï", "ntilde", "ñ", "ograve", "ò", "oacute", "ó", "ocirc", "ô", "otilde", "õ",
                "ouml", "ö", "oslash", "ø", "ugrave", "ù", "uacute", "ú", "ucirc", "û", "uuml", "ü", "yacute", "ý",
                "szlig", "ß", "Agrave", "À", "Aacute", "Á", "Acirc", "Â", "Auml", "Ä", "Aring", "Å", "AElig", "Æ",
                "Ccedil", "Ç", "Egrave", "È", "Eacute", "É", "Ecirc", "Ê", "Euml", "Ë", "Ntilde", "Ñ", "Oacute", "Ó",
                "Ocirc", "Ô", "Ouml", "Ö", "Oslash", "Ø", "Uacute", "Ú", "Uuml", "Ü", "oelig", "œ", "OElig", "Œ"
            };
            for (int i = 0; i + 1 < pairs.Length; i += 2) d[pairs[i]] = pairs[i + 1];
            return d;
        }

        /// <summary>把 &amp;amp; &amp;#8212; &amp;#x4E2D; 这类写法换回字符。认不出的原样保留。</summary>
        public static string Decode(string t)
        {
            if (t == null) return "";
            int amp = t.IndexOf('&');
            if (amp < 0) return t;
            StringBuilder sb = new StringBuilder(t.Length);
            int i = 0;
            while (i < t.Length)
            {
                char c = t[i];
                if (c != '&') { sb.Append(c); i++; continue; }
                int semi = t.IndexOf(';', i + 1);
                if (semi < 0 || semi - i > 12 || semi == i + 1) { sb.Append(c); i++; continue; }
                string name = t.Substring(i + 1, semi - i - 1);
                string rep = null;
                if (name[0] == '#')
                {
                    try
                    {
                        int code = name.Length > 1 && (name[1] == 'x' || name[1] == 'X')
                            ? Convert.ToInt32(name.Substring(2), 16)
                            : int.Parse(name.Substring(1), System.Globalization.CultureInfo.InvariantCulture);
                        if (code > 0 && code <= 0x10FFFF && !(code >= 0xD800 && code <= 0xDFFF)) rep = char.ConvertFromUtf32(code);
                    }
                    catch { rep = null; }
                }
                else
                {
                    Entities.TryGetValue(name, out rep);
                }
                if (rep == null) { sb.Append(c); i++; continue; }
                sb.Append(rep);
                i = semi + 1;
            }
            return sb.ToString();
        }
    }
}
