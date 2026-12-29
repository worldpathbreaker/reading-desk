using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal enum ReaderGlyph { None, Book, Shelf, Pin, Settings, Home, Back, Refresh, Plus, Contents, Previous, Next, Type, Eye, Down, Check, Pointer, Network, Minimize, Search, Close, Cache }
internal enum ReaderButtonStyle { Plain, Outline, Accent, Header, HeaderSelected, Danger }

internal static class ReaderTheme
{
    public static readonly Color Header = Color.FromArgb(223, 232, 237);
    public static readonly Color Caption = Color.FromArgb(207, 222, 230);
    public static readonly Color Accent = Color.FromArgb(0, 119, 75);
    public static readonly Color AccentHover = Color.FromArgb(0, 100, 63);
    public static readonly Color AccentLight = Color.FromArgb(205, 233, 220);
    public static readonly Color AccentSoft = Color.FromArgb(225, 241, 233);
    public static readonly Color Danger = Color.FromArgb(169, 48, 53);
    public static readonly Color DangerHover = Color.FromArgb(143, 35, 42);
    public static readonly Color Paper = Color.FromArgb(252, 253, 253);
    public static readonly Color Surface = Color.FromArgb(246, 248, 249);
    public static readonly Color Side = Color.FromArgb(235, 239, 242);
    public static readonly Color Rule = Color.FromArgb(215, 223, 228);
    public static readonly Color Ink = Color.FromArgb(35, 42, 47);
    public static readonly Color Muted = Color.FromArgb(86, 100, 110);
    public static readonly Color HeaderText = Color.FromArgb(46, 64, 74);
    public static readonly Font Interface = new Font("Microsoft YaHei UI", 9);
    public static readonly Font Strong = new Font("Microsoft YaHei UI", 9, FontStyle.Bold);
    public static readonly Font Display = new Font("Microsoft YaHei UI", 14, FontStyle.Bold);
    public static readonly Font Title = new Font("Microsoft YaHei UI", 20, FontStyle.Bold);

