using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

internal sealed class EpubLayout
{
    private enum ParagraphKind { Body, Heading, Quote, List, Verse, Caption, Code }
    [Flags]
    private enum Emphasis { None = 0, Bold = 1, Italic = 2, Underline = 4, Superscript = 8, Subscript = 16 }

    private static readonly HashSet<string> Sections = new HashSet<string>(new[]
        { "body", "main", "section", "article", "aside", "div", "header", "footer", "figure", "ul", "ol", "dl", "table", "tr" });
    private static readonly HashSet<string> Ignored = new HashSet<string>(new[]
        { "head", "script", "style", "svg", "nav", "audio", "video", "iframe", "object" });

    private readonly Chapter chapter = new Chapter();
    private readonly StringBuilder text = new StringBuilder();
    private const string Header = @"{\rtf1\ansi\ansicpg936\deff0{\fonttbl{\f0\fnil\fcharset134 Microsoft YaHei;}{\f1\fmodern Consolas;}}\viewkind4\uc1 ";
    private readonly StringBuilder rtf = new StringBuilder(Header);
    private static readonly Regex FontSize = new Regex(@"(?<!\\)\\fs(\d+)");
    private readonly StringBuilder paragraph = new StringBuilder();
    private readonly StringBuilder decorated = new StringBuilder();
    private ParagraphKind kind;
    private int headingLevel;
    private bool pendingSpace;

    public static Chapter Read(XElement body, string defaultName)
    {
        var layout = new EpubLayout();
        layout.Render(body, ParagraphKind.Body, 0, Emphasis.None, 0);
        layout.Flush();
        layout.chapter.Text = layout.text.ToString();
        layout.chapter.Rtf = layout.rtf.Append('}').ToString();
        layout.chapter.Name = layout.chapter.Headings.Count > 0 ? layout.chapter.Headings[0].Name : defaultName;
        return layout.chapter;
    }

    public static string WithTypography(Chapter chapter, string family, int size)
    {
        var fontName = new StringBuilder();
        foreach (char character in family)
        {
            if (character >= 32 && character < 127) AppendLiteral(fontName, character);
            else
            {
                foreach (byte encoded in Encoding.GetEncoding(936).GetBytes(new[] { character }))
                    fontName.Append(@"\'").Append(encoded.ToString("x2", CultureInfo.InvariantCulture));
            }
        }
        string markup = chapter.Rtf;
        if (markup == null)
        {
            var output = new StringBuilder(Header);
            output.Append(@"\pard\f0\fs26\sl300\slmult1\sa110 ");
            foreach (char character in chapter.Text.Replace("\r\n", "\n").Replace('\r', '\n'))
                if (character == '\n') output.Append(@"\par ");
                else AppendLiteral(output, character);
            markup = output.Append('}').ToString();
        }
        if (size != 13)
            markup = FontSize.Replace(markup, match => @"\fs" +
                Math.Round(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * size / 13.0).ToString(CultureInfo.InvariantCulture));
        return markup.Replace("Microsoft YaHei;", fontName + ";");
    }

    private void Render(XElement element, ParagraphKind inherited, int level, Emphasis emphasis, int depth)
    {
        if (depth > 128) return;
        string tag = element.Name.LocalName;
        if (Ignored.Contains(tag) || element.Attribute("hidden") != null) return;
        if (tag == "br")
        {
            if (paragraph.Length > 0 && paragraph[paragraph.Length - 1] != '\n')
            {
                paragraph.Append('\n');
                decorated.Append(@"\line ");
                pendingSpace = false;
            }
            return;
        }

        bool heading = tag.Length == 2 && tag[0] == 'h' && tag[1] >= '1' && tag[1] <= '6';
        ParagraphKind role = inherited;
        if (heading) { role = ParagraphKind.Heading; level = tag[1] - '0'; }
        if (tag == "blockquote") role = ParagraphKind.Quote;
        if (tag == "li" || tag == "dd" || tag == "dt") role = ParagraphKind.List;
        if (tag == "pre") role = ParagraphKind.Code;
        if (tag == "figcaption" || tag == "caption" || tag == "img") role = ParagraphKind.Caption;
        if (tag == "address") role = ParagraphKind.Verse;
        bool block = heading || Sections.Contains(tag) || tag == "p" || role != inherited || tag == "li";
        if (block) Flush();

        var id = element.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == "id");
        string anchor = id == null && tag == "a" ? (string)element.Attribute("name") : id == null ? null : id.Value;
        if (!string.IsNullOrEmpty(anchor) && !chapter.Anchors.ContainsKey(anchor))
            chapter.Anchors.Add(anchor, text.Length + (text.Length > 0 ? 1 : 0) + paragraph.Length);

