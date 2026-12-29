using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

public sealed class Book
{
    public string Name { get; set; }
    public string File { get; set; }
    public string Folder { get; set; }
    public bool ManagedCopy { get; set; }
    public bool Hidden { get; set; }
    public int Chapter { get; set; }
    public int Offset { get; set; }

    public override string ToString() { return Name ?? File ?? "未命名小说"; }
}

internal sealed class Chapter
{
    public string Name;
    public string Text;
    public string Rtf;
    public readonly Dictionary<string, int> Anchors = new Dictionary<string, int>(StringComparer.Ordinal);
    public readonly List<ContentsEntry> Headings = new List<ContentsEntry>();
    public override string ToString() { return Name; }
}

internal sealed class ContentsEntry
{
    public string Name;
    public int Chapter;
    public int Offset;
    public int Level;
}

internal sealed class ChapterLocation
{
    public string Name;
    public long Position;
    public long? TextPosition;
    public int Length;
}

internal sealed class ChapterWindow
{
    public Chapter Chapter;
    public int Start;
    public int End;
}

internal sealed class LoadedBook : IDisposable
{
    private const int TextWindowSize = 16000;
    private static readonly Encoding TextEncoding = new UnicodeEncoding(false, false);
    private readonly FileStream content;
    private readonly bool isEpub;
    public readonly List<ChapterLocation> Chapters = new List<ChapterLocation>();
    public readonly List<ContentsEntry> Contents = new List<ContentsEntry>();

    public LoadedBook(bool isEpub)
    {
        this.isEpub = isEpub;
        string path = Path.Combine(Path.GetTempPath(), "ReadingDesk-" + Guid.NewGuid().ToString("N") + ".tmp");
        content = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete, 16384, FileOptions.DeleteOnClose);
    }

    public StreamWriter OpenTextWriter()
    {
        return new StreamWriter(content, TextEncoding, 16384, true);
    }

    public void AddEpubChapter(Chapter chapter)
    {
        var location = new ChapterLocation { Name = chapter.Name, Position = content.Position, Length = chapter.Text.Length };
        using (var writer = new BinaryWriter(content, Encoding.UTF8, true))
            writer.Write(chapter.Rtf);
        // Keep the same character offsets as the rendered EPUB, without parsing RTF during a search.
        location.TextPosition = content.Position;
        using (var writer = OpenTextWriter()) writer.Write(chapter.Text);
        Chapters.Add(location);
    }

    public FileStream OpenSearchStream()
    {
        // The reader and the worker must not share a seek position. The last handle
        // closes the temporary book even when a search is cancelled during a book switch.
        content.Flush();
        return new FileStream(content.Name, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan);
    }

    public ChapterWindow ReadWindow(int index, int offset, int matchLength = 0)
    {
        var location = Chapters[index];
        if (isEpub)
        {
            content.Position = location.Position;
            using (var reader = new BinaryReader(content, Encoding.UTF8, true))
                return new ChapterWindow { Chapter = new Chapter { Name = location.Name, Rtf = reader.ReadString() } };
        }

        int anchor = Math.Min(Math.Max(0, location.Length - 1), offset);
        int grid = anchor / TextWindowSize * TextWindowSize;
        int start = FindBoundary(location, grid);
        int end = FindBoundary(location, grid + TextWindowSize);
        if (anchor >= end && end < location.Length)
        {
            start = end;
            end = FindBoundary(location, grid + 2 * TextWindowSize);
        }
        if (anchor + matchLength > end && end < location.Length)
            end = FindBoundary(location, grid + 2 * TextWindowSize);
        return new ChapterWindow
        {
            Start = start, End = end,
            Chapter = new Chapter { Name = location.Name, Text = ReadText(location, start, end - start) }
        };
    }

    private int FindBoundary(ChapterLocation chapter, int boundary)
    {
        if (boundary <= 0 || boundary >= chapter.Length) return Math.Min(chapter.Length, Math.Max(0, boundary));
        int scanStart = Math.Max(0, boundary - 240);
        string scan = ReadText(chapter, scanStart, boundary - scanStart + 1);
        int lineBreak = scan.LastIndexOf('\n', scan.Length - 2);
        if (lineBreak >= 0) return scanStart + lineBreak + 1;
        return char.IsLowSurrogate(scan[scan.Length - 1]) ? boundary - 1 : boundary;
    }

    private string ReadText(ChapterLocation chapter, int offset, int length)
    {
        content.Position = chapter.Position + 2L * offset;
        var characters = new char[length];
        using (var reader = new StreamReader(content, TextEncoding, false, 16384, true))
            if (reader.ReadBlock(characters, 0, characters.Length) != characters.Length)
                throw new EndOfStreamException("暂存的小说章节不完整。");
        return new string(characters);
    }

    public void AddFallbackContents(IList<Chapter> navigation = null)
    {
        for (int index = 0; index < Chapters.Count; index++)
        {
            var chapter = Chapters[index];
            Contents.Add(new ContentsEntry { Name = chapter.Name, Chapter = index });
            if (navigation == null) continue;
            var headings = navigation[index].Headings;
            int baseLevel = headings.Count == 0 ? 0 : headings.Min(heading => heading.Level);
            foreach (var heading in headings)
            {
                if (heading.Offset == 0 && heading.Name == chapter.Name) continue;
                Contents.Add(new ContentsEntry
                {
                    Name = heading.Name, Chapter = index, Offset = heading.Offset,
                    Level = Chapters.Count == 1 ? heading.Level - baseLevel + 1 : 1
                });
            }
        }
    }

    public void Dispose() { content.Dispose(); }
}