    public static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var shape = new GraphicsPath();
        int diameter = Math.Min(2 * radius, Math.Min(bounds.Width, bounds.Height));
        if (diameter <= 1)
        {
            shape.AddRectangle(bounds);
            return shape;
        }
        shape.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        shape.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        shape.CloseFigure();
        return shape;
    }

    public static void DrawGlyph(Graphics graphics, ReaderGlyph glyph, Rectangle area, Color color)
    {
        if (glyph == ReaderGlyph.None || area.Width <= 0) return;
        var original = graphics.Save();
        graphics.TranslateTransform(area.X, area.Y);
        graphics.ScaleTransform(area.Width / 20f, area.Height / 20f);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(color, 1.55f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            switch (glyph)
            {
                case ReaderGlyph.Book:
                    graphics.DrawLines(pen, new[] { new Point(10, 6), new Point(7, 4), new Point(2, 4), new Point(2, 15), new Point(7, 15), new Point(10, 17), new Point(13, 15), new Point(18, 15), new Point(18, 4), new Point(13, 4), new Point(10, 6), new Point(10, 17) });
                    break;
                case ReaderGlyph.Shelf:
                    graphics.DrawRectangle(pen, 3, 4, 4, 12);
                    graphics.DrawRectangle(pen, 8, 4, 4, 12);
                    graphics.DrawPolygon(pen, new[] { new Point(13, 5), new Point(16, 4), new Point(19, 15), new Point(16, 16) });
                    break;
                case ReaderGlyph.Pin:
                    graphics.DrawPolygon(pen, new[] { new Point(8, 3), new Point(13, 3), new Point(13, 8), new Point(16, 12), new Point(5, 12), new Point(8, 8) });
                    graphics.DrawLine(pen, 10.5f, 12, 10.5f, 18);
                    break;
                case ReaderGlyph.Settings:
                    graphics.DrawLine(pen, 3, 6, 17, 6);
                    graphics.DrawLine(pen, 3, 14, 17, 14);
                    graphics.DrawLine(pen, 7, 3, 7, 9);
                    graphics.DrawLine(pen, 13, 11, 13, 17);
                    break;
                case ReaderGlyph.Home:
                    graphics.DrawLines(pen, new[] { new Point(2, 9), new Point(10, 3), new Point(18, 9) });
                    graphics.DrawLines(pen, new[] { new Point(5, 9), new Point(5, 16), new Point(15, 16), new Point(15, 9) });
                    break;
                case ReaderGlyph.Back:
                    graphics.DrawLines(pen, new[] { new Point(9, 5), new Point(4, 10), new Point(9, 15) });
                    graphics.DrawLine(pen, 4, 10, 17, 10);
                    break;
                case ReaderGlyph.Refresh:
                    graphics.DrawArc(pen, 4, 4, 12, 12, 8, 288);
                    graphics.DrawLines(pen, new[] { new Point(12, 7), new Point(16, 8), new Point(17, 4) });
                    break;
                case ReaderGlyph.Plus:
                    graphics.DrawLine(pen, 4, 10, 16, 10);
                    graphics.DrawLine(pen, 10, 4, 10, 16);
                    break;
                case ReaderGlyph.Search:
                    graphics.DrawEllipse(pen, 3, 3, 10, 10);
                    graphics.DrawLine(pen, 12, 12, 17, 17);
                    break;
                case ReaderGlyph.Close:
                    graphics.DrawLine(pen, 5, 5, 15, 15);
                    graphics.DrawLine(pen, 5, 15, 15, 5);
                    break;
                case ReaderGlyph.Cache:
                    graphics.DrawEllipse(pen, 3, 3, 14, 5);
                    graphics.DrawLine(pen, 3, 5, 3, 15);
                    graphics.DrawLine(pen, 17, 5, 17, 15);
                    graphics.DrawArc(pen, 3, 8, 14, 5, 0, 180);
                    graphics.DrawArc(pen, 3, 12, 14, 5, 0, 180);
                    break;
                case ReaderGlyph.Minimize:
                    graphics.DrawLine(pen, 3, 10, 17, 10);
                    break;
                case ReaderGlyph.Contents:
                    for (int y = 5; y <= 15; y += 5)
                    {
                        graphics.DrawLine(pen, 3, y, 4, y);
                        graphics.DrawLine(pen, 7, y, 17, y);
                    }
                    break;
                case ReaderGlyph.Previous:
                    graphics.DrawLines(pen, new[] { new Point(12, 5), new Point(7, 10), new Point(12, 15) });
                    break;
                case ReaderGlyph.Next:
                    graphics.DrawLines(pen, new[] { new Point(8, 5), new Point(13, 10), new Point(8, 15) });
                    break;
                case ReaderGlyph.Down:
                    graphics.DrawLines(pen, new[] { new Point(5, 8), new Point(10, 13), new Point(15, 8) });
                    break;
                case ReaderGlyph.Check:
                    graphics.DrawLines(pen, new[] { new Point(4, 10), new Point(8, 14), new Point(16, 6) });
                    break;
                case ReaderGlyph.Type:
                    graphics.DrawLines(pen, new[] { new Point(2, 15), new Point(7, 5), new Point(12, 15) });
                    graphics.DrawLine(pen, 4, 12, 10, 12);
                    graphics.DrawLine(pen, 14, 15, 18, 15);
                    graphics.DrawLine(pen, 16, 8, 16, 15);
                    break;
                case ReaderGlyph.Pointer:
                    graphics.DrawPolygon(pen, new[] { new Point(3, 2), new Point(17, 9), new Point(11, 10), new Point(15, 16),
                        new Point(12, 18), new Point(8, 12), new Point(5, 16) });
                    break;
                case ReaderGlyph.Network:
                    graphics.DrawEllipse(pen, 2, 2, 16, 16);
                    graphics.DrawEllipse(pen, 6, 2, 8, 16);
                    graphics.DrawLine(pen, 2, 10, 18, 10);
                    break;
                case ReaderGlyph.Eye:
                    using (var outline = new GraphicsPath())
                    {
                        outline.AddBezier(1.5f, 10, 6, 3, 14, 3, 18.5f, 10);
                        outline.AddBezier(18.5f, 10, 14, 17, 6, 17, 1.5f, 10);
                        graphics.DrawPath(pen, outline);
                    }
                    graphics.DrawEllipse(pen, 8, 8, 4, 4);
                    break;
            }
        }
        graphics.Restore(original);
    }
}

internal class ReaderButton : Button
{
    private bool hovered;
    private bool pressed;
    private ReaderButtonStyle style;
    public ReaderGlyph Glyph { get; set; }
    public bool GlyphOnly { get; set; }
    protected bool DropDownIndicator { get; set; }
    public ReaderButtonStyle ReaderStyle
    {
        get { return style; }
        set { style = value; Invalidate(); }
    }

