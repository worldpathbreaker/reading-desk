using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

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

    internal long EstimatedBytes
    {
        get { return 128L + Query.Length * 2 + Hits.Capacity * 8 + Hits.Sum(h => 64L + h.Preview.Length * 2); }
    }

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

internal sealed class SearchResultsList : ListBox
{
    internal LoadedBook Book;
    internal int MatchLength;
    internal SearchResultsList()
    {
        AccessibleName = "全文搜索结果";
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 58;
        IntegralHeight = false;
        BorderStyle = BorderStyle.None;
        BackColor = ReaderTheme.Surface;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count || Book == null) return;
        var hit = (SearchHit)Items[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;
        var g = e.Graphics;
        using (var bg = new SolidBrush(selected ? ReaderTheme.AccentSoft : BackColor))
            g.FillRectangle(bg, e.Bounds);
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        var row = new Rectangle(e.Bounds.Left + 9, e.Bounds.Top + 6, Math.Max(1, e.Bounds.Width - 18), 21);
        TextRenderer.DrawText(g, Book.Chapters[hit.Position.Chapter].Name, ReaderTheme.Strong, row,
            selected ? ReaderTheme.AccentHover : ReaderTheme.Ink, flags | TextFormatFlags.EndEllipsis);
        row.Y += 23;
        var parts = new[] { hit.Preview.Substring(0, hit.MatchStart),
            hit.Preview.Substring(hit.MatchStart, MatchLength), hit.Preview.Substring(hit.MatchStart + MatchLength) };
        for (int i = 0; i < parts.Length && row.Width > 0; i++)
        {
            if (parts[i].Length == 0) continue;
            var font = i == 1 ? ReaderTheme.Strong : ReaderTheme.Interface;
            int width = TextRenderer.MeasureText(g, parts[i], font, Size.Empty, flags).Width;
            TextRenderer.DrawText(g, parts[i], font, row, i == 1 ? ReaderTheme.Accent : ReaderTheme.Muted, flags | TextFormatFlags.EndEllipsis);
            row.X += width;
            row.Width -= width;
        }
        using (var line = new Pen(ReaderTheme.Side))
            g.DrawLine(line, e.Bounds.Left + 8, e.Bounds.Bottom - 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);
    }
}

internal sealed partial class ReaderWindow
{
    private readonly ReaderButton searchButton = new ReaderButton();
    private readonly Panel searchPanel = new Panel();
    private readonly TextBox searchInput = new TextBox();
    private readonly SearchResultsList searchResults = new SearchResultsList();
    private readonly Label searchStatus = new Label();
    private readonly ReaderButton searchBack = new ReaderButton();
    private readonly ReaderButton olderMatches = new ReaderButton();
    private readonly ReaderButton newerMatches = new ReaderButton();
    private readonly System.Windows.Forms.Timer searchDelay = new System.Windows.Forms.Timer { Interval = 300 };
    private readonly List<SearchPage> searchCache = new List<SearchPage>();
    private readonly List<SearchPosition> pageStarts = new List<SearchPosition>();
    private CancellationTokenSource searchJob;
    private SearchPage currentResults;
    private SearchPosition? searchOrigin;
    private bool searchOpen;

