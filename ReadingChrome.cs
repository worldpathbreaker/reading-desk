using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal abstract class ReadingToolWindow : Form
{
    protected readonly Form Reader;

    protected ReadingToolWindow(Form reader)
    {
        Reader = reader;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x00000080;
            return parameters;
        }
    }

    protected void Place(Rectangle area)
    {
        if (Bounds != area) Bounds = area;
        if (!Visible) Show(Reader);
    }
}

internal sealed class ReadingEye : ReadingToolWindow
{
    private const double QuietOpacity = 0.32;
    private const int ButtonWidth = 32;
    private const int ButtonGap = 4;
    private readonly ReaderWindow main;
    private readonly ContextMenuStrip actions = new ContextMenuStrip();
    private readonly ToolTip hint = new ToolTip();
    private Point anchor;
    private Point origin;
    private bool holding;
    private bool moving;

    public event EventHandler RestoreRequested;
    public bool MenuOpen { get { return actions.Visible; } }
    public bool IsHolding { get { return holding; } }

    public ReadingEye(ReaderWindow reader) : base(reader)
    {
        main = reader;
        Text = "纯正文操作";
        AccessibleName = "恢复操作栏，拖动可移动窗口";
        AccessibleRole = AccessibleRole.PushButton;
        ClientSize = new Size(ButtonWidth * 2 + ButtonGap, 30);
        BackColor = ReaderTheme.Header;
        Cursor = Cursors.Hand;
        Opacity = QuietOpacity;
        var minimize = new ReaderButton
        {
            Size = new Size(ButtonWidth, Height), AccessibleName = "最小化",
            Glyph = ReaderGlyph.Minimize, GlyphOnly = true, TabStop = false,
            ReaderStyle = ReaderButtonStyle.Header, BackColor = BackColor
        };
        minimize.Click += delegate { Opacity = QuietOpacity; main.MinimizeReader(); };
        minimize.MouseEnter += delegate { Opacity = 0.80; };
        minimize.MouseLeave += delegate { ResetOpacity(); };
        Controls.Add(minimize);
        hint.SetToolTip(minimize, "最小化到任务栏");
        using (var left = ReaderTheme.Rounded(minimize.Bounds, 8))
        using (var right = ReaderTheme.Rounded(new Rectangle(ButtonWidth + ButtonGap, 0, ButtonWidth, Height), 8))
        {
            var buttons = new Region(left);
            buttons.Union(right);
            Region = buttons;
        }
        hint.SetToolTip(this, "单击恢复操作栏 · 拖动移动窗口");
        actions.Renderer = new ToolStripProfessionalRenderer(new ReaderMenuColors());
        actions.ShowImageMargin = false;
        var maximize = new ToolStripMenuItem();
        maximize.Click += delegate
        {
            main.ToggleReadingWindowSize();
        };
        var restore = new ToolStripMenuItem("恢复操作栏");
        restore.Click += delegate { OnRestoreRequested(); };
        actions.Opening += delegate { maximize.Text = Reader.WindowState == FormWindowState.Maximized ? "还原窗口" : "最大化窗口"; };
        actions.Items.AddRange(new ToolStripItem[] { maximize, restore });
    }

    public void AlignToReader()
    {
        var frame = Reader.RectangleToScreen(Reader.ClientRectangle);
        var workArea = Screen.FromRectangle(frame).WorkingArea;
        int left = Math.Max(workArea.Left, Math.Min(frame.Right - Width - 12, workArea.Right - Width));
        int top = frame.Top - Height;
        // At the top of the monitor there is no space above the frame.
        if (top < workArea.Top || top > workArea.Bottom - Height)
        {
            top = Math.Max(workArea.Top, Math.Min(frame.Top, workArea.Bottom - Height));
            if (frame.Right <= workArea.Right - Width) left = frame.Right;
            else if (frame.Left >= workArea.Left + Width) left = frame.Left - Width;
        }
        var dock = new Rectangle(left, top, Width, Height);
        Place(dock);
        if (dock.IntersectsWith(frame)) BringToFront();
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        ReaderTheme.DrawGlyph(args.Graphics, ReaderGlyph.Eye, new Rectangle(ButtonWidth + ButtonGap + 7, 6, 18, 18), ReaderTheme.HeaderText);
        base.OnPaint(args);
    }

    protected override void OnMouseEnter(EventArgs args)
    {
        Opacity = 0.80;
        base.OnMouseEnter(args);
    }

    protected override void OnMouseLeave(EventArgs args)
    {
        ResetOpacity();
        base.OnMouseLeave(args);
    }

    private void ResetOpacity()
    {
        if (!holding && !actions.Visible && !Region.IsVisible(PointToClient(MousePosition))) Opacity = QuietOpacity;
    }