    public ReaderButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        UseVisualStyleBackColor = false;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Font = ReaderTheme.Strong;
        Margin = new Padding(0, 0, 4, 0);
        Size = new Size(90, 34);
    }

    public override Size GetPreferredSize(Size proposed)
    {
        int width = GlyphOnly ? 0 : TextRenderer.MeasureText(Text, Font).Width;
        if (Glyph != ReaderGlyph.None) width += GlyphOnly ? 16 : 23;
        return new Size(width + 20, 34);
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        Color fill = BackColor;
        Color foreground = ReaderTheme.Ink;
        Color border = Color.Empty;
        Color soft = pressed ? ReaderTheme.AccentLight : ReaderTheme.AccentSoft;
        switch (style)
        {
            case ReaderButtonStyle.Header:
                foreground = ReaderTheme.HeaderText;
                if (hovered || pressed) fill = ReaderTheme.Rule;
                break;
            case ReaderButtonStyle.HeaderSelected:
                fill = hovered || pressed ? ReaderTheme.AccentLight : ReaderTheme.AccentSoft;
                foreground = ReaderTheme.AccentHover;
                break;
            case ReaderButtonStyle.Accent:
                fill = hovered || pressed ? ReaderTheme.AccentHover : ReaderTheme.Accent;
                foreground = Color.White;
                break;
            case ReaderButtonStyle.Danger:
                fill = hovered || pressed ? ReaderTheme.DangerHover : ReaderTheme.Danger;
                foreground = Color.White;
                break;
            case ReaderButtonStyle.Outline:
                fill = hovered || pressed ? soft : ReaderTheme.Surface;
                border = ReaderTheme.Rule;
                break;
            default:
                if (hovered || pressed) fill = soft;
                break;
        }
        if (!Enabled)
        {
            fill = BackColor;
            foreground = Color.FromArgb(127, 140, 148);
            border = Color.Empty;
        }

        args.Graphics.Clear(BackColor);
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = ReaderTheme.Rounded(bounds, 7))
        using (var brush = new SolidBrush(fill))
        {
            args.Graphics.FillPath(brush, shape);
            if (!border.IsEmpty)
                using (var pen = new Pen(border))
                    args.Graphics.DrawPath(pen, shape);
        }
        if (Focused && ShowFocusCues)
        {
            bounds.Inflate(-2, -2);
            using (var ring = ReaderTheme.Rounded(bounds, 5))
            using (var pen = new Pen(foreground) { DashStyle = DashStyle.Dot })
                args.Graphics.DrawPath(pen, ring);
        }
        bool icon = Glyph != ReaderGlyph.None;
        bool iconAfter = Glyph == ReaderGlyph.Next && !GlyphOnly;
        const int glyphWidth = 16;
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        int textWidth = GlyphOnly || DropDownIndicator ? 0 : TextRenderer.MeasureText(Text, Font, Size.Empty, flags).Width;
        int combined = textWidth + (icon ? glyphWidth + (textWidth > 0 ? 6 : 0) : 0);
        int x = DropDownIndicator ? 8 : Math.Max(4, (Width - combined) / 2);
        if (icon && !iconAfter)
        {
            ReaderTheme.DrawGlyph(args.Graphics, Glyph, new Rectangle(x, (Height - glyphWidth) / 2, glyphWidth, glyphWidth), foreground);
            x += glyphWidth + 6;
        }
        if (!GlyphOnly)
            TextRenderer.DrawText(args.Graphics, Text, Font, new Rectangle(x, 0, Math.Max(1, Width - x - (DropDownIndicator ? 25 : 1)), Height), foreground, flags | TextFormatFlags.EndEllipsis);
        if (DropDownIndicator)
            ReaderTheme.DrawGlyph(args.Graphics, ReaderGlyph.Down, new Rectangle(Width - 21, (Height - 14) / 2, 14, 14), foreground);
        if (iconAfter)
            ReaderTheme.DrawGlyph(args.Graphics, Glyph, new Rectangle(x + textWidth + 6, (Height - glyphWidth) / 2, glyphWidth, glyphWidth), foreground);
    }

    protected override void OnMouseEnter(EventArgs args) { hovered = true; Invalidate(); base.OnMouseEnter(args); }
    protected override void OnMouseLeave(EventArgs args) { hovered = false; Invalidate(); base.OnMouseLeave(args); }
    protected override void OnMouseDown(MouseEventArgs args) { pressed = true; Invalidate(); base.OnMouseDown(args); }
    protected override void OnMouseUp(MouseEventArgs args) { pressed = false; Invalidate(); base.OnMouseUp(args); }
    protected override void OnMouseCaptureChanged(EventArgs args) { if (!Capture) pressed = false; Invalidate(); base.OnMouseCaptureChanged(args); }
}

internal sealed class ReaderMenuColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground { get { return ReaderTheme.Surface; } }
    public override Color MenuBorder { get { return ReaderTheme.Rule; } }
    public override Color MenuItemSelected { get { return ReaderTheme.AccentSoft; } }
    public override Color MenuItemBorder { get { return ReaderTheme.AccentLight; } }
    public override Color SeparatorDark { get { return ReaderTheme.Rule; } }
    public override Color SeparatorLight { get { return ReaderTheme.Surface; } }
    public override Color CheckBackground { get { return ReaderTheme.AccentLight; } }
    public override Color CheckSelectedBackground { get { return ReaderTheme.AccentLight; } }
}

internal sealed class ReaderPopup : ContextMenuStrip
{
    internal const int CornerRadius = 10;

    public ReaderPopup()
    {
        Renderer = new ReaderPopupRenderer();
        ShowImageMargin = false;
        ShowCheckMargin = false;
        Font = ReaderTheme.Interface;
        BackColor = ReaderTheme.Paper;
        ForeColor = ReaderTheme.Ink;
        Padding = new Padding(7);
    }