        if (tag == "b" || tag == "strong") emphasis |= Emphasis.Bold;
        if (tag == "i" || tag == "em" || tag == "cite") emphasis |= Emphasis.Italic;
        if (tag == "u") emphasis |= Emphasis.Underline;
        if (tag == "sup") emphasis |= Emphasis.Superscript;
        if (tag == "sub") emphasis |= Emphasis.Subscript;
        if (tag == "li") Append("• ", role, level, emphasis);
        if (tag == "img") Append((string)element.Attribute("alt") ?? "", role, level, emphasis);
        foreach (XNode child in element.Nodes())
        {
            var childElement = child as XElement;
            var childText = child as XText;
            if (childElement != null) Render(childElement, role, level, emphasis, depth + 1);
            else if (childText != null) Append(childText.Value, role, level, emphasis);
        }
        if (block) Flush();
    }

    private void Append(string value, ParagraphKind role, int level, Emphasis emphasis)
    {
        if (value.Length == 0) return;
        if (paragraph.Length == 0) { kind = role; headingLevel = level; }
        decorated.Append('{');
        if ((emphasis & Emphasis.Bold) != 0) decorated.Append(@"\b ");
        if ((emphasis & Emphasis.Italic) != 0) decorated.Append(@"\i ");
        if ((emphasis & Emphasis.Underline) != 0) decorated.Append(@"\ul ");
        if ((emphasis & Emphasis.Superscript) != 0) decorated.Append(@"\super ");
        if ((emphasis & Emphasis.Subscript) != 0) decorated.Append(@"\sub ");
        foreach (char character in value)
        {
            if (character == '\0' || character == '\r') continue;
            if (role == ParagraphKind.Code && character == '\n')
            {
                paragraph.Append('\n');
                decorated.Append(@"\line ");
                continue;
            }
            if (role != ParagraphKind.Code && (character == ' ' || character == '\t' || character == '\n'))
            {
                pendingSpace = paragraph.Length > 0 && paragraph[paragraph.Length - 1] != '\n';
                continue;
            }
            if (pendingSpace)
            {
                paragraph.Append(' ');
                decorated.Append(' ');
                pendingSpace = false;
            }
            paragraph.Append(character);
            AppendLiteral(decorated, character);
        }
        decorated.Append('}');
    }

    private static void AppendLiteral(StringBuilder output, char character)
    {
        if (character == '\\' || character == '{' || character == '}') output.Append('\\').Append(character);
        else if (character == '\t') output.Append(@"\tab ");
        else if (character >= 32 && character < 127) output.Append(character);
        else output.Append(@"\u").Append(((short)character).ToString(CultureInfo.InvariantCulture)).Append('?');
    }

    private void Flush()
    {
        if (paragraph.Length > 0)
        {
            if (text.Length > 0)
            {
                text.Append('\n');
                rtf.Append(@"\par ");
            }
            if (kind == ParagraphKind.Heading)
                chapter.Headings.Add(new ContentsEntry { Name = paragraph.ToString().Trim(), Offset = text.Length, Level = headingLevel });
            text.Append(paragraph);
            rtf.Append(@"\pard\plain\f0\fs26\sl300\slmult1 ");
            switch (kind)
            {
                case ParagraphKind.Heading:
                    rtf.Append(headingLevel == 1 ? @"\qc\fs44\sb120\sa240\b " : @"\ql\fs34\sb180\sa145\b ");
                    break;
                case ParagraphKind.Quote: rtf.Append(@"\li460\ri280\sa210\i "); break;
                case ParagraphKind.List: rtf.Append(@"\li390\sa105 "); break;
                case ParagraphKind.Caption: rtf.Append(@"\qc\fs23\sa150 "); break;
                case ParagraphKind.Code: rtf.Append(@"\f1\fs22\li180\sa160 "); break;
                case ParagraphKind.Verse: rtf.Append(@"\li300\sa180 "); break;
                default: rtf.Append(@"\fi520\sa135 "); break;
            }
            rtf.Append(decorated);
        }
        paragraph.Clear();
        decorated.Clear();
        pendingSpace = false;
    }
}