    protected override void OnMouseDown(MouseEventArgs args)
    {
        if (args.Button == MouseButtons.Left)
        {
            Reader.Activate();
            anchor = PointToScreen(args.Location);
            origin = Reader.Location;
            holding = true;
            moving = false;
            Capture = true;
        }
        base.OnMouseDown(args);
    }

    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args);
        if (!holding || !Capture) return;
        MoveReader(PointToScreen(args.Location));
    }

    private void MoveReader(Point pointer)
    {
        int dx = pointer.X - anchor.X;
        int dy = pointer.Y - anchor.Y;
        if (!moving && !ReadingDrag.ExceedsThreshold(anchor, pointer)) return;
        if (!moving && Reader.WindowState == FormWindowState.Maximized)
        {
            var restore = main.RestoreReadingWindowSize();
            Reader.Location = new Point(pointer.X - restore.Width + 28, pointer.Y + Height / 2);
            anchor = pointer;
            origin = Reader.Location;
            dx = dy = 0;
        }
        moving = true;
        Cursor = Cursors.SizeAll;
        Reader.Location = new Point(origin.X + dx, origin.Y + dy);
    }

    protected override void OnMouseUp(MouseEventArgs args)
    {
        if (args.Button == MouseButtons.Left && holding && Capture)
            MoveReader(PointToScreen(args.Location));
        bool toggle = args.Button == MouseButtons.Left && holding && !moving &&
            args.X >= ButtonWidth + ButtonGap && ClientRectangle.Contains(args.Location);
        holding = false;
        moving = false;
        Capture = false;
        Cursor = Cursors.Hand;
        if (args.Button == MouseButtons.Right) actions.Show(this, new Point(Width, Height + 3), ToolStripDropDownDirection.BelowLeft);
        else if (toggle) OnRestoreRequested();
        base.OnMouseUp(args);
    }

    protected override void OnMouseCaptureChanged(EventArgs args)
    {
        if (!Capture)
        {
            holding = false;
            moving = false;
            Cursor = Cursors.Hand;
        }
        base.OnMouseCaptureChanged(args);
    }

    private void OnRestoreRequested()
    {
        if (RestoreRequested != null) RestoreRequested(this, EventArgs.Empty);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            actions.Dispose();
            hint.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class ReadingDrag
{
    private readonly ReaderWindow reader;
    private Point anchor;
    private Rectangle original;
    private bool moved;

    public ReadingDrag(ReaderWindow reader, Point pointer)
    {
        this.reader = reader;
        anchor = pointer;
        original = reader.Bounds;
    }

    public static bool ExceedsThreshold(Point start, Point point)
    {
        var size = SystemInformation.DragSize;
        return Math.Abs(point.X - start.X) >= Math.Max(4, size.Width / 2) ||
            Math.Abs(point.Y - start.Y) >= Math.Max(4, size.Height / 2);
    }

    public bool Move(Point pointer)
    {
        if (!moved && !ExceedsThreshold(anchor, pointer)) return false;
        if (!moved && reader.WindowState == FormWindowState.Maximized)
        {
            double horizontal = (anchor.X - original.Left) / (double)Math.Max(1, original.Width);
            int vertical = anchor.Y - original.Top;
            var restored = reader.RestoreReadingWindowSize();
            original = new Rectangle(pointer.X - (int)Math.Round(restored.Width * horizontal),
                pointer.Y - Math.Min(vertical, restored.Height / 2), restored.Width, restored.Height);
            anchor = pointer;
        }
        moved = true;
        reader.Location = new Point(original.Left + pointer.X - anchor.X, original.Top + pointer.Y - anchor.Y);
        return true;
    }
}

internal sealed class ReadingBodyInput : ReadingToolWindow
{
    public ReadingBodyInput(Form reader) : base(reader)
    {
        BackColor = ReaderTheme.Paper;
        // A completely transparent layered window cannot receive mouse input.
        Opacity = 1.0 / 255.0;
    }

    public void AlignToBody(Control body, int inset)
    {
        var area = body.RectangleToScreen(body.ClientRectangle);
        area.Inflate(-inset, -inset);
        if (area.Width > 0 && area.Height > 0) Place(area);
    }
}

internal sealed class ReadingTextBox : RichTextBox
{
    public Func<int> WheelPosition;
    public Action<int> WheelAtEdge;

    protected override void WndProc(ref Message message)
    {
        const int MouseWheel = 0x020A;
        int delta = message.Msg == MouseWheel ? (short)(message.WParam.ToInt64() >> 16) : 0;
        if (Math.Abs(delta) < 120 || WheelPosition == null || WheelAtEdge == null ||
            SystemInformation.MouseWheelScrollLines == 0 || ModifierKeys != Keys.None)
        {
            base.WndProc(ref message);
            return;
        }
        int before = WheelPosition();
        base.WndProc(ref message);
        if (WheelPosition() == before) WheelAtEdge(delta > 0 ? -1 : 1);
    }
}

internal sealed class ReadingPaper : Panel
{
    public ReadingPaper()
    {
        SetStyle(ControlStyles.Selectable, true);
        TabStop = false;
    }
}

[Flags]
internal enum SizeEdge { Left = 1, Right = 2, Top = 4, Bottom = 8 }

internal sealed class ReadingSizeGrip : ReadingToolWindow
{
    internal const int GripSize = 6;
    public readonly SizeEdge Edge;
    private Rectangle startingBounds;
    private Point anchor;
    private SizeEdge dragging;
    public event EventHandler ResizeStarted;
    public event EventHandler ResizeFinished;

    public ReadingSizeGrip(Form reader, SizeEdge edge) : base(reader)
    {
        Edge = edge;
        BackColor = ReaderTheme.Accent;
        // A layered window needs nonzero alpha to receive mouse input.
        Opacity = 1.0 / 255.0;
        Cursor = GetResizeCursor(edge);
    }

    public void AlignToReader()
    {
        var frame = Reader.RectangleToScreen(Reader.ClientRectangle);
        Rectangle bounds;
        switch (Edge)
        {
            case SizeEdge.Top: bounds = new Rectangle(frame.Left, frame.Top, frame.Width, GripSize); break;
            case SizeEdge.Bottom: bounds = new Rectangle(frame.Left, frame.Bottom - GripSize, frame.Width, GripSize); break;
            case SizeEdge.Left: bounds = new Rectangle(frame.Left, frame.Top + GripSize, GripSize, frame.Height - 2 * GripSize); break;
            default: bounds = new Rectangle(frame.Right - GripSize, frame.Top + GripSize, GripSize, frame.Height - 2 * GripSize); break;
        }
        if (bounds.Width > 0 && bounds.Height > 0) Place(bounds);
    }

    private SizeEdge EdgeAt(Point point)
    {
        if (Edge == SizeEdge.Top || Edge == SizeEdge.Bottom)
        {
            if (point.X < 13) return Edge | SizeEdge.Left;
            if (point.X >= Width - 13) return Edge | SizeEdge.Right;
        }
        return Edge;
    }

    protected override void OnMouseDown(MouseEventArgs args)
    {
        base.OnMouseDown(args);
        if (args.Button != MouseButtons.Left || Reader.WindowState != FormWindowState.Normal) return;
        Reader.Activate();
        startingBounds = Reader.Bounds;
        anchor = Cursor.Position;
        dragging = EdgeAt(args.Location);
        Capture = true;
        if (ResizeStarted != null) ResizeStarted(this, EventArgs.Empty);
    }

    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args);
        var edge = dragging == 0 ? EdgeAt(args.Location) : dragging;
        Cursor = GetResizeCursor(edge);
        if (dragging == 0 || (Control.MouseButtons & MouseButtons.Left) == 0) return;
        Point current = Cursor.Position;
        int dx = current.X - anchor.X;
        int dy = current.Y - anchor.Y;
        int left = startingBounds.Left;
        int right = startingBounds.Right;
        int top = startingBounds.Top;
        int bottom = startingBounds.Bottom;
        if ((edge & SizeEdge.Left) != 0) left = Math.Min(right - Reader.MinimumSize.Width, left + dx);
        if ((edge & SizeEdge.Right) != 0) right = Math.Max(left + Reader.MinimumSize.Width, right + dx);
        if ((edge & SizeEdge.Top) != 0) top = Math.Min(bottom - Reader.MinimumSize.Height, top + dy);
        if ((edge & SizeEdge.Bottom) != 0) bottom = Math.Max(top + Reader.MinimumSize.Height, bottom + dy);
        Reader.Bounds = Rectangle.FromLTRB(left, top, right, bottom);
    }

    protected override void OnMouseUp(MouseEventArgs args)
    {
        if (args.Button == MouseButtons.Left) Capture = false;
        base.OnMouseUp(args);
    }

    protected override void OnMouseCaptureChanged(EventArgs args)
    {
        if (!Capture && dragging != 0)
        {
            dragging = 0;
            if (ResizeFinished != null) ResizeFinished(this, EventArgs.Empty);
        }
        base.OnMouseCaptureChanged(args);
    }

    private static Cursor GetResizeCursor(SizeEdge edge)
    {
        switch (edge)
        {
            case SizeEdge.Left:
            case SizeEdge.Right: return Cursors.SizeWE;
            case SizeEdge.Top:
            case SizeEdge.Bottom: return Cursors.SizeNS;
            case SizeEdge.Top | SizeEdge.Left:
            case SizeEdge.Bottom | SizeEdge.Right: return Cursors.SizeNWSE;
            default: return Cursors.SizeNESW;
        }
    }
}