    protected override void OnSizeChanged(EventArgs args)
    {
        base.OnSizeChanged(args);
        if (Width <= 1 || Height <= 1) return;
        // Leave room for the rounded stroke just inside the clipped window edge.
        using (var shape = ReaderTheme.Rounded(ClientRectangle, CornerRadius))
            Region = new Region(shape);
    }
}

internal sealed class ReaderPopupRenderer : ToolStripProfessionalRenderer
{
    public ReaderPopupRenderer() : base(new ReaderMenuColors()) { }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs args)
    {
        args.Graphics.Clear(ReaderTheme.Paper);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs args)
    {
        var bounds = new Rectangle(1, 1, args.ToolStrip.Width - 3, args.ToolStrip.Height - 3);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var outline = ReaderTheme.Rounded(bounds, ReaderPopup.CornerRadius - 1))
        using (var pen = new Pen(ReaderTheme.Rule))
            args.Graphics.DrawPath(pen, outline);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs args)
    {
        var item = args.Item as ToolStripMenuItem;
        if (item == null || !item.Enabled || (!item.Selected && !item.Checked)) return;
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = ReaderTheme.Rounded(Rectangle.Inflate(new Rectangle(Point.Empty, item.Size), -2, -1), 6))
        using (var brush = new SolidBrush(item.Selected && item.Checked ? ReaderTheme.AccentLight : ReaderTheme.AccentSoft))
            args.Graphics.FillPath(brush, shape);
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs args) { }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs args)
    {
        var bounds = args.ImageRectangle;
        ReaderTheme.DrawGlyph(args.Graphics, ReaderGlyph.Check,
            new Rectangle(bounds.X + (bounds.Width - 15) / 2, bounds.Y + (bounds.Height - 15) / 2, 15, 15), ReaderTheme.Accent);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs args)
    {
        var item = args.Item as ToolStripMenuItem;
        if (item != null && item.Checked && item.Enabled) args.TextColor = ReaderTheme.AccentHover;
        args.TextFormat |= TextFormatFlags.EndEllipsis;
        base.OnRenderItemText(args);
    }
}

internal sealed class ReaderShelfPicker : ReaderButton
{
    private readonly ReaderPopup menu = new ReaderPopup();
    private readonly IList<Book> books;
    private Book selectedBook;
    public bool DroppedDown { get { return menu.Visible; } }
    public bool CanRestoreHidden { get; set; }
    public bool HasWorkDirectory { get; set; }
    public event EventHandler SelectedBookChanged;
    public event EventHandler ManageRequested;
    public event EventHandler FolderRequested;
    public event EventHandler RestoreHiddenRequested;

    public Book SelectedBook
    {
        get { return selectedBook; }
        set
        {
            bool changed = selectedBook != value;
            selectedBook = value;
            Text = value != null ? value.ToString() : books.Count == 0 ? "暂无藏书" : "选择小说";
            AccessibleDescription = Text;
            if (changed && SelectedBookChanged != null) SelectedBookChanged(this, EventArgs.Empty);
        }
    }

    public ReaderShelfPicker(IList<Book> books)
    {
        this.books = books;
        SelectedBook = null;
        AccessibleName = "本地书架";
        AccessibleRole = AccessibleRole.ButtonDropDown;
        Font = ReaderTheme.Interface;
        Glyph = ReaderGlyph.Shelf;
        DropDownIndicator = true;
        menu.Closed += delegate { ReaderStyle = ReaderButtonStyle.Plain; };
        Click += delegate { ShowShelf(); };
    }

