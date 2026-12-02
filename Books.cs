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
    public int Chapter { get; set; }
    public int Offset { get; set; }

    public override string ToString() { return Name; }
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

internal sealed class LoadedBook
{
    public readonly List<Chapter> Chapters = new List<Chapter>();
    public readonly List<ContentsEntry> Contents = new List<ContentsEntry>();

    public void AddFallbackContents()
    {
        for (int index = 0; index < Chapters.Count; index++)
        {
            var chapter = Chapters[index];
            Contents.Add(new ContentsEntry { Name = chapter.Name, Chapter = index });
            int baseLevel = chapter.Headings.Count == 0 ? 0 : chapter.Headings.Min(heading => heading.Level);
            foreach (var heading in chapter.Headings)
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
}

internal static class Books
{
    private const int MaxTextBytes = 64 * 1024 * 1024;

    public static LoadedBook Load(string path)
    {
        return Path.GetExtension(path).Equals(".epub", StringComparison.OrdinalIgnoreCase)
            ? LoadEpub(path) : LoadText(path);
    }

    private static LoadedBook LoadText(string path)
    {
        if (new FileInfo(path).Length > MaxTextBytes)
            throw new InvalidDataException("TXT 大小超过 64 MB。");
        byte[] bytes = File.ReadAllBytes(path);
        string content;
        using (var stream = new MemoryStream(bytes))
        using (var reader = new StreamReader(stream, new UTF8Encoding(false, true), true))
        {
            try { content = reader.ReadToEnd(); }
            catch (DecoderFallbackException) { content = Encoding.GetEncoding("GB18030").GetString(bytes); }
        }
        if (string.IsNullOrWhiteSpace(content) || content.IndexOf('\0') >= 0)
            throw new InvalidDataException("文件没有正文，或文本编码无法识别。");

        var result = new LoadedBook();
        var headings = Regex.Matches(content, @"^[ \t\u3000]*(第[0-9０-９零〇一二三四五六七八九十百千万两壹贰叁肆伍陆柒捌玖拾]+[章节回卷部集][^\r\n]{0,80}|(?:序章|楔子|尾声|后记)[ \t]*(?:[：:][^\r\n]{0,70})?)[ \t]*\r?$", RegexOptions.Multiline);
        for (int index = 0; index <= headings.Count; index++)
        {
            int start = index == 0 ? 0 : headings[index - 1].Index;
            int end = index == headings.Count ? content.Length : headings[index].Index;
            string body = content.Substring(start, end - start).Trim();
            if (body.Length > 0)
                result.Chapters.Add(new Chapter { Name = index == 0 ? (headings.Count == 0 ? "正文" : "开篇") : headings[index - 1].Value.Trim(), Text = body });
        }
        result.AddFallbackContents();
        return result;
    }

    private static LoadedBook LoadEpub(string path)
    {
        var result = new LoadedBook();
        var chapterPaths = new Dictionary<string, int>(StringComparer.Ordinal);
        using (var archive = ZipFile.OpenRead(path))
        {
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
                if (totalBytes > MaxTextBytes)
                    throw new InvalidDataException("EPUB 正文章节总大小超过 64 MB。");
                var document = ReadXml(archive, chapterPath);
                var body = document.Descendants().FirstOrDefault(node => node.Name.LocalName == "body");
                if (body == null)
                    continue;
                var chapter = EpubLayout.Read(body, "章节 " + (result.Chapters.Count + 1));
                if (chapter.Text.Length == 0) continue;
                if (!chapterPaths.ContainsKey(chapterPath)) chapterPaths.Add(chapterPath, result.Chapters.Count);
                result.Chapters.Add(chapter);
            }
            var nav = manifest.Values.FirstOrDefault(item => HasToken((string)item.Attribute("properties"), "nav"));
            XElement ncx;
            if (!manifest.TryGetValue((string)spine.Attribute("toc") ?? "", out ncx))
                ncx = manifest.Values.FirstOrDefault(item => (string)item.Attribute("media-type") == "application/x-dtbncx+xml");
            ReadContents(archive, packagePath, nav, false, result, chapterPaths);
            if (result.Contents.Count == 0) ReadContents(archive, packagePath, ncx, true, result, chapterPaths);
        }
        if (result.Chapters.Count == 0)
            throw new InvalidDataException("EPUB 没有可显示的文字正文。");
        if (result.Contents.Count == 0) result.AddFallbackContents();
        return result;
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
        LoadedBook book, Dictionary<string, int> chapterPaths)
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
                        if (anchor.Length > 0) book.Chapters[index].Anchors.TryGetValue(anchor, out offset);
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
