using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// A single hosted panel keeps the popup open while adjusting reading preferences.
internal sealed class ReaderSettings : Panel
{
    internal readonly SettingsRow FocusMode = new SettingsRow("纯正文模式", ReaderGlyph.Eye, 0);
    internal readonly SettingsRow AutoHide = new SettingsRow("鼠标移出隐藏，移回显示", ReaderGlyph.Pointer, 40);
    internal readonly SettingsRow Proxy = new SettingsRow("网络代理", ReaderGlyph.Network, 304);
    internal readonly SettingsRow Cache = new SettingsRow("清除搜索缓存", ReaderGlyph.Cache, 344);
    internal readonly PercentSlider OpacitySlider;
    internal readonly PercentSlider DepthSlider;
    internal readonly ReaderButton ResetInk;
    internal event Action<Color> InkSelected;
    private readonly InkSwatch[] swatches;
    private readonly ToolTip tips = new ToolTip();

    internal ReaderSettings(ReaderState state)
    {
        DoubleBuffered = true;
        Size = new Size(294, 384);
        BackColor = ReaderTheme.Paper;
        ForeColor = ReaderTheme.Ink;
        Font = ReaderTheme.Interface;
        AutoHide.Checked = state.HideOnLeave;
        OpacitySlider = new PercentSlider("背景不透明度", state.OpacityPercent, 99);
        DepthSlider = new PercentSlider("正文颜色深浅", state.InkDepth, 237);
        ResetInk = new ReaderButton {
            Text = "恢复默认", AccessibleName = "恢复默认正文颜色和深浅", Glyph = ReaderGlyph.Refresh,
            Bounds = new Rectangle(201, 153, 91, 30), Font = Font, BackColor = BackColor
        };
        Controls.AddRange(new Control[] { FocusMode, AutoHide, OpacitySlider, ResetInk });
        Color[] colors = { ReaderTheme.Ink, Color.FromArgb(32, 92, 72), Color.FromArgb(49, 76, 119),
            Color.FromArgb(118, 78, 49), Color.FromArgb(133, 57, 72), Color.White, Color.Empty };
        string[] names = { "墨黑", "松绿", "靛蓝", "茶褐", "枣红", "白色", "自定义正文颜色" };
        swatches = new InkSwatch[colors.Length];
        for (int i = 0; i < colors.Length; ++i)
        {
            var swatch = new InkSwatch { AccessibleName = names[i], Ink = colors[i],
                Bounds = new Rectangle(6 + i * 41, 185, 36, 36) };
            tips.SetToolTip(swatch, names[i]);
            swatch.Click += delegate { if (InkSelected != null) InkSelected(swatch.Ink); };
            Controls.Add(swatch);
            swatches[i] = swatch;
        }
        Controls.Add(DepthSlider);
        Controls.Add(Proxy);
        Controls.Add(Cache);
        RefreshInk(state);
    }