    private void ShowShelf()
    {
        if (menu.Visible) return;
        while (menu.Items.Count > 0) menu.Items[0].Dispose();
        var screen = Screen.FromControl(this).WorkingArea;
        int width = Math.Min(Math.Min(Math.Max(Width, 310), 380), screen.Width - 20);
        var rows = new ReaderBookList(34) { Dock = DockStyle.Fill };
        rows.LoadBooks(books, SelectedBook);
        int rowLimit = Math.Max(1, Math.Min(8, (screen.Height - 78) / rows.ItemHeight));
        int height = Math.Max(1, Math.Min(books.Count, rowLimit)) * rows.ItemHeight;
        var content = new Panel { Size = new Size(width, height + 42), BackColor = ReaderTheme.Paper };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 42, BackColor = ReaderTheme.Surface,
            Padding = new Padding(3, 4, 0, 0), WrapContents = false
        };
        var chooseFolder = AddShelfAction(actions, "工作目录…", FolderRequested);
        if (books.Count > 0) AddShelfAction(actions, "管理书架", ManageRequested);
        if (CanRestoreHidden) AddShelfAction(actions, "恢复已隐藏", RestoreHiddenRequested);
        content.Controls.Add(rows);
        if (books.Count == 0)
        {
            rows.Visible = false;
            content.Controls.Add(new Label
            {
                Text = HasWorkDirectory ? "把 EPUB 或 TXT 放入工作目录" : "先设置工作目录，再导入小说",
                Dock = DockStyle.Fill, ForeColor = ReaderTheme.Muted, TextAlign = ContentAlignment.MiddleCenter
            });
        }
        content.Controls.Add(actions);
        rows.MouseUp += delegate(object _, MouseEventArgs args)
        {
            int index = rows.IndexFromPoint(args.Location);
            if (args.Button == MouseButtons.Left && index >= 0 && rows.GetItemRectangle(index).Contains(args.Location))
                SelectFromShelf((Book)rows.Items[index]);
        };
        rows.KeyDown += delegate(object _, KeyEventArgs args)
        {
            if (args.KeyCode != Keys.Enter && args.KeyCode != Keys.Escape) return;
            args.SuppressKeyPress = true;
            SelectFromShelf(args.KeyCode == Keys.Enter ? rows.SelectedItem as Book : null);
        };
        menu.Items.Add(new ToolStripControlHost(content) { AutoSize = false, Size = content.Size, Margin = Padding.Empty });
        menu.Show(this, new Point(0, Height + 5));
        if (!menu.Visible) return;
        ReaderStyle = ReaderButtonStyle.HeaderSelected;
        if (books.Count > 0) rows.Focus();
        else chooseFolder.Focus();
    }

    private void SelectFromShelf(Book book)
    {
        menu.Close();
        Focus();
        if (book != null) SelectedBook = book;
    }

    private ReaderButton AddShelfAction(FlowLayoutPanel actions, string label, EventHandler action)
    {
        var button = new ReaderButton { Text = label, Font = ReaderTheme.Interface, BackColor = actions.BackColor };
        button.Width = button.GetPreferredSize(Size.Empty).Width;
        button.Click += delegate
        {
            menu.Close();
            if (action != null) action(this, EventArgs.Empty);
        };
        actions.Controls.Add(button);
        return button;
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == Keys.Down || keyData == (Keys.Alt | Keys.Down))
        {
            PerformClick();
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) menu.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class ReaderBookList : ListBox
{
    public ReaderBookList(int height)
    {
        AccessibleName = "本地小说列表";
        IntegralHeight = false;
        BackColor = ReaderTheme.Paper;
        ForeColor = ReaderTheme.Ink;
        BorderStyle = BorderStyle.None;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = height;
    }

    public void LoadBooks(IList<Book> books, Book current)
    {
        BeginUpdate();
        try
        {
            foreach (Book book in books) Items.Add(book);
            if (Items.Count > 0) SelectedIndex = Math.Max(0, books.IndexOf(current));
        }
        finally { EndUpdate(); }
    }

    protected override void OnDrawItem(DrawItemEventArgs args)
    {
        base.OnDrawItem(args);
        if (args.Index < 0) return;
        var book = (Book)Items[args.Index];
        bool selected = (args.State & DrawItemState.Selected) != 0;
        Color foreground = selected ? ReaderTheme.AccentHover : ReaderTheme.Ink;
        using (var brush = new SolidBrush(ReaderTheme.Paper)) args.Graphics.FillRectangle(brush, args.Bounds);
        var row = Rectangle.Inflate(args.Bounds, -5, -2);
        if (selected)
        {
            args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = ReaderTheme.Rounded(row, 6))
            using (var brush = new SolidBrush(ReaderTheme.AccentSoft))
                args.Graphics.FillPath(brush, shape);
        }
        int iconSize = Math.Max(16, row.Height / 2);
        ReaderTheme.DrawGlyph(args.Graphics, ReaderGlyph.Book,
            new Rectangle(row.Left + 8, row.Top + (row.Height - iconSize) / 2, iconSize, iconSize), foreground);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        int start = row.Left + iconSize + 17;
        TextRenderer.DrawText(args.Graphics, book.ToString(), selected ? ReaderTheme.Strong : ReaderTheme.Interface,
            new Rectangle(start, row.Top, Math.Max(1, row.Right - start - 63), row.Height), foreground, flags | TextFormatFlags.EndEllipsis);
        string filename = book.File ?? "";
        string format = filename.EndsWith(".epub", StringComparison.OrdinalIgnoreCase) ? "EPUB" :
            filename.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? "TXT" : "";
        TextRenderer.DrawText(args.Graphics, format, ReaderTheme.Interface,
            new Rectangle(row.Right - 57, row.Top, 45, row.Height), ReaderTheme.Muted, flags | TextFormatFlags.Right);
        args.DrawFocusRectangle();
    }
}

internal sealed class ReaderProxyDialog : Form
{
    private readonly ReaderButton[] modes = new ReaderButton[3];
    private readonly Label description = new Label();
    private readonly Label hint = new Label();
    private readonly TextBox address = new TextBox();
    public ReaderProxyMode Mode { get; private set; }
    public string Address { get; private set; }

    internal static string ModeName(ReaderProxyMode mode)
    {
        return mode == ReaderProxyMode.System ? "跟随系统" : mode == ReaderProxyMode.Direct ? "直接连接" : "手动配置";
    }