    private void BuildSearch()
    {
        searchButton.Font = ReaderTheme.Interface;
        ConfigureButton(searchButton, "搜索", ReaderGlyph.Search, ReaderButtonStyle.Plain, ReaderTheme.Side);
        hints.SetToolTip(searchButton, "搜索本书全文 (Ctrl+F)");
        searchButton.Click += delegate { SetSearchOpen(!searchOpen); };
        searchPanel.BackColor = ReaderTheme.Surface;
        searchPanel.Visible = false;
        var header = new Panel { Dock = DockStyle.Top, Height = 83, BackColor = searchPanel.BackColor };
        var box = new ReaderToolbarGroup { BackColor = Color.White };
        searchInput.BorderStyle = BorderStyle.None;
        searchInput.BackColor = box.BackColor;
        searchInput.ForeColor = ReaderTheme.Ink;
        searchInput.Font = ReaderTheme.Interface;
        searchInput.AccessibleName = "搜索本书全文";
        searchInput.MaxLength = 128;
        var run = new ReaderButton { Glyph = ReaderGlyph.Search, GlyphOnly = true, BackColor = box.BackColor, AccessibleName = "搜索" };
        run.Click += delegate { StartNewSearch(); };
        hints.SetToolTip(run, "搜索本书全文 (Enter)");
        var erase = new ReaderButton { Glyph = ReaderGlyph.Close, GlyphOnly = true, BackColor = box.BackColor,
            Visible = false, AccessibleName = "清空关键词" };
        hints.SetToolTip(erase, "清空关键词并停止搜索");
        erase.Click += delegate { searchInput.Clear(); searchInput.Focus(); };
        box.Controls.AddRange(new Control[] { run, searchInput, erase });
        var close = new ReaderButton { Text = "收起", Font = ReaderTheme.Interface, BackColor = header.BackColor, AccessibleName = "收起搜索面板" };
        close.Click += delegate { SetSearchOpen(false); };
        hints.SetToolTip(close, "关闭搜索 (Esc)");
        searchStatus.TextAlign = ContentAlignment.MiddleLeft;
        searchStatus.ForeColor = ReaderTheme.Muted;
        searchStatus.AutoEllipsis = true;
        searchStatus.Text = "输入关键词，搜索本书全文";
        olderMatches.Glyph = ReaderGlyph.Previous;
        newerMatches.Glyph = ReaderGlyph.Next;
        foreach (var button in new[] { olderMatches, newerMatches })
        {
            button.BackColor = header.BackColor;
            button.GlyphOnly = true;
            button.Enabled = false;
            button.AccessibleName = button == olderMatches ? "上一页搜索结果" : "下一页搜索结果";
            hints.SetToolTip(button, button.AccessibleName);
        }
        olderMatches.Click += delegate { ChangeSearchPage(-1, false); };
        newerMatches.Click += delegate { ChangeSearchPage(1, false); };
        var compactBack = new ReaderButton { Glyph = ReaderGlyph.Back, GlyphOnly = true, BackColor = header.BackColor,
            AccessibleName = "返回原阅读位置", Enabled = false };
        hints.SetToolTip(compactBack, "返回原阅读位置 (Alt+←)");
        compactBack.Click += delegate { ReturnFromSearch(); };
        searchBack.EnabledChanged += delegate { compactBack.Enabled = searchBack.Enabled; };
        header.Controls.AddRange(new Control[] { box, close, compactBack, searchStatus, olderMatches, newerMatches });
        header.Layout += delegate
        {
            int width = header.ClientSize.Width;
            bool compact = header.Height < 80;
            int top = compact ? 4 : 9;
            int row = compact ? 40 : 47;
            box.SetBounds(9, top, Math.Max(1, width - 64), 34);
            run.SetBounds(1, 1, 32, 32);
            erase.SetBounds(box.Width - 31, 3, 28, 28);
            searchInput.SetBounds(35, (34 - searchInput.PreferredHeight) / 2, Math.Max(1, box.Width - 68), searchInput.PreferredHeight);
            close.SetBounds(width - 51, top + 1, 46, 32);
            compactBack.SetBounds(6, row, 30, 30);
            compactBack.Visible = compact;
            int start = compact ? 39 : 10;
            searchStatus.SetBounds(start, row, Math.Max(1, width - start - 72), 30);
            olderMatches.SetBounds(width - 70, row, 30, 30);
            newerMatches.SetBounds(width - 39, row, 30, 30);
        };
        searchBack.Dock = DockStyle.Bottom;
        ConfigureButton(searchBack, "返回原阅读位置", ReaderGlyph.Back, ReaderButtonStyle.Outline, searchPanel.BackColor);
        searchBack.Enabled = false;
        searchBack.Click += delegate { ReturnFromSearch(); };
        hints.SetToolTip(searchBack, "返回原阅读位置 (Alt+←)");
        searchResults.Dock = DockStyle.Fill;
        searchResults.MouseClick += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) JumpToMatch(searchResults.IndexFromPoint(e.Location));
        };
        searchResults.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; JumpToMatch(searchResults.SelectedIndex); }
        };
        searchPanel.Controls.AddRange(new Control[] { searchResults, searchBack, header });
        searchPanel.Resize += delegate
        {
            bool compact = searchPanel.Height < 180;
            header.Height = compact ? 74 : 83;
            searchBack.Visible = !compact;
        };
        readingArea.Controls.Add(searchPanel);
        searchDelay.Tick += delegate { StartNewSearch(); };
        searchInput.TextChanged += delegate
        {
            StopSearch();
            ResetMatches();
            pageStarts.Clear();
            erase.Visible = searchInput.TextLength > 0;
            if (searchInput.Text.Trim().Length > 0) searchDelay.Start();
        };
        searchInput.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (searchResults.Items.Count > 0) JumpToMatch(0);
                else StartNewSearch();
            }
            else if (e.KeyCode == Keys.Down && searchResults.Items.Count > 0)
            {
                e.SuppressKeyPress = true;
                searchResults.Focus();
                searchResults.SelectedIndex = 0;
            }
        };
    }

    private void SetSearchOpen(bool open)
    {
        if (open && activeBook == null) return;
        if (open && readingOnly) SetReadingOnly(false);
        if (open && contentsOpen) SetContentsOpen(false);
        if (searchOpen != open)
        {
            if (paper.Visible) SaveProgress();
            int offset = activeBook == null ? 0 : activeBook.Offset;
            searchOpen = open;
            searchButton.ReaderStyle = open ? ReaderButtonStyle.HeaderSelected : ReaderButtonStyle.Plain;
            LayoutContents();
            if (paper.Visible && activeBook != null) ScrollToOffset(offset);
        }
        if (open) { searchInput.Focus(); searchInput.SelectAll(); }
        else if (activeBook != null) FocusLocalReading();
    }

    private void StopSearch()
    {
        searchDelay.Stop();
        if (searchJob != null) { searchJob.Cancel(); searchJob = null; }
    }

    private void ResetMatches()
    {
        currentResults = null;
        hints.SetToolTip(searchStatus, null);
        searchResults.Items.Clear();
        searchResults.Book = null;
        olderMatches.Enabled = newerMatches.Enabled = false;
        searchStatus.Text = "输入关键词，搜索本书全文";
    }

    private void StartNewSearch()
    {
        StopSearch();
        pageStarts.Clear();
        if (searchInput.Text.Trim().Length == 0) { searchInput.Focus(); return; }
        pageStarts.Add(new SearchPosition(0, 0));
        LoadSearchPage(0);
    }

    private void ChangeSearchPage(int direction, bool jump)
    {
        if (currentResults == null || searchJob != null) return;
        if (direction > 0 && currentResults.Next.HasValue) pageStarts.Add(currentResults.Next.Value);
        else if (direction < 0 && pageStarts.Count > 1) pageStarts.RemoveAt(pageStarts.Count - 1);
        else return;
        LoadSearchPage(jump ? direction : 0);
    }

    private async void LoadSearchPage(int jump)
    {
        ResetMatches();
        string query = searchInput.Text.Trim();
        if (loadedBook == null || query.Length == 0) return;
        var start = pageStarts[pageStarts.Count - 1];
        var page = searchCache.Find(p => p.Query == query && p.Start.Chapter == start.Chapter && p.Start.Offset == start.Offset);
        var book = loadedBook;
        searchResults.Book = book;
        searchResults.MatchLength = query.Length;
        if (page == null)
        {
            searchStatus.Text = "正在搜索全文…";
            page = new SearchPage(query, start);
            using (var job = new CancellationTokenSource())
            {
                searchJob = job;
                var progress = new Progress<SearchHit[]>(batch =>
                {
                    if (job != searchJob || IsDisposed) return;
                    searchResults.Items.AddRange(batch);
                    searchStatus.Text = "搜索中 · 已找到 " + searchResults.Items.Count + " 处";
                });
                try
                {
                    using (var stream = book.OpenSearchStream())
                        await Task.Run(() => page.Scan(stream, book.Chapters, job.Token, progress), job.Token);
                    if (job != searchJob || IsDisposed) return;
                }
                catch (OperationCanceledException) { return; }
                catch (Exception error)
                {
                    if (job != searchJob || IsDisposed) return;
                    ResetMatches();
                    searchStatus.Text = "搜索失败，按回车重试";
                    hints.SetToolTip(searchStatus, error.Message);
                    return;
                }
                finally { if (searchJob == job) searchJob = null; }
            }
        }
        searchCache.Remove(page);
        searchCache.Insert(0, page);
        if (searchCache.Count > 8) searchCache.RemoveAt(8);
        currentResults = page;
        int shown = searchResults.Items.Count;
        if (shown < page.Hits.Count) searchResults.Items.AddRange(page.Hits.Skip(shown).ToArray());
        olderMatches.Enabled = pageStarts.Count > 1;
        newerMatches.Enabled = page.Next.HasValue;
        int first = (pageStarts.Count - 1) * SearchPage.Limit;
        int last = first + page.Hits.Count;
        searchStatus.Text = last == 0 ? "没有找到匹配内容" :
            page.Next.HasValue ? "第 " + (first + 1) + "–" + last + " 处 · 还有更多" : "共找到 " + last + " 处";
        if (jump != 0 && localSelected && !loadingBook) JumpToMatch(jump > 0 ? 0 : page.Hits.Count - 1);
    }

    private void StepMatch(int step)
    {
        int count = searchResults.Items.Count;
        if (count == 0) { SetSearchOpen(true); return; }
        int index = searchResults.SelectedIndex;
        int nextIndex = index < 0 ? (step > 0 ? 0 : count - 1) : index + step;
        if (nextIndex >= 0 && nextIndex < count) JumpToMatch(nextIndex);
        else if (step > 0 ? newerMatches.Enabled : olderMatches.Enabled) ChangeSearchPage(step, true);
        else if (searchJob == null && pageStarts.Count == 1 && !newerMatches.Enabled) JumpToMatch(step > 0 ? 0 : count - 1);
    }

    private void JumpToMatch(int index)
    {
        if (index < 0 || index >= searchResults.Items.Count || loadedBook != searchResults.Book) return;
        var hit = (SearchHit)searchResults.Items[index];
        searchResults.SelectedIndex = index;
        if (!searchOrigin.HasValue)
        {
            searchOrigin = new SearchPosition(activeChapter, paper.Visible ? CurrentOffset() : activeBook.Offset);
            searchBack.Enabled = true;
        }
        if (searchOpen && !paper.Visible) SetSearchOpen(false);
        if (contentsOpen) SetContentsOpen(false);
        int length = searchResults.MatchLength;
        var pos = hit.Position;
        try
        {
            if (activeChapter != pos.Chapter || pos.Offset < chapterWindowStart ||
                (chapterWindowEnd > 0 && pos.Offset + length > chapterWindowEnd))
                RenderChapter(pos.Chapter, pos.Offset, loadedBook.ReadWindow(pos.Chapter, pos.Offset, length), false);
            ScrollToOffset(pos.Offset);
            text.Select(pos.Offset - chapterWindowStart, length);
            if (!searchOpen) FocusLocalReading();
            UpdatePageControls();
            SaveQuietly();
        }
        catch (IOException error) { MessageBox.Show(this, error.Message, "无法打开搜索结果"); }
    }

    private void ReturnFromSearch()
    {
        if (!searchOrigin.HasValue) return;
        var origin = searchOrigin.Value;
        if (searchOpen) SetSearchOpen(false);
        if (contentsOpen) SetContentsOpen(false);
        ShowChapter(origin.Chapter, origin.Offset);
        searchOrigin = null;
        searchBack.Enabled = false;
        SaveQuietly();
    }

    private long CacheBytes()
    {
        long bytes = searchCache.Sum(p => p.EstimatedBytes) + 8L * pageStarts.Capacity + 2L * searchInput.TextLength;
        if (currentResults == null)
            foreach (SearchHit hit in searchResults.Items) bytes += 72L + 2L * hit.Preview.Length;
        return bytes;
    }

    private static string DataSize(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        return bytes < 1048576 ? (bytes / 1024.0).ToString("0.0") + " KB" : (bytes / 1048576.0).ToString("0.0") + " MB";
    }

    private void ClearSearchCache()
    {
        // Deliberately leave the loaded book, current viewport and return bookmark alone.
        StopSearch();
        searchInput.Clear();
        searchInput.ClearUndo();
        ResetMatches();
        pageStarts.Clear();
        pageStarts.TrimExcess();
        searchCache.Clear();
    }

    private void ForgetBookSearch()
    {
        ClearSearchCache();
        searchOrigin = null;
        searchBack.Enabled = false;
        if (searchOpen) SetSearchOpen(false);
    }

    private void ConfirmClearSearch()
    {
        using (var dialog = new Form
        {
            Text = "本地小说 · 搜索缓存", ClientSize = new Size(420, 270),
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            AutoScaleDimensions = new SizeF(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
            Font = ReaderTheme.Interface, BackColor = ReaderTheme.Paper, ForeColor = ReaderTheme.Ink,
            MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, ShowIcon = false
        })
        using (var refresh = new System.Windows.Forms.Timer { Interval = 500 })
        {
            var usage = new Label { Bounds = new Rectangle(21, 16, 380, 33), Font = ReaderTheme.Display };
            var total = new Label { Bounds = new Rectangle(22, 51, 380, 32), ForeColor = ReaderTheme.Muted };
            var what = new Label { Bounds = new Rectangle(22, 92, 375, 52),
                Text = "停止搜索，清空本书的搜索词、匹配位置和结果摘要。\n仅缓存最近 8 页结果，切换书籍或退出时自动清空。" };
            var keep = new Label { Bounds = new Rectangle(22, 146, 375, 59), ForeColor = ReaderTheme.AccentHover,
                Text = "保留所有书籍、书架、阅读进度、当前页面和返回位置。\n不会更改偏好设置或微信读书登录状态。" };
            var cancel = new ReaderButton { Text = "取消", DialogResult = DialogResult.Cancel,
                ReaderStyle = ReaderButtonStyle.Outline, BackColor = dialog.BackColor, Bounds = new Rectangle(194, 216, 86, 35) };
            var clear = new ReaderButton { Text = "确认清除", ReaderStyle = ReaderButtonStyle.Accent,
                BackColor = dialog.BackColor, Bounds = new Rectangle(290, 216, 108, 35) };
            dialog.Controls.AddRange(new Control[] { usage, total, what, keep, cancel, clear });
            dialog.CancelButton = cancel;
            dialog.Shown += delegate { cancel.Focus(); };
            Action update = delegate
            {
                long bytes = CacheBytes();
                usage.Text = "搜索缓存  " + (bytes == 0 ? "0 B" : "约 " + DataSize(bytes));
                total.Text = "阅读器进程内存 " + DataSize(Environment.WorkingSet) + "  ·  仅清除搜索缓存";
                clear.Enabled = bytes > 0 || searchJob != null;
                if (!clear.Enabled) cancel.Text = "关闭";
            };
            clear.Click += delegate
            {
                ClearSearchCache();
                update();
                what.Text = "搜索缓存已清除。可以继续阅读或重新搜索。";
                cancel.Focus();
            };
            refresh.Tick += delegate { update(); };
            update();
            refresh.Start();
            dialog.ShowDialog(this);
        }
    }
}