    internal void RefreshInk(ReaderState state)
    {
        DepthSlider.Value = state.InkDepth;
        bool matched = false;
        foreach (var swatch in swatches)
        {
            swatch.Selected = swatch.Ink.IsEmpty ? !matched :
                swatch.Ink.ToArgb() == (state.InkArgb == 0 ? ReaderTheme.Ink.ToArgb() : state.InkArgb);
            matched |= swatch.Selected;
            if (swatch.Ink.IsEmpty) swatch.Custom = Color.FromArgb(state.InkArgb);
            swatch.Invalidate();
        }
        ResetInk.Enabled = state.InkArgb != 0 || state.InkDepth != 100;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var line = new Pen(ReaderTheme.Side))
            foreach (int y in new[] { 86, 297 }) e.Graphics.DrawLine(line, 12, y, Width - 12, y);
        TextRenderer.DrawText(e.Graphics, "正文颜色", Font, new Rectangle(13, 153, 120, 30), ForeColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tips.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class SettingsRow : CheckBox
{
    private readonly ReaderGlyph glyph;
    private readonly Timer animation = new Timer { Interval = 15 };
    private float position;
    private bool hovered;
    internal string Detail { get; set; }

    internal SettingsRow(string label, ReaderGlyph icon, int top)
    {
        AutoSize = false;
        DoubleBuffered = true;
        Text = label;
        glyph = icon;
        Cursor = Cursors.Hand;
        AutoCheck = icon == ReaderGlyph.Pointer;
        AccessibleRole = AutoCheck ? AccessibleRole.CheckButton : AccessibleRole.PushButton;
        Bounds = new Rectangle(0, top, 294, 40);
        animation.Tick += delegate {
            position = Math.Max(0, Math.Min(1, position + (Checked ? 0.16f : -0.16f)));
            if (position == 0 || position == 1) animation.Stop();
            Invalidate();
        };
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData != Keys.Enter) return base.ProcessDialogKey(keyData);
        OnClick(EventArgs.Empty);
        return true;
    }

    internal void FinishAnimation()
    {
        animation.Stop();
        position = Checked ? 1 : 0;
        Invalidate();
    }

    protected override void OnCheckedChanged(EventArgs e)
    {
        if (IsHandleCreated && Visible && SystemInformation.IsMenuAnimationEnabled) animation.Start();
        else FinishAnimation();
        base.OnCheckedChanged(e);
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        // ButtonBase marks custom-painted controls opaque, so the shared buffer
        // still contains the previous control's pixels until we fill it.
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool hot = Enabled && (hovered || (Focused && ShowFocusCues));
        if (hot)
            using (var shape = ReaderTheme.Rounded(Rectangle.Inflate(ClientRectangle, -1, -1), 8))
            using (var fill = new SolidBrush(ReaderTheme.AccentSoft)) g.FillPath(fill, shape);
        Color ink = !Enabled ? SystemColors.GrayText : hot ? ReaderTheme.AccentHover : ForeColor;
        ReaderTheme.DrawGlyph(g, glyph, new Rectangle(12, 11, 18, 18), ink);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, Text, Font, new Rectangle(40, 0, Width - 100, Height), ink, flags);
        if (AutoCheck)
        {
            float progress = position * position * (3 - 2 * position);
            Color accent = ReaderTheme.Accent;
            var track = Color.FromArgb((int)(187 + (accent.R - 187) * progress),
                (int)(198 + (accent.G - 198) * progress), (int)(204 + (accent.B - 204) * progress));
            using (var shape = ReaderTheme.Rounded(new Rectangle(Width - 48, 10, 36, 20), 10))
            using (var fill = new SolidBrush(track))
                g.FillPath(fill, shape);
            g.FillEllipse(Brushes.White, Width - 45.5f + progress * 16, 12.5f, 15, 15);
        }
        else if (glyph == ReaderGlyph.Network || glyph == ReaderGlyph.Cache)
        {
            TextRenderer.DrawText(g, Detail ?? "", Font, new Rectangle(120, 0, Width - 152, Height), ReaderTheme.Muted, flags | TextFormatFlags.Right);
            ReaderTheme.DrawGlyph(g, ReaderGlyph.Next, new Rectangle(Width - 25, 13, 14, 14), ReaderTheme.Muted);
        }
        else
        {
            var key = new Rectangle(Width - 43, 10, 30, 20);
            using (var shape = ReaderTheme.Rounded(key, 5))
            using (var fill = new SolidBrush(ReaderTheme.Side)) g.FillPath(fill, shape);
            TextRenderer.DrawText(g, "F9", Font, key, ReaderTheme.Muted, flags | TextFormatFlags.HorizontalCenter);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) animation.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class PercentSlider : Control
{
    private int value;
    private bool hot, dragging;
    internal event Action<int> Changed;
    internal int Value
    {
        get { return value; }
        set
        {
            this.value = Math.Min(100, Math.Max(0, value));
            AccessibleDescription = this.value + "%";
            Invalidate();
        }
    }

    internal PercentSlider(string label, int initial, int top)
    {
        DoubleBuffered = true;
        AccessibleRole = AccessibleRole.Slider;
        Text = AccessibleName = label;
        Value = initial;
        Bounds = new Rectangle(13, top, 268, 50);
    }

    private void Change(int next)
    {
        next = Math.Min(100, Math.Max(0, next));
        if (next == value) return;
        Value = next;
        if (Changed != null) Changed(value);
    }

    private void Drag(int x) { Change((int)Math.Round(100.0 * (x - 9) / (Width - 18))); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || e.Y < 20) return;
        Focus();
        Capture = dragging = true;
        Drag(e.X);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging) Drag(e.X);
        bool over = e.Y >= 20;
        if (hot == over) return;
        hot = over;
        Cursor = hot ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging && e.Button == MouseButtons.Left)
        {
            Drag(e.X);
            Capture = false;
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hot = false; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture) { dragging = false; Invalidate(); }
        base.OnMouseCaptureChanged(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        switch (key)
        {
            case Keys.Left: case Keys.Down: Change(value - 1); break;
            case Keys.Right: case Keys.Up: Change(value + 1); break;
            case Keys.PageUp: Change(value + 10); break;
            case Keys.PageDown: Change(value - 10); break;
            case Keys.Home: Change(0); break;
            case Keys.End: Change(100); break;
            default: return base.ProcessCmdKey(ref msg, key);
        }
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var label = new Rectangle(0, 0, Width, 20);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, Text, Font, label, ForeColor, flags);
        TextRenderer.DrawText(g, value + "%", ReaderTheme.Strong, label, ReaderTheme.Accent, flags | TextFormatFlags.Right);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float x = 9 + (Width - 18) * value / 100f;
        using (var pen = new Pen(ReaderTheme.Rule, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(pen, 9, 35, Width - 9, 35);
            pen.Color = ReaderTheme.Accent;
            if (value > 0) g.DrawLine(pen, 9, 35, x, 35);
        }
        if (hot || dragging || (Focused && ShowFocusCues))
            using (var glow = new SolidBrush(Color.FromArgb(42, ReaderTheme.Accent))) g.FillEllipse(glow, x - 9, 26, 18, 18);
        g.FillEllipse(Brushes.White, x - 6, 29, 12, 12);
        using (var ring = new Pen(ReaderTheme.Accent, dragging ? 3 : 2)) g.DrawEllipse(ring, x - 6, 29, 12, 12);
    }
}

internal sealed class InkSwatch : Button
{
    internal Color Ink { get; set; }
    internal Color Custom { get; set; }
    internal bool Selected;
    private bool hovered;

    internal InkSwatch()
    {
        DoubleBuffered = true;
        FlatStyle = FlatStyle.Flat;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool more = Ink.IsEmpty && !Selected;
        Color color = Ink.IsEmpty ? more ? ReaderTheme.Surface : Custom : Ink;
        using (var fill = new SolidBrush(color)) g.FillEllipse(fill, 6, 6, 24, 24);
        if (color.GetBrightness() > .85)
            using (var outline = new Pen(ReaderTheme.Rule)) g.DrawEllipse(outline, 6, 6, 24, 24);
        if (Selected || hovered || (Focused && ShowFocusCues))
            using (var ring = new Pen(Selected ? ReaderTheme.Accent : ReaderTheme.AccentLight, 2)) g.DrawEllipse(ring, 3, 3, 30, 30);
        if (Selected || more)
            ReaderTheme.DrawGlyph(g, more ? ReaderGlyph.Plus : ReaderGlyph.Check, new Rectangle(10, 10, 16, 16),
                color.GetBrightness() > .6 ? ReaderTheme.Ink : Color.White);
    }
}