    public ReaderProxyDialog(ReaderProxyMode initialMode, string initialAddress)
    {
        Text = "网络代理";
        ClientSize = new Size(422, 246);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = MinimizeBox = MaximizeBox = ShowIcon = false;
        DoubleBuffered = true;
        Font = ReaderTheme.Interface;
        ForeColor = ReaderTheme.Ink;
        BackColor = ReaderTheme.Paper;
        Controls.Add(new Label { Text = "连接方式", Font = ReaderTheme.Strong, Bounds = new Rectangle(20, 16, 100, 22) });
        Controls.Add(new Label { Text = "仅用于微信读书", TextAlign = ContentAlignment.TopRight, ForeColor = ReaderTheme.Muted,
            Bounds = new Rectangle(242, 16, 160, 22) });

        for (int i = 0; i < modes.Length; i++)
        {
            var choice = (ReaderProxyMode)i;
            modes[i] = new ReaderButton {
                Text = ModeName(choice), BackColor = ReaderTheme.Side, Bounds = new Rectangle(24 + i * 125, 47, 124, 34)
            };
            modes[i].Click += delegate { SelectMode(choice); };
            Controls.Add(modes[i]);
        }

        description.Bounds = new Rectangle(20, 102, 382, 42);
        description.Font = ReaderTheme.Strong;
        description.TextAlign = ContentAlignment.MiddleLeft;
        address.Text = initialAddress ?? "";
        address.BorderStyle = BorderStyle.None;
        address.Font = ReaderTheme.Interface;
        address.BackColor = BackColor;
        address.ForeColor = ForeColor;
        address.AccessibleName = "代理地址和端口";
        address.Bounds = new Rectangle(34, 115, 354, 24);
        MouseDown += delegate(object sender, MouseEventArgs e)
        {
            if (address.Visible && description.Bounds.Contains(e.Location)) address.Focus();
        };
        address.Enter += delegate { Invalidate(); };
        address.Leave += delegate { Invalidate(); };
        address.TextChanged += delegate { UpdateHint(); };
        hint.Bounds = new Rectangle(20, 149, 382, 32);
        hint.ForeColor = ReaderTheme.Muted;
        var notice = new Label { Text = "保存后重启软件生效", ForeColor = ReaderTheme.Muted,
            Bounds = new Rectangle(20, 195, 182, 34), TextAlign = ContentAlignment.MiddleLeft };
        var save = new ReaderButton { Text = "保存", BackColor = BackColor, ReaderStyle = ReaderButtonStyle.Accent, Bounds = new Rectangle(318, 195, 84, 34) };
        var cancel = new ReaderButton { Text = "取消", BackColor = BackColor, ReaderStyle = ReaderButtonStyle.Outline,
            DialogResult = DialogResult.Cancel, Bounds = new Rectangle(226, 195, 82, 34) };
        save.Click += delegate
        {
            try { Address = Mode == ReaderProxyMode.Manual ? ReaderProxy.NormalizeAddress(address.Text) : ""; }
            catch (System.IO.InvalidDataException error)
            {
                hint.ForeColor = ReaderTheme.Danger;
                hint.Text = error.Message;
                address.Focus();
                Invalidate();
                return;
            }
            DialogResult = DialogResult.OK;
        };
        AcceptButton = save;
        CancelButton = cancel;
        Controls.AddRange(new Control[] { description, address, hint, notice, cancel, save });
        SelectMode(initialMode);
        Shown += delegate { if (Mode == ReaderProxyMode.Manual) address.Focus(); else modes[(int)Mode].Focus(); };
    }

    private void SelectMode(ReaderProxyMode mode)
    {
        Mode = mode;
        for (int i = 0; i < modes.Length; ++i)
        {
            bool selected = i == (int)mode;
            modes[i].ReaderStyle = selected ? ReaderButtonStyle.Accent : ReaderButtonStyle.Plain;
            modes[i].Font = selected ? ReaderTheme.Strong : ReaderTheme.Interface;
            modes[i].AccessibleDescription = selected ? "已选中" : "";
        }
        description.Visible = mode != ReaderProxyMode.Manual;
        address.Visible = mode == ReaderProxyMode.Manual;
        description.Text = mode == ReaderProxyMode.System ? "使用 Windows 的网络代理设置" : "不使用代理，直接访问微信读书";
        UpdateHint();
        if (Visible && mode == ReaderProxyMode.Manual) address.Focus();
    }

