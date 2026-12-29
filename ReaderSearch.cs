using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

internal struct SearchPosition
{
    internal readonly int Chapter, Offset;
    internal SearchPosition(int chapter, int offset) { Chapter = chapter; Offset = offset; }
}

internal sealed class SearchHit
{
    internal SearchPosition Position;
    internal string Preview;
    internal int MatchStart;
    public override string ToString() { return Preview; }
}

// Pages are scoped to one LoadedBook. A continuation is the first unseen match,
// so even a single-character search never has to retain a book's worth of hits.
internal sealed class SearchPage
{
    internal const int Limit = 200;
    internal readonly string Query;
    internal readonly SearchPosition Start;
    internal readonly List<SearchHit> Hits = new List<SearchHit>();
    internal SearchPosition? Next;

    internal SearchPage(string query, SearchPosition start) { Query = query; Start = start; }

    internal void Scan(Stream stream, IList<ChapterLocation> chapters, CancellationToken token, IProgress<SearchHit[]> progress)
    {
        const int block = 32768, before = 6, after = 32;
        var buffer = new byte[2 * (block + before + Query.Length + after)];
        int sent = 0;
        for (int i = Start.Chapter; i < chapters.Count; i++)
        {
            var chapter = chapters[i];
            for (int at = i == Start.Chapter ? Start.Offset : 0; at < chapter.Length; at += block)
            {
                token.ThrowIfCancellationRequested();
                // Include neighbouring text for excerpts and matches crossing a block.
                // Only emit matches starting inside this block.
                int left = Math.Max(0, at - before);
                int right = Math.Min(chapter.Length, at + block);
                int bytes = 2 * (Math.Min(chapter.Length, right + Query.Length + after) - left);
                stream.Position = (chapter.TextPosition ?? chapter.Position) + 2L * left;
                for (int read = 0; read < bytes;)
                {
                    int count = stream.Read(buffer, read, bytes - read);
                    if (count == 0) throw new EndOfStreamException("无法读取完整的章节内容。");
                    read += count;
                }
                string chunk = Encoding.Unicode.GetString(buffer, 0, bytes);
                int pos = at - left;
                while ((pos = chunk.IndexOf(Query, pos, StringComparison.OrdinalIgnoreCase)) >= 0 && pos + left < right)
                {
                    token.ThrowIfCancellationRequested();
                    var location = new SearchPosition(i, left + pos);
                    if (Hits.Count == Limit) { Next = location; return; }
                    int from = Math.Max(0, pos - before);
                    int to = Math.Min(chunk.Length, pos + Query.Length + after);
                    if (from < pos && char.IsLowSurrogate(chunk[from])) from++;
                    if (to > pos + Query.Length && char.IsHighSurrogate(chunk[to - 1])) to--;
                    Hits.Add(new SearchHit {
                        Position = location, MatchStart = pos - from,
                        Preview = chunk.Substring(from, to - from).Replace('\n', ' ').Replace('\t', ' ')
                    });
                    if (progress != null && Hits.Count - sent == 20)
                    {
                        progress.Report(Hits.GetRange(sent, 20).ToArray());
                        sent = Hits.Count;
                    }
                    pos++;
                }
            }
        }
    }
}