internal static class Books
{
    private const int MaxTextBytes = 64 * 1024 * 1024;
    private const long MaxBookBytes = 512L * 1024 * 1024;
    private static readonly Regex TextHeading = new Regex(@"^[ \t\u3000]*(第[0-9０-９零〇一二三四五六七八九十百千万两壹贰叁肆伍陆柒捌玖拾]+[章节回卷部集][^\r\n]{0,80}|(?:序章|楔子|尾声|后记)[ \t]*(?:[：:][^\r\n]{0,70})?)[ \t]*\r?$");

    public static LoadedBook Load(string path)
    {
        return Path.GetExtension(path).Equals(".epub", StringComparison.OrdinalIgnoreCase)
            ? LoadEpub(path) : LoadText(path);
    }

    private static LoadedBook LoadText(string path)
    {
        if (new FileInfo(path).Length > MaxBookBytes)
            throw new InvalidDataException("TXT 大小超过 512 MiB。");
        try { return IndexText(path, new UTF8Encoding(false, true), true); }
        catch (DecoderFallbackException) { return IndexText(path, Encoding.GetEncoding("GB18030"), false); }
    }

    private static LoadedBook IndexText(string path, Encoding encoding, bool detectBom)
    {
        var result = new LoadedBook(false);
        try
        {
            var indexer = new TextIndexer(result);
            using (var reader = new StreamReader(path, encoding, detectBom))
            using (var writer = result.OpenTextWriter())
                indexer.Scan(reader, writer);
            if (result.Chapters.Count == 0)
                throw new InvalidDataException("文件没有正文，或文本编码无法识别。");
            result.AddFallbackContents();
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    private sealed class TextIndexer
    {
        private readonly LoadedBook book;
        private readonly StringBuilder heading = new StringBuilder(256);
        private int position;
        private int chapterStart = -1, chapterEnd;
        private int lineStart = -1, lineEnd;
        private string title;
        private bool longHeading;

        public TextIndexer(LoadedBook book) { this.book = book; }

        public void Scan(TextReader reader, TextWriter writer)
        {
            var buffer = new char[16384];
            bool previousCr = false;
            int count;
            while ((count = reader.Read(buffer, 0, buffer.Length)) != 0)
            {
                int output = 0;
                for (int i = 0; i < count; i++)
                {
                    char character = buffer[i];
                    if (character == '\0') throw new InvalidDataException("文件没有正文，或文本编码无法识别。");
                    // Match the same logical character offsets used by RichEdit for CRLF, LF and CR.
                    if (character != '\n' || !previousCr)
                    {
                        buffer[output++] = character == '\r' ? '\n' : character;
                        if (!char.IsWhiteSpace(character))
                        {
                            if (lineStart < 0) lineStart = position;
                            lineEnd = position + 1;
                        }
                        position++;
                    }
                    previousCr = character == '\r';
                    if (character == '\n') EndLine();
                    else if (heading.Length != 0 || (character != ' ' && character != '\t' && character != '\u3000'))
                    {
                        if (heading.Length < 256) heading.Append(character);
                        else if (character != ' ' && character != '\t' && character != '\r') longHeading = true;
                    }
                }
                writer.Write(buffer, 0, output);
            }
            EndLine();
            AddChapter(title ?? "正文");
        }

        private void EndLine()
        {
            if (lineStart >= 0)
            {
                if (!longHeading && heading.Length != 0)
                {
                    Match match = TextHeading.Match(heading.ToString());
                    if (match.Success)
                    {
                        AddChapter(title ?? "开篇");
                        title = match.Value.Trim();
                        chapterStart = -1;
                    }
                }
                if (chapterStart < 0) chapterStart = lineStart;
                chapterEnd = lineEnd;
            }
            lineStart = -1;
            heading.Clear();
            longHeading = false;
        }

        private void AddChapter(string name)
        {
            if (chapterStart < 0) return;
            book.Chapters.Add(new ChapterLocation
            {
                Name = name, Position = 2L * chapterStart, Length = chapterEnd - chapterStart
            });
        }
    }

    private static LoadedBook LoadEpub(string path)
    {
        var result = new LoadedBook(true);
        try
        {
            using (var archive = ZipFile.OpenRead(path)) IndexEpub(archive, result);
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    private static void IndexEpub(ZipArchive archive, LoadedBook result)
    {
        var chapterPaths = new Dictionary<string, int>(StringComparer.Ordinal);
        var navigation = new List<Chapter>();
        var container = ReadXml(archive, "META-INF/container.xml");
        var rootFile = container.Descendants().FirstOrDefault(node => node.Name.LocalName == "rootfile");
        string packagePath = rootFile == null ? null : (string)rootFile.Attribute("full-path");
        if (string.IsNullOrWhiteSpace(packagePath)) throw new InvalidDataException("EPUB 缺少书籍索引。");
        var package = ReadXml(archive, packagePath);
        var manifest = package.Root.Elements().First(node => node.Name.LocalName == "manifest")
            .Elements().ToDictionary(node => (string)node.Attribute("id"));
        var spine = package.Root.Elements().First(node => node.Name.LocalName == "spine");
        long totalBytes = 0;

        foreach (var item in spine.Elements().Where(node => node.Name.LocalName == "itemref"))
        {
            XElement entry;
            if (!manifest.TryGetValue((string)item.Attribute("idref") ?? "", out entry) ||
                (string)entry.Attribute("media-type") != "application/xhtml+xml")
                continue;
            string chapterPath, fragment;
            if (!TryResolve(packagePath, (string)entry.Attribute("href"), out chapterPath, out fragment))
                throw new InvalidDataException("EPUB 包含外部章节地址。");
            totalBytes += FindEntry(archive, chapterPath).Length;
            if (totalBytes > MaxBookBytes)
                throw new InvalidDataException("EPUB 正文章节总大小超过 512 MiB。");
            var document = ReadXml(archive, chapterPath);
            var body = document.Descendants().FirstOrDefault(node => node.Name.LocalName == "body");
            if (body == null)
                continue;
            var chapter = EpubLayout.Read(body, "章节 " + (result.Chapters.Count + 1));
            if (chapter.Text.Length == 0) continue;
            if (!chapterPaths.ContainsKey(chapterPath)) chapterPaths.Add(chapterPath, result.Chapters.Count);
            result.AddEpubChapter(chapter);
            chapter.Text = chapter.Rtf = null;
            navigation.Add(chapter);
        }
        var nav = manifest.Values.FirstOrDefault(item => HasToken((string)item.Attribute("properties"), "nav"));
        XElement ncx;
        if (!manifest.TryGetValue((string)spine.Attribute("toc") ?? "", out ncx))
            ncx = manifest.Values.FirstOrDefault(item => (string)item.Attribute("media-type") == "application/x-dtbncx+xml");
        ReadContents(archive, packagePath, nav, false, result, chapterPaths, navigation);
        if (result.Contents.Count == 0) ReadContents(archive, packagePath, ncx, true, result, chapterPaths, navigation);
        if (result.Chapters.Count == 0)
            throw new InvalidDataException("EPUB 没有可显示的文字正文。");
        if (result.Contents.Count == 0) result.AddFallbackContents(navigation);
    }

    private static bool HasToken(string value, string token)
    {
        return !string.IsNullOrEmpty(value) && value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Contains(token);
    }

    private static bool TryResolve(string from, string href, out string path, out string fragment)
    {
        path = fragment = null;
        var origin = new Uri("https://epub.invalid/" + string.Join("/", from.Split('/').Select(Uri.EscapeDataString)));
        Uri target;
        if (string.IsNullOrWhiteSpace(href) || !Uri.TryCreate(origin, href, out target) ||
            target.Scheme != origin.Scheme || target.Host != origin.Host || target.Port != origin.Port)
            return false;
        path = Uri.UnescapeDataString(target.AbsolutePath.Substring(1));
        fragment = Uri.UnescapeDataString(target.Fragment.TrimStart('#'));
        return true;
    }

    private static void ReadContents(ZipArchive archive, string packagePath, XElement manifestItem, bool ncx,
        LoadedBook book, Dictionary<string, int> chapterPaths, IList<Chapter> navigation)
    {
        string path, fragment;
        if (manifestItem == null || !TryResolve(packagePath, (string)manifestItem.Attribute("href"), out path, out fragment))
            return;
        try
        {
            var document = ReadXml(archive, path);
            var toc = ncx ? document.Descendants().FirstOrDefault(node => node.Name.LocalName == "navMap") :
                document.Descendants().FirstOrDefault(node => node.Name.LocalName == "nav" &&
                    node.Attributes().Any(attribute => attribute.Name.LocalName == "type" && HasToken(attribute.Value, "toc")));
            if (toc == null) return;
            string itemName = ncx ? "navPoint" : "li";
            var entries = new List<ContentsEntry>();
            foreach (var node in toc.Descendants().Where(node => node.Name.LocalName == itemName))
            {
                var label = node.Elements().FirstOrDefault(child => ncx ? child.Name.LocalName == "navLabel" :
                    child.Name.LocalName == "a" || child.Name.LocalName == "span");
                if (label == null) continue;
                string name = Regex.Replace(label.Value, @"\s+", " ").Trim();
                if (name.Length == 0) continue;
                var link = ncx ? node.Elements().FirstOrDefault(child => child.Name.LocalName == "content") : label;
                string target, anchor;
                int chapter = -1;
                int offset = 0;
                if (link != null && TryResolve(path, (string)link.Attribute(ncx ? "src" : "href"), out target, out anchor))
                {
                    int index;
                    if (chapterPaths.TryGetValue(target, out index))
                    {
                        chapter = index;
                        if (anchor.Length > 0) navigation[index].Anchors.TryGetValue(anchor, out offset);
                    }
                }
                int level = node.Ancestors().TakeWhile(parent => parent != toc).Count(parent => parent.Name.LocalName == itemName);
                entries.Add(new ContentsEntry { Name = name, Chapter = chapter, Offset = offset, Level = level });
            }
            if (entries.Any(entry => entry.Chapter >= 0)) book.Contents.AddRange(entries);
        }
        catch (InvalidDataException) { }
        catch (XmlException) { }
    }

    private static ZipArchiveEntry FindEntry(ZipArchive archive, string path)
    {
        var entry = archive.GetEntry(path) ?? archive.GetEntry(path.Replace('/', '\\'));
        if (entry == null || entry.Length > MaxTextBytes)
            throw new InvalidDataException("EPUB 缺少章节文件，或单个文件超过 64 MB。");
        return entry;
    }

    private static XDocument ReadXml(ZipArchive archive, string path)
    {
        using (var stream = FindEntry(archive, path).Open())
        using (var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, MaxCharactersInDocument = MaxTextBytes }))
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

}