    private void UpdateHint()
    {
        hint.ForeColor = ReaderTheme.Muted;
        hint.Text = Mode == ReaderProxyMode.Manual ? "支持 HTTP、HTTPS 和 SOCKS5，例如 http://127.0.0.1:7890" :
            Mode == ReaderProxyMode.System ? "如果系统没有配置代理，将直接连接。" : "适合当前网络可以直接打开微信读书的情况。";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = ReaderTheme.Rounded(Rectangle.Inflate(Rectangle.Union(modes[0].Bounds, modes[2].Bounds), 4, 4), 10))
        using (var fill = new SolidBrush(ReaderTheme.Side)) g.FillPath(fill, shape);
        if (Mode == ReaderProxyMode.Manual)
        {
            Color outline = hint.ForeColor == ReaderTheme.Danger ? ReaderTheme.Danger : address.Focused ? ReaderTheme.Accent : ReaderTheme.Rule;
            using (var shape = ReaderTheme.Rounded(description.Bounds, 8))
            using (var pen = new Pen(outline, 1.5f)) g.DrawPath(pen, shape);
        }
        using (var pen = new Pen(ReaderTheme.Side))
            g.DrawLine(pen, description.Left, hint.Bottom, description.Right, hint.Bottom);
    }
}

internal sealed class ReaderDirectoryDialog : Form
{
    public ReaderDirectoryDialog(string previous, string next)
    {
        Text = "切换工作目录";
        ClientSize = new Size(510, 290);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;
        Font = ReaderTheme.Interface;
        BackColor = ReaderTheme.Surface;

        AddText("要把旧目录里的小说复制过去吗？", 20, 14, 470, 32, ReaderTheme.Display, ReaderTheme.Ink);
        AddPath("当前目录", previous, 59);
        AddPath("新目录", next, 92);
        AddText("复制并切换会复制当前目录中的所有 EPUB 和 TXT，并保留已有阅读进度。",
            20, 135, 470, 36, ReaderTheme.Interface, ReaderTheme.Ink);
        AddText("直接切换只显示新目录的书籍。旧目录的书会离开当前书架，切回后可继续阅读。",
            20, 179, 470, 42, ReaderTheme.Interface, ReaderTheme.Muted);
        var cancel = AddAction("取消", 202, 70, DialogResult.Cancel, ReaderButtonStyle.Plain);
        AddAction("直接切换", 280, 92, DialogResult.No, ReaderButtonStyle.Outline);
        AddAction("复制并切换", 380, 110, DialogResult.Yes, ReaderButtonStyle.Accent);
        CancelButton = cancel;
        Shown += delegate { cancel.Focus(); };
    }

    private void AddPath(string label, string path, int top)
    {
        AddText(label, 20, top, 74, 25, ReaderTheme.Strong, ReaderTheme.Muted);
        Controls.Add(new TextBox
        {
            Text = path, ReadOnly = true, TabStop = false, BorderStyle = BorderStyle.None, BackColor = ReaderTheme.Side,
            ForeColor = ReaderTheme.Ink, AccessibleName = label, Bounds = new Rectangle(98, top + 4, 392, 22)
        });
    }

    private void AddText(string content, int x, int y, int width, int height, Font font, Color ink)
    {
        Controls.Add(new Label
        {
            Text = content, Font = font, ForeColor = ink, Bounds = new Rectangle(x, y, width, height),
            TextAlign = ContentAlignment.MiddleLeft
        });
    }

    private ReaderButton AddAction(string label, int left, int width, DialogResult result, ReaderButtonStyle style)
    {
        var button = new ReaderButton
        {
            Text = label, DialogResult = result, BackColor = BackColor, ReaderStyle = style,
            Bounds = new Rectangle(left, 236, width, 34)
        };
        Controls.Add(button);
        return button;
    }
}

internal sealed class ReaderLibraryDialog : Form
{
    public IList<Book> SelectedBooks { get; private set; }

    public ReaderLibraryDialog(IList<Book> books, Book current)
    {
        Text = "管理书架";
        ClientSize = new Size(464, 352);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;
        Font = ReaderTheme.Interface;
        BackColor = ReaderTheme.Surface;

        var library = new Panel { Dock = DockStyle.Fill };
        var confirmation = new Panel { Dock = DockStyle.Fill, Visible = false };
        var heading = LabelAt("本地书架", 20, 17, 424, 30, ReaderTheme.Display, ReaderTheme.Ink);
        var description = LabelAt("勾选一本或多本小说，再移除所选。", 20, 51, 424, 24, ReaderTheme.Interface, ReaderTheme.Muted);
        var frame = new Panel { Bounds = new Rectangle(20, 88, 424, 202), BackColor = ReaderTheme.Rule, Padding = new Padding(1) };
        var list = new CheckedListBox
        {
            Dock = DockStyle.Fill, AccessibleName = "勾选要移除的小说", IntegralHeight = false, CheckOnClick = true,
            BackColor = ReaderTheme.Paper, ForeColor = ReaderTheme.Ink, BorderStyle = BorderStyle.None
        };
        foreach (Book book in books) list.Items.Add(book);
        if (list.Items.Count > 0) list.SelectedIndex = Math.Max(0, books.IndexOf(current));
        frame.Controls.Add(list);

        var toggleAll = ActionAt("全选", 20, 306, 65, ReaderButtonStyle.Plain);
        var countLabel = LabelAt("", 92, 306, 145, 34, ReaderTheme.Interface, ReaderTheme.Muted);
        var close = ActionAt("关闭", 257, 306, 66, ReaderButtonStyle.Plain);
        close.DialogResult = DialogResult.Cancel;
        var remove = ActionAt("移除所选", 331, 306, 113, ReaderButtonStyle.Outline);
        Action<int> updateCount = count =>
        {
            remove.Enabled = count > 0;
            toggleAll.Enabled = list.Items.Count > 0;
            toggleAll.Text = count == list.Items.Count && count > 0 ? "清空" : "全选";
            countLabel.Text = "已勾选 " + count + " 本";
        };
        bool checkingAll = false;
        list.ItemCheck += delegate(object _, ItemCheckEventArgs args)
        {
            if (checkingAll) return;
            int count = list.CheckedItems.Count;
            if (args.CurrentValue == CheckState.Checked) count--;
            if (args.NewValue == CheckState.Checked) count++;
            updateCount(count);
        };
        toggleAll.Click += delegate
        {
            bool check = list.CheckedItems.Count != list.Items.Count;
            checkingAll = true;
            list.BeginUpdate();
            try
            {
                for (int index = 0; index < list.Items.Count; index++) list.SetItemChecked(index, check);
            }
            finally { list.EndUpdate(); checkingAll = false; }
            updateCount(list.CheckedItems.Count);
        };
        updateCount(0);
        library.Controls.AddRange(new Control[] { heading, description, frame, toggleAll, countLabel, close, remove });

        var confirmHeading = LabelAt("", 20, 20, 424, 35, ReaderTheme.Display, ReaderTheme.Ink);
        var bookCard = new Panel { Bounds = new Rectangle(20, 71, 424, 116), BackColor = ReaderTheme.Rule, Padding = new Padding(1) };
        var selectedList = new ReaderBookList(34) { Dock = DockStyle.Fill, AccessibleName = "本次移除的小说" };
        bookCard.Controls.Add(selectedList);
        var keepFiles = LabelAt("仅从书架移除会保留文件和阅读进度，可从书架菜单恢复。",
            20, 200, 424, 32, ReaderTheme.Interface, ReaderTheme.Ink);
        var deleteFiles = LabelAt("删除文件会永久删除工作目录里的书籍文件和阅读进度。",
            20, 235, 424, 32, ReaderTheme.Interface, ReaderTheme.DangerHover);
        var back = ActionAt("返回书架", 108, 306, 90, ReaderButtonStyle.Plain);
        var hide = ActionAt("仅从书架移除", 206, 306, 120, ReaderButtonStyle.Outline);
        var delete = ActionAt("删除文件", 334, 306, 110, ReaderButtonStyle.Danger);
        hide.DialogResult = DialogResult.OK;
        delete.DialogResult = DialogResult.Yes;
        confirmation.Controls.AddRange(new Control[] { confirmHeading, bookCard, keepFiles, deleteFiles, back, hide, delete });
        Controls.AddRange(new Control[] { library, confirmation });

        CancelButton = close;
        Shown += delegate { list.Focus(); };
        remove.Click += delegate
        {
            SelectedBooks = list.CheckedItems.Cast<Book>().ToList();
            if (SelectedBooks.Count == 0) return;
            selectedList.Items.Clear();
            selectedList.LoadBooks(SelectedBooks, null);
            confirmHeading.Text = "怎样移除这 " + SelectedBooks.Count + " 本小说？";
            library.Hide();
            confirmation.Show();
            CancelButton = back;
            back.DialogResult = DialogResult.None;
            back.Focus();
        };
        back.Click += delegate
        {
            confirmation.Hide();
            library.Show();
            CancelButton = close;
            list.Focus();
        };
    }

    private static Label LabelAt(string text, int x, int y, int width, int height, Font font, Color foreground)
    {
        return new Label
        {
            Text = text, Bounds = new Rectangle(x, y, width, height), Font = font, ForeColor = foreground,
            TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false
        };
    }

    private static ReaderButton ActionAt(string text, int x, int y, int width, ReaderButtonStyle style)
    {
        return new ReaderButton
        {
            Text = text, Bounds = new Rectangle(x, y, width, 34), ReaderStyle = style, BackColor = ReaderTheme.Surface
        };
    }

}

internal class ReaderBar : Panel
{
    public bool RuleAtTop { get; set; }

    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args);
        int y = RuleAtTop ? 0 : Height - 1;
        using (var pen = new Pen(ReaderTheme.Rule))
            args.Graphics.DrawLine(pen, 0, y, Width, y);
    }
}

internal sealed class ReaderToolbarGroup : Panel
{
    public ReaderToolbarGroup()
    {
        BackColor = ReaderTheme.Side;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaintBackground(PaintEventArgs args)
    {
        args.Graphics.Clear(Parent.BackColor);
        if (Width <= 1 || Height <= 1) return;
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var outline = ReaderTheme.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), 9))
        using (var fill = new SolidBrush(BackColor))
            args.Graphics.FillPath(fill, outline);
    }
}
