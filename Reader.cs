using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

public enum ReaderProxyMode { System, Direct, Manual }

internal static class ReaderProxy
{
    public static string NormalizeAddress(string value)
    {
        string address = (value ?? "").Trim();
        if (!address.Contains("://")) address = "http://" + address;
        Uri uri;
        if (!Regex.IsMatch(address, @"\A(?:https?|socks5)://(?:[a-z0-9.-]+|\[[0-9a-f:.]+\]):[0-9]{1,5}/?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
            !Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Port < 1 || uri.Port > 65535 ||
            (uri.HostNameType != UriHostNameType.Dns && uri.HostNameType != UriHostNameType.IPv4 && uri.HostNameType != UriHostNameType.IPv6))
            throw new InvalidDataException("请输入代理地址和端口，例如 http://127.0.0.1:7890。");
        return uri.Scheme + "://" + uri.Host + ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
    }

    public static string BrowserArguments(ReaderProxyMode mode, string address)
    {
        if (mode == ReaderProxyMode.Manual) return "--proxy-server=" + NormalizeAddress(address);
        return mode == ReaderProxyMode.Direct ? "--no-proxy-server" : "";
    }
}

public sealed class ReaderState
{
    public Rectangle Window { get; set; }
    public bool Pinned { get; set; }
    public bool HideOnLeave { get; set; }
    [XmlElement("OpacityPercent")]
    public int LegacyOpacityPercent { get; set; }
    public int? BackgroundOpacity { get; set; }
    [XmlIgnore]
    public int OpacityPercent
    {
        get { return Math.Max(0, Math.Min(100, BackgroundOpacity ?? (LegacyOpacityPercent == 0 ? 100 : LegacyOpacityPercent))); }
        set { BackgroundOpacity = LegacyOpacityPercent = value; }
    }
    public int InkArgb { get; set; }
    public int InkDepth { get; set; }
    public string LocalFont { get; set; }
    public int LocalFontSize { get; set; }
    public bool LocalTab { get; set; }
    public string SelectedBook { get; set; }
    public string LibraryDirectory { get; set; }
    public ReaderProxyMode ProxyMode { get; set; }
    public string ProxyAddress { get; set; }
    public List<Book> Library { get; set; }

    public ReaderState()
    {
        Library = new List<Book>();
        InkDepth = 100;
        LocalFontSize = 13;
    }
}

internal static class Program
{
    private static readonly Assembly Executable = Assembly.GetExecutingAssembly();
    internal static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReadingDesk");

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibrary(string fileName);

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (var mutex = new Mutex(false, @"Local\ReadingDesk"))
        {
            try
            {
                if (!mutex.WaitOne(0))
                {
                    MessageBox.Show("阅读桌面已在运行。可按 Ctrl+Alt+R 呼出窗口。", "阅读桌面");
                    return;
                }
            }
            catch (AbandonedMutexException) { }
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbeddedAssembly;
            try { Run(); }
            catch (Exception error) { MessageBox.Show(error.Message, "阅读桌面启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { mutex.ReleaseMutex(); }
        }
    }

    private static Assembly ResolveEmbeddedAssembly(object sender, ResolveEventArgs args)
    {
        string name = new AssemblyName(args.Name).Name;
        if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.WinForms")
            return null;
        return Assembly.Load(ReadResource(name + ".dll"));
    }

    private static byte[] ReadResource(string name)
    {
        using (var stream = Executable.GetManifestResourceStream(name))
        using (var buffer = new MemoryStream())
        {
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
    }

    internal static string ReadTextResource(string name)
    {
        using (var reader = new StreamReader(Executable.GetManifestResourceStream(name)))
            return reader.ReadToEnd();
    }

    internal static void PrepareWebView()
    {
        byte[] payload = ReadResource("WebView2Loader.dll");
        string version;
        using (var sha = SHA256.Create())
            version = BitConverter.ToString(sha.ComputeHash(payload)).Replace("-", "");
        string folder = Path.Combine(Data, "runtime", version);
        Directory.CreateDirectory(folder);
        string loader = Path.Combine(folder, "WebView2Loader.dll");
        if (!File.Exists(loader))
            File.WriteAllBytes(loader, payload);
        if (LoadLibrary(loader) == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void Run()
    {
        Directory.CreateDirectory(Data);
        Application.Run(new ReaderWindow());
    }
}

internal sealed class ReadingBackdrop : Form
{
    private const uint NoActivate = 0x0010;
    private const uint ShowWindowFlag = 0x0040;
    private const uint HideWindowFlag = 0x0080;

    public ReadingBackdrop()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x00000080 | 0x00080000;
            return parameters;
        }
    }

    public void Place(IntPtr reader, Rectangle bounds, int percent, bool pinned)
    {
        if (TopMost != pinned) TopMost = pinned;
        // An alpha of zero would pass mouse input to apps behind the reader.
        byte alpha = (byte)Math.Max(1, Math.Round(255 * percent / 100.0));
        SetLayeredWindowAttributes(Handle, 0, alpha, 2);
        SetWindowPos(Handle, reader, bounds.X, bounds.Y, bounds.Width, bounds.Height, NoActivate | ShowWindowFlag);
    }

    public void Conceal()
    {
        if (IsHandleCreated)
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0007 | NoActivate | HideWindowFlag);
    }

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}

internal sealed partial class ReaderWindow : Form
{
    private const string WeReadUrl = "https://weread.qq.com/";
    private const int HotkeyId = 1;
    private const int ReadingOnlyHotkeyId = 2;
    private const int RestoreChromeHotkeyId = 3;
    private const int WindowStyleIndex = -16;
    private const int WindowFrameStyles = 0x00C40000;
    private const int ShowScrollBarMessage = 0x0460;
    private const int GetFirstVisibleLine = 0x00CE;
    private const int LineIndex = 0x00BB;
    private const int LineFromChar = 0x0436;
    private const int LineScroll = 0x00B6;
    private const int VerticalScrollMessage = 0x0115;
    private static readonly string StateFile = Path.Combine(Program.Data, "settings.xml");
    private static readonly string DefaultLibraryFolder = Path.Combine(Program.Data, "books");
    private string LibraryFolder { get { return state.LibraryDirectory ?? DefaultLibraryFolder; } }
    private bool HasWorkDirectory { get { return !string.IsNullOrWhiteSpace(state.LibraryDirectory); } }
    private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(ReaderState));
    private static readonly Color PaperColor = ReaderTheme.Paper;
    private static readonly Color InkColor = ReaderTheme.Ink;
    private static readonly string AppearanceScript = Program.ReadTextResource("ReaderAppearance.js");
    private static readonly Color PaperKey = Color.FromArgb(1, 1, 1);
    private readonly ReaderState state;
    private readonly Panel online = new Panel();
    private readonly Panel local = new Panel();
    private readonly ReaderButton onlineMode = new ReaderButton();
    private readonly ReaderButton localMode = new ReaderButton();
    private readonly ReaderButton focusButton = new ReaderButton();
    private readonly ToolTip hints = new ToolTip();
    private readonly Panel onlineContent = new Panel();
    private readonly Panel onlineStatusArea = new Panel();
    private readonly Label onlineStatusTitle = new Label();
    private readonly Label onlineStatus = new Label();
    private readonly ReaderShelfPicker shelf;
    private readonly List<Book> shelfBooks = new List<Book>();
    private readonly Panel readingArea = new Panel();
    private readonly Panel contentsPanel = new Panel();
    private readonly TreeView contentsTree = new TreeView();
    private readonly ReaderButton contentsButton = new ReaderButton();
    private readonly Label chapterStatus = new Label();
    private readonly List<TreeNode> contentsNodes = new List<TreeNode>();
    private readonly ReadingTextBox text = new ReadingTextBox();
    private readonly Panel paper = new ReadingPaper();
    private readonly ReaderButton previous = new ReaderButton();
    private readonly ReaderButton next = new ReaderButton();
    private readonly ReaderButton import = new ReaderButton();
    private readonly ReaderButton emptyImport = new ReaderButton();
    private readonly Panel emptyState = new Panel();
    private readonly Label emptyTitle = new Label();
    private readonly Label emptyDescription = new Label();
    private readonly Panel pageProgress = new Panel();
    private readonly ContextMenuStrip fontMenu = new ReaderPopup();
    private readonly System.Windows.Forms.Timer saveTimer = new System.Windows.Forms.Timer();
    private readonly System.Windows.Forms.Timer hoverTimer = new System.Windows.Forms.Timer();
    private readonly System.Windows.Forms.Timer fontResizeTimer = new System.Windows.Forms.Timer();
    private readonly System.Windows.Forms.Timer shelfTimer = new System.Windows.Forms.Timer();
    private readonly ContextMenuStrip windowOptions = new ReaderPopup();
    private ReadingEye readingEye;
    private ReadingSizeGrip[] readingGrips;
    private ReadingBodyInput readingBodyInput;
    private ReadingDrag bodyDrag;
    private Panel headerBar;
    private Panel onlineToolbar;
    private Panel localToolbar;
    private Panel localFooter;
    private Font localTextFont;
    private TrackBar localFontSize;
    private WebView2 browser;
    private ReadingBackdrop backdrop;
    private Control translucentArea;
    private MouseButtons forwardedButton;
    private int forwardedClickCount;
    private bool initializing;
    private bool hotkeyRegistered;
    private bool changingBook;
    private bool changingChapter;
    private bool loadingBook;
    private bool scanningShelf;
    private bool managingLibrary;
    private bool pointerEntered;
    private bool windowMoving;
    private bool showingFileDialog;
    private bool contentsOpen;
    private bool localSelected;
    private bool readingOnly;
    private bool pointerHidden;
    private Rectangle hoverReturnArea;
    private Rectangle hoverReturnEyeArea;
    private Rectangle? borderlessRestoreBounds;
    private bool readingShortcutRegistered;
    private bool restoreShortcutRegistered;
    private int? resizeOffset;
    private double readingProgress;
    private FormWindowState lastVisibleState = FormWindowState.Normal;
    private Book activeBook;
    private LoadedBook loadedBook;
    private int activeChapter = -1;
    private int chapterWindowStart;
    private int chapterWindowEnd;

    public ReaderWindow()
    {
        state = LoadState();
        foreach (Book book in state.Library.Where(book => book.Folder == null))
        {
            book.Folder = LibraryFolder;
            book.ManagedCopy = true;
        }
        shelf = new ReaderShelfPicker(shelfBooks);
        Text = "阅读桌面";
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = ReaderTheme.Interface;
        BackColor = ReaderTheme.Surface;
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        MinimumSize = new Size(305, 285);
        Size = new Size(860, 760);
        StartPosition = FormStartPosition.CenterScreen;
        if (state.Window.Width >= MinimumSize.Width && state.Window.Height >= MinimumSize.Height &&
            Array.Exists(Screen.AllScreens, screen =>
            {
                var visible = Rectangle.Intersect(screen.WorkingArea, state.Window);
                return visible.Width >= 250 && visible.Height >= 120;
            }))
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = state.Window;
        }
        TopMost = state.Pinned;

        var pages = new Panel { Dock = DockStyle.Fill, BackColor = ReaderTheme.Paper };
        online.Dock = local.Dock = DockStyle.Fill;
        pages.Controls.Add(online);
        pages.Controls.Add(local);
        Controls.Add(pages);
        headerBar = BuildHeader();
        Controls.Add(headerBar);
        BuildReadingGrips();
        BuildOnline();
        BuildLocal();
        SelectView(state.LocalTab, false);
        Shown += async delegate
        {
            if (!localSelected) InitializeOnline();
            await SyncShelf();
            if (localSelected && activeBook == null && shelf.SelectedBook != null) OpenSelectedBook();
            if (!IsDisposed) shelfTimer.Start();
        };
        shelfTimer.Interval = 2500;
        shelfTimer.Tick += async delegate { await SyncShelf(); };
        saveTimer.Interval = 1500;
        saveTimer.Tick += delegate { saveTimer.Stop(); SaveQuietly(); };
        hoverTimer.Interval = 110;
        hoverTimer.Tick += CheckPointer;
        hoverTimer.Enabled = state.HideOnLeave;
        LocationChanged += delegate { SyncBackdrop(); SyncReadingEye(); };
        SizeChanged += delegate { SyncBackdrop(); SyncReadingEye(); };
        VisibleChanged += delegate { SyncBackdrop(); SyncReadingEye(); };
        Activated += delegate { UpdateReadingShortcuts(true); SyncBackdrop(); };
        Deactivate += delegate { UpdateReadingShortcuts(false); };
        paper.SizeChanged += delegate { SyncBackdrop(); };
        ResizeBegin += delegate { BeginReadingResize(); };
        ResizeEnd += delegate { EndReadingResize(); };
        ApplyAppearance();
    }

    private Panel BuildHeader()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = ReaderTheme.Header };
        var mark = new Panel { BackColor = ReaderTheme.Header, Size = new Size(35, 35) };
        mark.Paint += delegate(object sender, PaintEventArgs args)
        {
            args.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var shape = ReaderTheme.Rounded(new Rectangle(0, 0, mark.Width - 1, mark.Height - 1), 9))
            using (var brush = new SolidBrush(ReaderTheme.Accent))
                args.Graphics.FillPath(brush, shape);
            ReaderTheme.DrawGlyph(args.Graphics, ReaderGlyph.Book, new Rectangle(7, 7, mark.Width - 14, mark.Height - 14), Color.White);
        };
        var name = new Label
        {
            Text = "阅读桌面", ForeColor = ReaderTheme.HeaderText, Font = ReaderTheme.Display,
            TextAlign = ContentAlignment.MiddleLeft
        };
        ConfigureButton(onlineMode, "微信读书", ReaderGlyph.Book, ReaderButtonStyle.Header, ReaderTheme.Header);
        ConfigureButton(localMode, "本地小说", ReaderGlyph.Shelf, ReaderButtonStyle.Header, ReaderTheme.Header);
        hints.SetToolTip(onlineMode, "微信读书");
        hints.SetToolTip(localMode, "本地小说");
        onlineMode.Click += delegate { SelectView(false, true); };
        localMode.Click += delegate { SelectView(true, true); };
        var pin = new ReaderButton();
        ConfigureButton(pin, state.Pinned ? "已置顶" : "置顶", ReaderGlyph.Pin,
            state.Pinned ? ReaderButtonStyle.HeaderSelected : ReaderButtonStyle.Header, ReaderTheme.Header);
        pin.Click += delegate
        {
            TopMost = state.Pinned = !TopMost;
            pin.Text = TopMost ? "已置顶" : "置顶";
            pin.ReaderStyle = TopMost ? ReaderButtonStyle.HeaderSelected : ReaderButtonStyle.Header;
            pin.AccessibleName = TopMost ? "取消窗口置顶" : "窗口置顶";
            SyncBackdrop();
            SaveQuietly();
        };
        pin.AccessibleName = state.Pinned ? "取消窗口置顶" : "窗口置顶";
        hints.SetToolTip(pin, "窗口置顶");
        BuildWindowOptions();
        var options = new ReaderButton();
        ConfigureButton(options, "窗口设置", ReaderGlyph.Settings, ReaderButtonStyle.Header, ReaderTheme.Header);
        hints.SetToolTip(options, "窗口设置");
        windowOptions.Opened += delegate { options.ReaderStyle = ReaderButtonStyle.HeaderSelected; };
        windowOptions.Closed += delegate { options.ReaderStyle = ReaderButtonStyle.Header; };
        options.Click += delegate
        {
            windowOptions.Show(options, new Point(options.Width, options.Height + 5), ToolStripDropDownDirection.BelowLeft);
        };
        ConfigureButton(focusButton, "纯正文模式", ReaderGlyph.Eye, ReaderButtonStyle.Header, ReaderTheme.Header);
        focusButton.GlyphOnly = true;
        focusButton.Click += delegate { SetReadingOnly(true); };
        hints.SetToolTip(focusButton, "隐藏操作栏（F9）");
        header.Controls.AddRange(new Control[] { mark, name, onlineMode, localMode, focusButton, pin, options });
        header.Layout += delegate
        {
            int width = header.ClientSize.Width;
            bool compact = width < 560;
            int y = (header.Height - 34) / 2;
            int trailing = compact ? 8 : 15;
            int optionWidth = compact ? 33 : 98;
            int pinWidth = compact ? 33 : 80;
            options.GlyphOnly = pin.GlyphOnly = compact;
            options.SetBounds(width - trailing - optionWidth, y, optionWidth, 34);
            pin.SetBounds(options.Left - pinWidth - 5, y, pinWidth, 34);
            focusButton.SetBounds(pin.Left - 38, y, 33, 34);
            mark.Location = new Point(compact ? 9 : 15, y);
            name.Visible = !compact;
            name.SetBounds(59, y, 92, 34);
            int navigationStart = compact ? mark.Right + 6 : name.Right + 14;
            int room = Math.Max(0, focusButton.Left - navigationStart - 5);
            int navigationWidth = Math.Min(110, (room - 3) / 2);
            onlineMode.GlyphOnly = localMode.GlyphOnly = false;
            if (navigationWidth < Math.Max(onlineMode.GetPreferredSize(Size.Empty).Width, localMode.GetPreferredSize(Size.Empty).Width))
                onlineMode.GlyphOnly = localMode.GlyphOnly = true;
            onlineMode.SetBounds(navigationStart, y, Math.Max(1, navigationWidth), 34);
            localMode.SetBounds(onlineMode.Right + 3, y, Math.Max(1, navigationWidth), 34);
        };
        return header;
    }

    private void SelectView(bool showLocal, bool activate)
    {
        if (activate && localSelected == showLocal) return;
        if (readingOnly) SetReadingOnly(false);
        if (activate && localSelected)
        {
            if (searchOpen) SetSearchOpen(false);
            SaveProgress();
        }
        localSelected = showLocal;
        online.Visible = !showLocal;
        local.Visible = showLocal;
        onlineMode.ReaderStyle = showLocal ? ReaderButtonStyle.Header : ReaderButtonStyle.HeaderSelected;
        localMode.ReaderStyle = showLocal ? ReaderButtonStyle.HeaderSelected : ReaderButtonStyle.Header;
        onlineMode.AccessibleDescription = showLocal ? "切换到微信读书" : "当前页面";
        localMode.AccessibleDescription = showLocal ? "当前页面" : "切换到本地小说";
        ApplyAppearance();
        if (!activate) return;
        if (!showLocal)
            InitializeOnline();
        else
        {
            UpdatePageControls();
            if (activeBook == null && shelf.SelectedBook != null) OpenSelectedBook();
            else if (activeBook != null && paper.Visible)
            {
                text.Focus();
                ScrollToOffset(activeBook.Offset);
            }
        }
        SaveQuietly();
    }

    private bool CanEnterReadingOnly { get { return localSelected ? activeBook != null : IsWeReadReader(); } }

    private void BuildReadingGrips()
    {
        readingGrips = new[]
        {
            new ReadingSizeGrip(this, SizeEdge.Left),
            new ReadingSizeGrip(this, SizeEdge.Right),
            new ReadingSizeGrip(this, SizeEdge.Top),
            new ReadingSizeGrip(this, SizeEdge.Bottom)
        };
        foreach (var grip in readingGrips)
        {
            grip.ResizeStarted += delegate { windowMoving = true; BeginReadingResize(); };
            grip.ResizeFinished += delegate { windowMoving = false; EndReadingResize(); };
        }
    }

    private void BeginReadingResize()
    {
        if (activeBook != null && paper.Visible) resizeOffset = CurrentOffset();
    }

    private void EndReadingResize()
    {
        if (resizeOffset.HasValue && activeBook != null)
        {
            if (paper.Visible) ScrollToOffset(resizeOffset.Value);
            else activeBook.Offset = resizeOffset.Value;
        }
        resizeOffset = null;
        UpdatePageControls();
    }

    private void SyncReadingEye()
    {
        bool show = readingOnly && Visible && !pointerHidden && WindowState != FormWindowState.Minimized && !Disposing;
        Control body = !show ? null : localSelected ? (activeBook != null ? paper : null) :
            (IsWeReadReader() ? onlineContent : null);
        SyncReadingBodyInput(body);
        foreach (var grip in readingGrips)
        {
            if (grip.IsDisposed) continue;
            if (show && WindowState == FormWindowState.Normal) grip.AlignToReader();
            else grip.Hide();
        }
        if (!show)
        {
            if (readingEye != null && !readingEye.IsDisposed) readingEye.Hide();
            return;
        }
        if (readingEye == null)
        {
            readingEye = new ReadingEye(this);
            readingEye.RestoreRequested += delegate { SetReadingOnly(false); };
        }
        readingEye.AlignToReader();
    }

    private void SyncReadingBodyInput(Control body)
    {
        if (body == null)
        {
            if (readingBodyInput != null && !readingBodyInput.IsDisposed) readingBodyInput.Hide();
            return;
        }
        if (readingBodyInput == null)
        {
            readingBodyInput = new ReadingBodyInput(this);
            readingBodyInput.MouseDown += BackdropMouseDown;
            readingBodyInput.MouseUp += BackdropMouseUp;
            readingBodyInput.MouseMove += BackdropMouseMove;
            readingBodyInput.MouseWheel += BackdropMouseWheel;
            readingBodyInput.MouseCaptureChanged += delegate
            {
                if (readingBodyInput.Capture) return;
                bodyDrag = null;
                readingBodyInput.Cursor = Cursors.Default;
            };
        }
        readingBodyInput.AlignToBody(body, WindowState == FormWindowState.Normal ? ReadingSizeGrip.GripSize : 0);
    }

    private void SetReadingOnly(bool enabled)
    {
        if (enabled == readingOnly || enabled && !CanEnterReadingOnly) return;
        if (enabled && searchOpen) SetSearchOpen(false);
        if (enabled && contentsOpen) SetContentsOpen(false);
        if (enabled)
            borderlessRestoreBounds = WindowState == FormWindowState.Maximized ? RestoreBounds : (Rectangle?)null;
        int offset = localSelected && activeBook != null ? CurrentOffset() : 0;
        readingOnly = enabled;
        SuspendLayout();
        try
        {
            headerBar.Visible = !enabled;
            onlineToolbar.Visible = !enabled;
            localToolbar.Visible = !enabled;
            localFooter.Visible = !enabled && activeBook != null;
            if (IsHandleCreated)
            {
                int currentStyle = GetWindowLong(Handle, WindowStyleIndex);
                int updatedStyle = enabled ? currentStyle & ~WindowFrameStyles : currentStyle | WindowFrameStyles;
                SetWindowLong(Handle, WindowStyleIndex, updatedStyle);
                int borderColor = enabled ? unchecked((int)0xFFFFFFFE) : -1;
                DwmSetWindowAttribute(Handle, 34, ref borderColor, sizeof(int));
                const uint updateFrame = 0x0020 | 0x0010 | 0x0004 | 0x0002 | 0x0001;
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, updateFrame);
            }
        }
        finally { ResumeLayout(true); }
        LayoutPaper();
        text.TabStop = !enabled;
        if (localSelected && activeBook != null)
        {
            FocusLocalReading();
            ApplyReadingScrollBar();
            ScrollToOffset(offset);
            UpdatePageControls();
            SaveQuietly();
        }
        else if (browser != null)
        {
            UpdateWeReadStyle();
            browser.Focus();
        }
        UpdateReadingShortcuts(Form.ActiveForm == this || GetForegroundWindow() == Handle);
        SyncBackdrop();
        SyncReadingEye();
    }

    internal void ToggleReadingWindowSize()
    {
        if (WindowState == FormWindowState.Maximized)
            RestoreReadingWindowSize();
        else
        {
            borderlessRestoreBounds = Bounds;
            WindowState = FormWindowState.Maximized;
        }
    }

    internal Rectangle RestoreReadingWindowSize()
    {
        Rectangle bounds = borderlessRestoreBounds ?? RestoreBounds;
        borderlessRestoreBounds = null;
        WindowState = FormWindowState.Normal;
        Bounds = bounds;
        return bounds;
    }

    private void ApplyReadingScrollBar()
    {
        if (text.IsHandleCreated)
            SendMessage(text.Handle, ShowScrollBarMessage, (IntPtr)1, readingOnly ? IntPtr.Zero : (IntPtr)1);
    }

    private void FocusLocalReading()
    {
        if (readingOnly) paper.Focus();
        else text.Focus();
    }

    private void UpdateReadingShortcuts(bool active)
    {
        if (!IsHandleCreated) return;
        const uint noRepeat = 0x4000;
        if (active && !readingShortcutRegistered)
            readingShortcutRegistered = RegisterHotKey(Handle, ReadingOnlyHotkeyId, noRepeat, (uint)Keys.F9);
        else if (!active && readingShortcutRegistered)
        {
            UnregisterHotKey(Handle, ReadingOnlyHotkeyId);
            readingShortcutRegistered = false;
        }

        bool needsRestore = active && readingOnly;
        if (needsRestore && !restoreShortcutRegistered)
            restoreShortcutRegistered = RegisterHotKey(Handle, RestoreChromeHotkeyId, noRepeat, (uint)Keys.Escape);
        else if (!needsRestore && restoreShortcutRegistered)
        {
            UnregisterHotKey(Handle, RestoreChromeHotkeyId);
            restoreShortcutRegistered = false;
        }
    }

    private void BuildWindowOptions()
    {
        var panel = new ReaderSettings(state);
        windowOptions.AutoSize = false;
        windowOptions.ClientSize = new Size(panel.Width + 16, panel.Height + 16);
        windowOptions.Items.Add(new ToolStripControlHost(panel) { AutoSize = false, Size = panel.Size, Margin = new Padding(0, 6, 0, 6) });
        windowOptions.Opening += delegate
        {
            panel.AutoHide.FinishAnimation();
            panel.FocusMode.Enabled = CanEnterReadingOnly;
            panel.Proxy.Detail = ReaderProxyDialog.ModeName(state.ProxyMode);
            panel.Cache.Detail = DataSize(CacheBytes());
        };
        panel.FocusMode.Click += delegate { windowOptions.Close(); SetReadingOnly(true); };
        panel.AutoHide.CheckedChanged += delegate
        {
            state.HideOnLeave = panel.AutoHide.Checked;
            pointerEntered = false;
            hoverTimer.Enabled = state.HideOnLeave;
            SaveQuietly();
        };
        panel.OpacitySlider.Changed += value =>
        {
            bool wasTranslucent = HasTranslucentBackground;
            state.OpacityPercent = value;
            if (wasTranslucent != HasTranslucentBackground)
            {
                ApplyAppearance();
                UpdateWeReadStyle();
            }
            else SyncBackdrop();
            ScheduleSettingsSave();
        };
        panel.InkSelected += color =>
        {
            if (color.IsEmpty)
            {
                windowOptions.Close();
                using (var dialog = new ColorDialog { Color = BaseInk, FullOpen = true, AnyColor = true })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    color = dialog.Color;
                }
            }
            state.InkArgb = color.ToArgb();
            panel.RefreshInk(state);
            ApplyInk();
            ScheduleSettingsSave();
        };
        panel.DepthSlider.Changed += value =>
        {
            state.InkDepth = value;
            panel.ResetInk.Enabled = state.InkArgb != 0 || value != 100;
            ApplyInk();
            ScheduleSettingsSave();
        };
        panel.ResetInk.Click += delegate
        {
            state.InkArgb = 0;
            state.InkDepth = 100;
            panel.RefreshInk(state);
            ApplyInk();
            ScheduleSettingsSave();
        };
        panel.Cache.Click += delegate { windowOptions.Close(); ConfirmClearSearch(); };
        panel.Proxy.Click += delegate { windowOptions.Close(); ConfigureProxy(); };
    }

    private void ScheduleSettingsSave()
    {
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void ConfigureProxy()
    {
        using (var dialog = new ReaderProxyDialog(state.ProxyMode, state.ProxyAddress))
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            var previousMode = state.ProxyMode;
            string previousAddress = state.ProxyAddress;
            if (previousMode == dialog.Mode && string.Equals(previousAddress ?? "", dialog.Address, StringComparison.Ordinal)) return;
            state.ProxyMode = dialog.Mode;
            state.ProxyAddress = dialog.Address;
            try { SaveState(); }
            catch (Exception error)
            {
                if (!(error is IOException) && !(error is UnauthorizedAccessException)) throw;
                state.ProxyMode = previousMode;
                state.ProxyAddress = previousAddress;
                MessageBox.Show(this, "无法保存代理设置。\n" + error.Message, "网络代理");
                return;
            }
        }
    }

    private bool HasTranslucentBackground { get { return state.OpacityPercent < 100; } }
    private Color BaseInk { get { return state.InkArgb == 0 ? InkColor : Color.FromArgb(state.InkArgb); } }
    private Color CurrentInk
    {
        get
        {
            Color ink = BaseInk;
            double mix = (100 - Math.Max(0, Math.Min(100, state.InkDepth))) * 0.0075;
            return Color.FromArgb((int)Math.Round(ink.R + (PaperColor.R - ink.R) * mix),
                (int)Math.Round(ink.G + (PaperColor.G - ink.G) * mix),
                (int)Math.Round(ink.B + (PaperColor.B - ink.B) * mix));
        }
    }

    private static string ToCssColor(Color color)
    {
        return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
    }

    private void ApplyInk()
    {
        text.ForeColor = CurrentInk;
        UpdateWeReadStyle();
    }

    private void ApplyAppearance()
    {
        focusButton.Enabled = CanEnterReadingOnly;
        bool clearPaper = HasTranslucentBackground && localSelected && activeBook != null;
        bool clearWeRead = HasTranslucentBackground && !localSelected && IsWeReadReader();
        translucentArea = clearPaper ? paper : clearWeRead ? onlineContent : null;
        TransparencyKey = translucentArea != null ? PaperKey : Color.Empty;
        text.BackColor = paper.BackColor = clearPaper ? PaperKey : PaperColor;
        text.ForeColor = CurrentInk;
        if (browser != null)
        {
            onlineContent.BackColor = clearWeRead ? PaperKey : Color.Empty;
            Color webBackground = clearWeRead ? Color.Transparent : Color.White;
            if (browser.DefaultBackgroundColor != webBackground)
                browser.DefaultBackgroundColor = webBackground;
        }
        SyncBackdrop();
    }

    private void SyncBackdrop()
    {
        if (translucentArea == null || !translucentArea.Visible || !IsHandleCreated ||
            WindowState == FormWindowState.Minimized || !Visible || pointerHidden || Disposing)
        {
            if (backdrop != null) backdrop.Conceal();
            return;
        }
        Rectangle bounds = translucentArea.RectangleToScreen(translucentArea.ClientRectangle);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        if (backdrop == null)
        {
            backdrop = new ReadingBackdrop { BackColor = PaperColor };
            backdrop.MouseWheel += BackdropMouseWheel;
            backdrop.MouseDown += BackdropMouseDown;
            backdrop.MouseUp += BackdropMouseUp;
            backdrop.MouseMove += BackdropMouseMove;
        }
        backdrop.Place(Handle, bounds, state.OpacityPercent, TopMost);
    }

    private void BackdropMouseDown(object sender, MouseEventArgs args)
    {
        var surface = (Control)sender;
        Activate();
        if (localSelected) FocusLocalReading();
        else if (browser != null) browser.Focus();
        Point point = surface.PointToScreen(args.Location);
        if (surface == readingBodyInput && args.Button == MouseButtons.Left && (localSelected || ModifierKeys == Keys.None))
        {
            bodyDrag = new ReadingDrag(this, point);
            surface.Capture = true;
            return;
        }
        if (localSelected || browser == null || args.Button == MouseButtons.None) return;
        forwardedButton = args.Button;
        forwardedClickCount = Math.Max(1, args.Clicks);
        surface.Capture = true;
        ForwardWebMouse("mousePressed", point, args.Button, args.Button, forwardedClickCount);
    }

    private void BackdropMouseUp(object sender, MouseEventArgs args)
    {
        var surface = (Control)sender;
        Point point = surface.PointToScreen(args.Location);
        if (surface == readingBodyInput && args.Button == MouseButtons.Left && bodyDrag != null)
        {
            bool moved = bodyDrag.Move(point);
            bodyDrag = null;
            surface.Capture = false;
            if (!moved && !localSelected)
            {
                int count = Math.Max(1, args.Clicks);
                ForwardWebMouse("mousePressed", point, args.Button, args.Button, count);
                ForwardWebMouse("mouseReleased", point, args.Button, MouseButtons.None, count);
            }
            return;
        }
        if (forwardedButton == MouseButtons.None || forwardedButton != args.Button) return;
        int clicks = forwardedClickCount;
        forwardedButton = MouseButtons.None;
        surface.Capture = false;
        ForwardWebMouse("mouseReleased", point, args.Button, MouseButtons.None, clicks);
    }

    private void BackdropMouseMove(object sender, MouseEventArgs args)
    {
        var surface = (Control)sender;
        Point point = surface.PointToScreen(args.Location);
        if (surface == readingBodyInput && bodyDrag != null)
        {
            if (bodyDrag.Move(point) && localSelected) surface.Cursor = Cursors.SizeAll;
            return;
        }
        ForwardWebMouse("mouseMoved", point, MouseButtons.None, forwardedButton);
    }

    private void BackdropMouseWheel(object sender, MouseEventArgs args)
    {
        if (localSelected)
        {
            int lines = SystemInformation.MouseWheelScrollLines;
            if (lines == -1)
                TurnPage(args.Delta > 0 ? -1 : 1);
            else
            {
                int before = CurrentOffset();
                SendMessage(text.Handle, LineScroll, IntPtr.Zero, (IntPtr)(-args.Delta * lines / 120));
                if (lines > 0 && Math.Abs(args.Delta) >= 120 && CurrentOffset() == before)
                    TurnChapterWindow(args.Delta > 0 ? -1 : 1);
            }
            return;
        }
        ForwardWebMouse("mouseWheel", ((Control)sender).PointToScreen(args.Location), MouseButtons.None, forwardedButton, delta: -args.Delta);
    }

    private async void ForwardWebMouse(string type, Point screenPoint, MouseButtons changed, MouseButtons pressed, int clicks = 0, int delta = 0)
    {
        if (browser == null || localSelected || (!readingOnly && translucentArea != onlineContent) || !IsWeReadReader()) return;
        Point point = browser.PointToClient(screenPoint);
        string button;
        switch (changed)
        {
            case MouseButtons.Left: button = "left"; break;
            case MouseButtons.Right: button = "right"; break;
            case MouseButtons.Middle: button = "middle"; break;
            case MouseButtons.XButton1: button = "back"; break;
            case MouseButtons.XButton2: button = "forward"; break;
            default: button = "none"; break;
        }
        int buttons = (int)pressed >> 20;
        Keys keys = ModifierKeys;
        int modifiers = ((keys & Keys.Alt) != 0 ? 1 : 0) |
            ((keys & Keys.Control) != 0 ? 2 : 0) | ((keys & Keys.Shift) != 0 ? 8 : 0);
        try
        {
            double scale = browser.ZoomFactor * browser.DeviceDpi / 96.0;
            string parameters = string.Format(CultureInfo.InvariantCulture,
                "{{\"type\":\"{0}\",\"x\":{1},\"y\":{2},\"button\":\"{3}\",\"buttons\":{4},\"clickCount\":{5},\"modifiers\":{6},\"deltaX\":0,\"deltaY\":{7}}}",
                type, point.X / scale, point.Y / scale, button, buttons, clicks, modifiers, delta);
            await browser.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", parameters);
        }
        catch (InvalidOperationException) { }
        catch (COMException) { }
    }

    private bool IsWeReadReader()
    {
        Uri page = browser == null ? null : browser.Source;
        return page != null && page.Scheme == Uri.UriSchemeHttps && page.Host == "weread.qq.com" &&
            page.AbsolutePath.StartsWith("/web/reader/", StringComparison.Ordinal);
    }

    // A drag can produce changes faster than WebView2 can repaint. Keep only the newest pending style.
    private bool applyingStyle, stylePending;
    private async void UpdateWeReadStyle()
    {
        if (applyingStyle) { stylePending = true; return; }
        applyingStyle = true;
        try
        {
            do
            {
                stylePending = false;
                if (IsDisposed || Disposing || !IsWeReadReader()) return;
                await SendWeReadStyle();
            } while (stylePending);
        }
        finally { applyingStyle = false; }
    }

    private async Task SendWeReadStyle()
    {
        Color ink = CurrentInk;
        string shadow = ink.GetBrightness() < 0.54f ? "#fff" : "#191919";
        bool customInk = HasTranslucentBackground || state.InkArgb != 0 || state.InkDepth != 100;
        string settings = string.Format(CultureInfo.InvariantCulture,
            "{{ translucent: {0}, ink: {1}, shadow: '{2}', rgb: [{3:F6}, {4:F6}, {5:F6}], readingOnly: {6} }}",
            HasTranslucentBackground ? "true" : "false", customInk ? "'" + ToCssColor(ink) + "'" : "null",
            shadow, ink.R / 255.0, ink.G / 255.0, ink.B / 255.0,
            readingOnly && !localSelected ? "true" : "false");
        try { await browser.ExecuteScriptAsync(AppearanceScript.Replace("READINGDESK_SETTINGS", settings)); }
        catch (InvalidOperationException) { }
        catch (COMException) { }
    }

    private void CheckPointer(object sender, EventArgs args)
    {
        Point cursor = Cursor.Position;
        if (pointerHidden)
        {
            if ((hoverReturnArea.Contains(cursor) || hoverReturnEyeArea.Contains(cursor)) && Control.MouseButtons == MouseButtons.None)
                RevealPointerHiddenWindow(false);
            return;
        }
        if (!Visible || WindowState == FormWindowState.Minimized || windowMoving || showingFileDialog ||
            windowOptions.Visible || fontMenu.Visible || (readingEye != null && (readingEye.MenuOpen || readingEye.IsHolding)) ||
            bodyDrag != null ||
            shelf.DroppedDown || !IsWindowEnabled(Handle))
            return;
        if (ContainsReadingPointer(cursor))
        {
            pointerEntered = true;
            return;
        }
        if (pointerEntered && Control.MouseButtons == MouseButtons.None)
        {
            SaveQuietly();
            hoverReturnArea = Bounds;
            hoverReturnEyeArea = readingEye != null && readingEye.Visible ? readingEye.Bounds : Rectangle.Empty;
            pointerEntered = false;
            pointerHidden = true;
            SyncReadingEye();
            SyncBackdrop();
            ShowNativeWindow(Handle, 0);
        }
    }

    private bool ContainsReadingPointer(Point cursor)
    {
        return Bounds.Contains(cursor) || (readingEye != null && readingEye.Visible && readingEye.Bounds.Contains(cursor));
    }

    private void RevealPointerHiddenWindow(bool activate)
    {
        if (!pointerHidden) return;
        pointerHidden = false;
        if (activate)
        {
            ShowNativeWindow(Handle, 5);
            Activate();
        }
        else
        {
            ShowNativeWindow(Handle, 8);
            IntPtr top = TopMost ? new IntPtr(-1) : IntPtr.Zero;
            const uint keepBoundsAndFocus = 0x0010 | 0x0002 | 0x0001;
            SetWindowPos(Handle, top, 0, 0, 0, 0, keepBoundsAndFocus);
        }
        SyncBackdrop();
        SyncReadingEye();
        pointerEntered = ContainsReadingPointer(Cursor.Position);
    }

    internal void MinimizeReader()
    {
        if (WindowState == FormWindowState.Minimized) return;
        pointerEntered = false;
        lastVisibleState = WindowState;
        if (readingOnly && WindowState == FormWindowState.Normal)
        {
            // WinForms adds the hidden caption and frame after the restore resize.
            // Reapply the original bounds once it has finished processing that resize.
            Rectangle saved = Bounds;
            EventHandler restored = null;
            restored = delegate
            {
                if (WindowState == FormWindowState.Minimized) return;
                Resize -= restored;
                BeginInvoke((Action)delegate
                {
                    if (readingOnly && WindowState == FormWindowState.Normal && Bounds != saved) Bounds = saved;
                });
            };
            Resize += restored;
        }
        SaveQuietly();
        WindowState = FormWindowState.Minimized;
    }

    private static void ConfigureButton(ReaderButton button, string label, ReaderGlyph icon, ReaderButtonStyle style, Color surface)
    {
        button.Text = label;
        button.Glyph = icon;
        button.BackColor = surface;
        button.ReaderStyle = style;
    }

    private ReaderButton AddToolbarButton(Control group, string label, ReaderGlyph icon, EventHandler click)
    {
        var button = new ReaderButton { Font = ReaderTheme.Interface };
        ConfigureButton(button, label, icon, ReaderButtonStyle.Plain, group.BackColor);
        button.Click += click;
        hints.SetToolTip(button, label);
        group.Controls.Add(button);
        return button;
    }

    private void BuildOnline()
    {
        var frame = new ReaderBar { Dock = DockStyle.Top, Height = 50, BackColor = ReaderTheme.Surface };
        onlineToolbar = frame;
        var navigation = new ReaderToolbarGroup();
        var back = AddToolbarButton(navigation, "后退", ReaderGlyph.Back, delegate { if (browser != null && browser.CanGoBack) browser.GoBack(); });
        onlineContent.Tag = back;
        back.Enabled = false;
        AddToolbarButton(navigation, "首页", ReaderGlyph.Home, delegate { if (browser != null) browser.CoreWebView2.Navigate(WeReadUrl); });
        AddToolbarButton(navigation, "刷新", ReaderGlyph.Refresh, delegate
        {
            if (browser != null) browser.Reload();
            else InitializeOnline();
        });
        frame.Controls.Add(navigation);
        frame.Layout += delegate
        {
            int height = frame.ClientSize.Height - 12;
            int x = 4;
            foreach (ReaderButton button in navigation.Controls)
            {
                int width = button.GetPreferredSize(Size.Empty).Width;
                button.SetBounds(x, 3, width, height - 6);
                x += width + 2;
            }
            navigation.SetBounds(12, 6, x + 2, height);
        };
        onlineContent.Dock = DockStyle.Fill;
        onlineStatusArea.Dock = DockStyle.Fill;
        onlineStatusTitle.Text = "正在打开微信读书";
        BuildCenteredState(onlineStatusArea, onlineStatusTitle, onlineStatus, null);
        onlineContent.Controls.Add(onlineStatusArea);
        online.Controls.Add(onlineContent);
        online.Controls.Add(frame);
        onlineContent.Resize += delegate { ResizeOnline(); SyncBackdrop(); };
    }

    private static void BuildCenteredState(Panel panel, Label title, Label detail, ReaderButton action)
    {
        panel.BackColor = ReaderTheme.Paper;
        var illustration = new Panel { Size = new Size(60, 60) };
        illustration.Paint += delegate(object sender, PaintEventArgs args)
        {
            args.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var shape = ReaderTheme.Rounded(new Rectangle(0, 0, 59, 59), 17))
            using (var brush = new SolidBrush(ReaderTheme.AccentSoft))
                args.Graphics.FillPath(brush, shape);
            ReaderTheme.DrawGlyph(args.Graphics, ReaderGlyph.Book, new Rectangle(15, 15, 30, 30), ReaderTheme.Accent);
        };
        title.Font = ReaderTheme.Title;
        title.ForeColor = ReaderTheme.Ink;
        title.TextAlign = ContentAlignment.MiddleCenter;
        detail.ForeColor = ReaderTheme.Muted;
        detail.TextAlign = ContentAlignment.TopCenter;
        panel.Controls.AddRange(new Control[] { illustration, title, detail });
        if (action != null) panel.Controls.Add(action);
        panel.Layout += delegate
        {
            int width = Math.Max(0, Math.Min(390, panel.ClientSize.Width - 24));
            int center = panel.ClientSize.Width / 2;
            bool compact = panel.ClientSize.Height < 215;
            int y = Math.Max(8, (panel.ClientSize.Height - (compact ? 110 : 192)) / 2);
            illustration.Visible = !compact;
            illustration.Location = new Point(center - 30, y);
            if (!compact) y += 69;
            title.SetBounds(center - width / 2, y, width, 38);
            detail.SetBounds(center - width / 2, y + 42, width, 38);
            if (action != null)
            {
                int actionWidth = Math.Min(width, Math.Max(114, action.GetPreferredSize(Size.Empty).Width));
                action.SetBounds(center - actionWidth / 2, y + 85, actionWidth, 34);
            }
        };
    }

    private void ResizeOnline()
    {
        if (browser == null || onlineContent.Width <= 0) return;
        double zoom = Math.Max(0.75, Math.Min(1.0, onlineContent.Width / 680.0));
        if (Math.Abs(browser.ZoomFactor - zoom) > 0.01) browser.ZoomFactor = zoom;
    }

    private async void InitializeOnline()
    {
        if (initializing || browser != null)
            return;
        initializing = true;
        onlineStatusTitle.Text = "正在打开微信读书";
        onlineStatus.Text = "";
        onlineStatusArea.Visible = true;
        onlineStatusArea.BringToFront();
        WebView2 view = null;
        try
        {
            Program.PrepareWebView();
            ReaderProxyMode proxyMode = state.ProxyMode;
            string arguments = ReaderProxy.BrowserArguments(proxyMode, state.ProxyAddress);
            var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = arguments };
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.Data, "web"), options);
            if (IsDisposed) return;
            view = new WebView2 { Dock = DockStyle.Fill, Visible = false };
            onlineContent.Controls.Add(view);
            await view.EnsureCoreWebView2Async(environment);
            if (IsDisposed) return;
            view.CoreWebView2.Settings.IsWebMessageEnabled = false;
            view.CoreWebView2.Settings.AreHostObjectsAllowed = false;
            view.CoreWebView2.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs args)
            {
                Uri uri;
                if (Uri.TryCreate(args.Uri, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps &&
                    (uri.Host == "weread.qq.com" || uri.Host == "open.weixin.qq.com" ||
                     uri.Host == "login.weixin.qq.com" || uri.Host == "wx.qq.com"))
                    return;
                args.Cancel = true;
                if (args.IsUserInitiated) OpenExternal(args.Uri);
            };
            view.CoreWebView2.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs args)
            {
                args.Handled = true;
                if (args.IsUserInitiated) view.CoreWebView2.Navigate(args.Uri);
            };
            view.CoreWebView2.SourceChanged += delegate
            {
                if (readingOnly && !localSelected && !IsWeReadReader()) SetReadingOnly(false);
                ApplyAppearance();
                UpdateWeReadStyle();
            };
            view.CoreWebView2.DOMContentLoaded += delegate { UpdateWeReadStyle(); };
            view.CoreWebView2.HistoryChanged += delegate { ((ReaderButton)onlineContent.Tag).Enabled = view.CanGoBack; };
            view.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs args)
            {
                if (args.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
                onlineStatusTitle.Text = "暂时打不开微信读书";
                onlineStatus.Text = proxyMode == ReaderProxyMode.Manual
                    ? "请检查代理服务是否正在运行，再点击刷新。更改代理后请重新打开软件。"
                    : "请检查网络连接或窗口设置里的网络代理，再点击刷新。";
                onlineStatusArea.Visible = !args.IsSuccess;
                if (!args.IsSuccess) onlineStatusArea.BringToFront();
                else
                {
                    view.BringToFront();
                    ApplyAppearance();
                    UpdateWeReadStyle();
                }
            };
            browser = view;
            ResizeOnline();
            view.Visible = true;
            view.CoreWebView2.Navigate(WeReadUrl);
        }
        catch (Exception error)
        {
            if (view != null) view.Dispose();
            browser = null;
            if (!IsDisposed)
            {
                onlineStatusTitle.Text = "无法启动微信读书";
                onlineStatus.Text = "请确认已安装 Microsoft Edge WebView2 运行时，再点击刷新。";
                hints.SetToolTip(onlineStatus, error.Message);
            }
        }
        finally { initializing = false; }
    }

    private void OpenExternal(string address)
    {
        Uri uri;
        if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception error) { MessageBox.Show(this, error.Message, "无法打开链接"); }
    }

    private void BuildLocal()
    {
        var libraryBar = new ReaderBar { Dock = DockStyle.Top, Height = 50, BackColor = ReaderTheme.Surface };
        localToolbar = libraryBar;
        var shelfGroup = new ReaderToolbarGroup();
        var readingTools = new ReaderToolbarGroup();
        ConfigureButton(import, "导入小说", ReaderGlyph.Plus, ReaderButtonStyle.Accent, libraryBar.BackColor);
        import.Click += ImportBook;
        hints.SetToolTip(import, "导入 EPUB 或 TXT 小说");
        shelf.BackColor = shelfGroup.BackColor;
        shelfGroup.Controls.Add(shelf);
        ConfigureButton(contentsButton, "目录", ReaderGlyph.Contents, ReaderButtonStyle.Plain, readingTools.BackColor);
        contentsButton.Font = ReaderTheme.Interface;
        contentsButton.Click += delegate { SetContentsOpen(!contentsOpen); };
        hints.SetToolTip(contentsButton, "章节目录");
        var fontButton = new ReaderButton { Font = ReaderTheme.Interface };
        ConfigureButton(fontButton, "字体", ReaderGlyph.Type, ReaderButtonStyle.Plain, readingTools.BackColor);
        hints.SetToolTip(fontButton, "本地正文的字体样式");
        fontButton.Click += delegate
        {
            fontMenu.Show(fontButton, new Point(fontButton.Width, fontButton.Height + 4), ToolStripDropDownDirection.BelowLeft);
        };
        BuildFontMenu();
        BuildSearch();
        readingTools.Controls.AddRange(new Control[] { contentsButton, searchButton, fontButton });
        libraryBar.Controls.AddRange(new Control[] { shelfGroup, readingTools, import });
        libraryBar.Layout += delegate
        {
            int width = libraryBar.ClientSize.Width;
            int height = libraryBar.ClientSize.Height - 12;
            const int margin = 12;
            const int gap = 8;
            const int shelfInset = 8;
            const int toolsInset = 12;
            const int minimumBookField = 133;
            int actionSpace = width - 2 * (margin + gap) - shelfInset - toolsInset - minimumBookField;
            contentsButton.GlyphOnly = searchButton.GlyphOnly = fontButton.GlyphOnly = import.GlyphOnly = false;
            if (contentsButton.GetPreferredSize(Size.Empty).Width + searchButton.GetPreferredSize(Size.Empty).Width + fontButton.GetPreferredSize(Size.Empty).Width +
                import.GetPreferredSize(Size.Empty).Width > actionSpace)
                contentsButton.GlyphOnly = searchButton.GlyphOnly = fontButton.GlyphOnly = true;
            int directoryWidth = contentsButton.GetPreferredSize(Size.Empty).Width;
            int searchWidth = searchButton.GetPreferredSize(Size.Empty).Width;
            int fontWidth = fontButton.GetPreferredSize(Size.Empty).Width;
            if (directoryWidth + searchWidth + fontWidth + import.GetPreferredSize(Size.Empty).Width > actionSpace)
                import.GlyphOnly = true;
            int importWidth = import.GetPreferredSize(Size.Empty).Width;
            import.SetBounds(width - margin - importWidth, 6, importWidth, height);
            int toolsWidth = directoryWidth + searchWidth + fontWidth + toolsInset;
            readingTools.SetBounds(import.Left - gap - toolsWidth, 6, toolsWidth, height);
            contentsButton.SetBounds(4, 3, directoryWidth, height - 6);
            searchButton.SetBounds(contentsButton.Right + 2, 3, searchWidth, height - 6);
            fontButton.SetBounds(searchButton.Right + 2, 3, fontWidth, height - 6);
            int shelfWidth = Math.Max(1, Math.Min(340, readingTools.Left - margin - gap));
            shelfGroup.SetBounds(margin, 6, shelfWidth, height);
            shelf.SetBounds(4, 3, Math.Max(1, shelfWidth - shelfInset), height - 6);
        };
        shelf.SelectedBookChanged += delegate { if (!changingBook) OpenSelectedBook(); };
        shelf.ManageRequested += ManageLibrary;
        shelf.FolderRequested += ChooseLibraryDirectory;
        shelf.RestoreHiddenRequested += RestoreHiddenBooks;

        var footer = new ReaderBar { Dock = DockStyle.Bottom, Height = 52, BackColor = ReaderTheme.Surface, RuleAtTop = true, Visible = false };
        localFooter = footer;
        var pageBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1,
            Padding = new Padding(13, 7, 13, 6), BackColor = footer.BackColor
        };
        pageBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 85));
        pageBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pageBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 85));
        ConfigureButton(previous, "上一页", ReaderGlyph.Previous, ReaderButtonStyle.Outline, pageBar.BackColor);
        ConfigureButton(next, "下一页", ReaderGlyph.Next, ReaderButtonStyle.Outline, pageBar.BackColor);
        previous.Dock = next.Dock = DockStyle.Fill;
        next.Margin = new Padding(4, 0, 0, 0);
        previous.Click += delegate { TurnPage(-1); };
        next.Click += delegate { TurnPage(1); };
        chapterStatus.Dock = DockStyle.Fill;
        chapterStatus.ForeColor = ReaderTheme.Muted;
        chapterStatus.TextAlign = ContentAlignment.MiddleCenter;
        chapterStatus.AutoEllipsis = true;
        pageBar.Controls.Add(previous, 0, 0);
        pageBar.Controls.Add(chapterStatus, 1, 0);
        pageBar.Controls.Add(next, 2, 0);
        pageProgress.Dock = DockStyle.Top;
        pageProgress.Height = 3;
        pageProgress.BackColor = ReaderTheme.Rule;
        pageProgress.Paint += delegate(object sender, PaintEventArgs args)
        {
            using (var fill = new SolidBrush(ReaderTheme.Accent))
                args.Graphics.FillRectangle(fill, 0, 0, (int)Math.Round(readingProgress * pageProgress.Width), pageProgress.Height);
        };
        footer.Controls.Add(pageBar);
        footer.Controls.Add(pageProgress);

        text.Dock = DockStyle.Fill;
        text.ReadOnly = true;
        text.HideSelection = false;
        text.DetectUrls = false;
        text.WordWrap = true;
        text.ScrollBars = RichTextBoxScrollBars.Vertical;
        localTextFont = ReaderFont.Resolve(state.LocalFont).Create(LocalFontSize);
        text.Font = localTextFont;
        text.BackColor = PaperColor;
        text.ForeColor = InkColor;
        text.BorderStyle = BorderStyle.None;
        text.AccessibleName = "小说正文";
        text.VScroll += delegate
        {
            if (activeBook != null && !changingChapter)
            {
                SaveProgress();
                UpdatePageControls();
                saveTimer.Stop();
                saveTimer.Start();
            }
        };
        text.WheelPosition = CurrentOffset;
        text.WheelAtEdge = direction => TurnChapterWindow(direction);
        paper.Dock = DockStyle.Fill;
        paper.Resize += delegate { LayoutPaper(); };
        paper.Controls.Add(text);
        LayoutPaper();
        emptyState.Dock = DockStyle.Fill;
        emptyImport.Click += delegate(object sender, EventArgs args)
        {
            if (HasWorkDirectory) ImportBook(sender, args);
            else ChooseLibraryDirectory(sender, args);
        };
        BuildCenteredState(emptyState, emptyTitle, emptyDescription, emptyImport);
        UpdateWorkDirectoryControls();

        contentsPanel.BackColor = ReaderTheme.Side;
        contentsPanel.Padding = new Padding(13, 12, 13, 11);
        var contentsHeading = new Label
        {
            Text = "目录", Dock = DockStyle.Top, Height = 38, Font = ReaderTheme.Display,
            ForeColor = ReaderTheme.Accent, TextAlign = ContentAlignment.MiddleLeft
        };
        var closeContents = new ReaderButton { Dock = DockStyle.Bottom, Height = 34 };
        ConfigureButton(closeContents, "关闭目录", ReaderGlyph.Back, ReaderButtonStyle.Outline, contentsPanel.BackColor);
        closeContents.Click += delegate { SetContentsOpen(false); };
        contentsTree.Dock = DockStyle.Fill;
        contentsTree.BackColor = contentsPanel.BackColor;
        contentsTree.ForeColor = ReaderTheme.Ink;
        contentsTree.BorderStyle = BorderStyle.None;
        contentsTree.HideSelection = false;
        contentsTree.ShowLines = false;
        contentsTree.DrawMode = TreeViewDrawMode.OwnerDrawText;
        contentsTree.ItemHeight = 31;
        contentsTree.Indent = 16;
        contentsTree.AccessibleName = "章节目录";
        contentsTree.DrawNode += delegate(object sender, DrawTreeNodeEventArgs args)
        {
            bool selected = (args.State & TreeNodeStates.Selected) != 0;
            var row = new Rectangle(args.Bounds.X, args.Bounds.Y,
                Math.Max(1, contentsTree.ClientSize.Width - args.Bounds.X - 5), args.Bounds.Height);
            using (var background = new SolidBrush(contentsPanel.BackColor))
                args.Graphics.FillRectangle(background, row);
            var area = new Rectangle(args.Bounds.X, args.Bounds.Y + 2,
                Math.Max(1, contentsTree.ClientSize.Width - args.Bounds.X - 6), args.Bounds.Height - 4);
            if (selected)
            {
                using (var path = ReaderTheme.Rounded(area, 6))
                using (var fill = new SolidBrush(ReaderTheme.AccentLight))
                    args.Graphics.FillPath(fill, path);
            }
            var caption = new Rectangle(area.X + 4, area.Y, Math.Max(1, area.Width - 8), area.Height);
            TextRenderer.DrawText(args.Graphics, args.Node.Text, selected ? ReaderTheme.Strong : ReaderTheme.Interface,
                caption, selected ? ReaderTheme.Accent : ReaderTheme.Ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if ((args.State & TreeNodeStates.Focused) != 0 && contentsTree.Focused)
                ControlPaint.DrawFocusRectangle(args.Graphics, Rectangle.Inflate(area, -2, -2), ReaderTheme.Accent, ReaderTheme.AccentLight);
        };
        contentsTree.NodeMouseClick += delegate(object sender, TreeNodeMouseClickEventArgs args)
        {
            if (args.Button == MouseButtons.Left && args.Node.Bounds.Contains(args.Location)) OpenContentsEntry(args.Node);
        };
        contentsTree.KeyDown += delegate(object sender, KeyEventArgs args)
        {
            if (args.KeyCode != Keys.Enter) return;
            OpenContentsEntry(contentsTree.SelectedNode);
            args.SuppressKeyPress = true;
        };
        contentsPanel.Controls.Add(contentsTree);
        contentsPanel.Controls.Add(contentsHeading);
        contentsPanel.Controls.Add(closeContents);
        contentsPanel.Visible = false;
        readingArea.Dock = DockStyle.Fill;
        readingArea.Controls.Add(paper);
        readingArea.Controls.Add(emptyState);
        readingArea.Controls.Add(contentsPanel);
        readingArea.Resize += delegate { LayoutContents(); };
        local.Controls.Add(readingArea);
        local.Controls.Add(footer);
        local.Controls.Add(libraryBar);
        UpdatePageControls();
    }

    private void BuildFontMenu()
    {
        var picker = new Panel { Size = new Size(350, 427), BackColor = ReaderTheme.Paper };
        var sizeLabel = new Label
        {
            Text = "字号  " + LocalFontSize, Font = ReaderTheme.Strong, ForeColor = ReaderTheme.Ink,
            Bounds = new Rectangle(13, 10, 310, 23)
        };
        localFontSize = new TrackBar
        {
            Minimum = 10, Maximum = 28, Value = LocalFontSize, SmallChange = 1, LargeChange = 3,
            TickStyle = TickStyle.None, AutoSize = false, Bounds = new Rectangle(13, 33, 323, 31),
            BackColor = picker.BackColor, AccessibleName = "本地正文的字号"
        };
        fontResizeTimer.Interval = 120;
        fontResizeTimer.Tick += delegate { CommitLocalFontSize(); };
        localFontSize.ValueChanged += delegate
        {
            sizeLabel.Text = "字号  " + localFontSize.Value;
            fontResizeTimer.Stop();
            fontResizeTimer.Start();
        };
        fontMenu.Closed += delegate { CommitLocalFontSize(); };

        var available = new ReaderButton { Bounds = new Rectangle(13, 72, 78, 31) };
        var all = new ReaderButton { Bounds = new Rectangle(95, 72, 77, 31) };
        ConfigureButton(available, "可用字体", ReaderGlyph.None, ReaderButtonStyle.HeaderSelected, picker.BackColor);
        ConfigureButton(all, "全部字体", ReaderGlyph.None, ReaderButtonStyle.Plain, picker.BackColor);
        var cards = new FlowLayoutPanel
        {
            Bounds = new Rectangle(12, 112, 326, 280), BackColor = picker.BackColor,
            AutoScroll = true, WrapContents = true, AccessibleName = "字体预览"
        };
        var availability = new Label
        {
            Text = "灰色选项需先在 Windows 安装对应字体",
            Bounds = new Rectangle(13, 398, 323, 20), ForeColor = ReaderTheme.Muted
        };
        bool showAll = false;
        Action refresh = delegate
        {
            available.ReaderStyle = showAll ? ReaderButtonStyle.Plain : ReaderButtonStyle.HeaderSelected;
            all.ReaderStyle = showAll ? ReaderButtonStyle.HeaderSelected : ReaderButtonStyle.Plain;
            availability.Visible = showAll;
            cards.SuspendLayout();
            while (cards.Controls.Count > 0)
            {
                Control previousCard = cards.Controls[0];
                Font preview = previousCard.Font;
                previousCard.Dispose();
                preview.Dispose();
            }
            var chosen = ReaderFont.Resolve(state.LocalFont);
            foreach (var face in ReaderFont.Choices)
            {
                if (!showAll && !face.Selectable) continue;
                var card = new ReaderButton { Size = new Size(98, 45), Margin = new Padding(0, 0, 5, 6), Font = face.Create(10.5f) };
                ConfigureButton(card, face.Name, ReaderGlyph.None, face == chosen ? ReaderButtonStyle.HeaderSelected : ReaderButtonStyle.Outline, picker.BackColor);
                card.Enabled = face.Selectable;
                if (!card.Enabled) card.AccessibleDescription = "未安装";
                card.Click += delegate { SetLocalFont(face); fontMenu.Close(); };
                cards.Controls.Add(card);
            }
            cards.ResumeLayout(true);
        };
        available.Click += delegate { if (showAll) { showAll = false; refresh(); } };
        all.Click += delegate { if (!showAll) { showAll = true; refresh(); } };
        picker.Controls.AddRange(new Control[] { sizeLabel, localFontSize, available, all, cards, availability });
        fontMenu.Items.Add(new ToolStripControlHost(picker) { AutoSize = false, Size = picker.Size, Margin = Padding.Empty });
        var licenses = new ToolStripMenuItem("内置字体许可") { Padding = new Padding(11, 5, 11, 5) };
        licenses.Click += delegate { ShowFontLicenses(); };
        fontMenu.Items.Add(licenses);
        fontMenu.Opening += delegate { refresh(); };
    }

    private int LocalFontSize { get { return Math.Max(10, Math.Min(28, state.LocalFontSize)); } }

    private void CommitLocalFontSize()
    {
        fontResizeTimer.Stop();
        if (localFontSize.Value == LocalFontSize) return;
        state.LocalFontSize = localFontSize.Value;
        ApplyLocalTypography();
    }

    private void SetLocalFont(ReaderFont face)
    {
        if (!face.Selectable || ReferenceEquals(face, ReaderFont.Resolve(state.LocalFont))) return;
        state.LocalFont = face.Key;
        ApplyLocalTypography();
    }

    private void ApplyLocalTypography()
    {
        int offset = activeBook == null ? 0 : paper.Visible ? CurrentOffset() : activeBook.Offset;
        var oldFont = localTextFont;
        localTextFont = ReaderFont.Resolve(state.LocalFont).Create(LocalFontSize);
        text.Font = localTextFont;
        oldFont.Dispose();
        if (activeChapter >= 0)
        {
            ShowChapter(activeChapter, offset);
        }
        SaveQuietly();
    }

    private void ShowFontLicenses()
    {
        var names = Assembly.GetExecutingAssembly().GetManifestResourceNames();
        Array.Sort(names, StringComparer.Ordinal);
        using (var dialog = new Form
        {
            Text = "内置字体许可", StartPosition = FormStartPosition.CenterParent, Size = new Size(660, 540),
            MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false
        })
        using (var notices = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical })
        {
            var output = new System.Text.StringBuilder();
            foreach (string name in names)
                if (name.StartsWith("Fonts.", StringComparison.Ordinal) && name.EndsWith("-OFL.txt", StringComparison.Ordinal))
                    output.AppendLine(name.Substring(6)).AppendLine(Program.ReadTextResource(name)).AppendLine();
            notices.Text = output.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n");
            dialog.Controls.Add(notices);
            dialog.ShowDialog(this);
        }
    }

    private void LayoutPaper()
    {
        if (readingOnly)
        {
            paper.Padding = new Padding(9, 8, 9, 8);
            return;
        }
        int gutter = Math.Max(13, Math.Min(31, paper.Width / 23));
        int left = Math.Max(gutter, (paper.Width - 730) / 2);
        int vertical = paper.Height > 410 ? 26 : 14;
        var padding = new Padding(left, vertical, Math.Max(7, left - 8), vertical - 4);
        if (paper.Padding != padding) paper.Padding = padding;
    }

    private void LayoutContents()
    {
        bool sidebar = readingArea.ClientSize.Width >= 680;
        contentsPanel.Dock = sidebar ? DockStyle.Left : DockStyle.Fill;
        if (sidebar) contentsPanel.Width = Math.Min(248, readingArea.ClientSize.Width / 3);
        searchPanel.Dock = sidebar ? DockStyle.Left : DockStyle.Fill;
        if (sidebar) searchPanel.Width = Math.Min(310, Math.Max(248, readingArea.ClientSize.Width / 3));
        searchPanel.Visible = searchOpen;
        if (localFooter != null)
            localFooter.Visible = activeBook != null && !readingOnly &&
                (!searchOpen || (sidebar && local.ClientSize.Height >= localToolbar.Height + localFooter.Height + 180));
        paper.Visible = (!contentsOpen && !searchOpen) || sidebar;
        emptyState.Visible = activeBook == null;
        contentsPanel.Visible = contentsOpen;
        if ((contentsOpen || searchOpen) && sidebar) paper.BringToFront();
        else if (searchOpen) searchPanel.BringToFront();
        else if (contentsOpen) contentsPanel.BringToFront();
        else if (activeBook == null) emptyState.BringToFront();
        UpdatePageControls();
        SyncBackdrop();
    }

    private void SetContentsOpen(bool open)
    {
        if (open && searchOpen) SetSearchOpen(false);
        if (open == contentsOpen) return;
        if (paper.Visible) SaveProgress();
        contentsOpen = open;
        LayoutContents();
        contentsButton.Text = open ? "收起" : "目录";
        contentsButton.ReaderStyle = open ? ReaderButtonStyle.HeaderSelected : ReaderButtonStyle.Plain;
        if (open)
        {
            SelectCurrentContents();
            contentsTree.Focus();
        }
        else if (activeBook != null)
        {
            text.Focus();
            ScrollToOffset(activeBook.Offset);
        }
        UpdatePageControls();
    }

    private void OpenContentsEntry(TreeNode node)
    {
        if (node == null) return;
        var entry = (ContentsEntry)node.Tag;
        if (entry.Chapter < 0) { node.Toggle(); return; }
        if (!paper.Visible) SetContentsOpen(false);
        text.Focus();
        if (activeChapter == entry.Chapter && entry.Offset >= chapterWindowStart &&
            (chapterWindowEnd == 0 || entry.Offset < chapterWindowEnd)) ScrollToOffset(entry.Offset);
        else ShowChapter(entry.Chapter, entry.Offset);
        UpdatePageControls();
        SaveQuietly();
    }

    private static bool SamePath(string first, string second)
    {
        return string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBookFile(string path)
    {
        string extension = Path.GetExtension(path);
        return SamePath(extension, ".txt") || SamePath(extension, ".epub");
    }

    private async Task SyncShelf()
    {
        if (!HasWorkDirectory || scanningShelf || loadingBook || managingLibrary || showingFileDialog || shelf.DroppedDown || IsDisposed) return;
        string folder = LibraryFolder;
        scanningShelf = true;
        try
        {
            string[] files = await Task.Run(delegate
            {
                return Directory.GetFiles(folder).Where(IsBookFile).Select(Path.GetFileName)
                    .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            });
            if (IsDisposed || loadingBook || managingLibrary || showingFileDialog || shelf.DroppedDown ||
                !SamePath(folder, LibraryFolder)) return;

            var known = new Dictionary<string, Book>(StringComparer.OrdinalIgnoreCase);
            var visible = new List<Book>();
            var filenames = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
            foreach (Book book in state.Library)
            {
                if (!SamePath(book.Folder, folder)) continue;
                if (!string.IsNullOrEmpty(book.File) && (book.ManagedCopy || !known.ContainsKey(book.File)))
                    known[book.File] = book;
                if (book.ManagedCopy && !book.Hidden && filenames.Contains(book.File)) visible.Add(book);
            }

            bool added = false;
            foreach (string file in files)
            {
                Book book;
                if (!known.TryGetValue(file, out book))
                {
                    book = new Book { File = file, Folder = folder, Name = Path.GetFileNameWithoutExtension(file) };
                    state.Library.Add(book);
                    known.Add(file, book);
                    added = true;
                }
                if (!book.ManagedCopy && !book.Hidden) visible.Add(book);
            }
            shelf.CanRestoreHidden = known.Values.Any(book => book.Hidden);
            if (added) SaveQuietly();
            if (visible.SequenceEqual(shelfBooks)) return;
            shelfBooks.Clear();
            shelfBooks.AddRange(visible);
            Book selection = activeBook != null ? visible.Find(book => book == activeBook) :
                visible.Find(book => SamePath(book.File, state.SelectedBook)) ?? visible.FirstOrDefault();
            SelectShelfBook(selection);
            if (localSelected && activeBook == null && selection != null) OpenSelectedBook();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        finally { scanningShelf = false; }
    }

    private async void ChooseLibraryDirectory(object sender, EventArgs args)
    {
        if (loadingBook || managingLibrary) return;
        using (var dialog = new FolderBrowserDialog
        {
            Description = "选择本地阅读的工作目录。目录里的 EPUB 和 TXT 会自动加入书架。",
            SelectedPath = Directory.Exists(LibraryFolder) ? LibraryFolder :
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            ShowNewFolderButton = true
        })
        {
            showingFileDialog = true;
            DialogResult result;
            try { result = dialog.ShowDialog(this); }
            finally { showingFileDialog = false; pointerEntered = false; }
            if (result != DialogResult.OK) return;
            string folder = NormalizeLibraryPath(dialog.SelectedPath);
            bool copyBooks = false;
            if (!SamePath(LibraryFolder, folder) && (HasWorkDirectory || state.Library.Any(book => SamePath(book.Folder, LibraryFolder))))
            {
                using (var confirm = new ReaderDirectoryDialog(LibraryFolder, folder))
                {
                    DialogResult choice = confirm.ShowDialog(this);
                    if (choice != DialogResult.Yes && choice != DialogResult.No) return;
                    copyBooks = choice == DialogResult.Yes;
                }
            }
            try { await ChangeLibraryDirectory(folder, copyBooks); }
            catch (IOException error) { MessageBox.Show(this, error.Message, "无法更换书架目录"); }
            catch (UnauthorizedAccessException error) { MessageBox.Show(this, error.Message, "无法更换书架目录"); }
        }
    }

    private static string NormalizeLibraryPath(string path)
    {
        string folder = Path.GetFullPath(path);
        string driveRoot = Path.GetPathRoot(folder);
        return SamePath(folder, driveRoot) ? folder : folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private async Task ChangeLibraryDirectory(string path, bool copyBooks)
    {
        string folder = NormalizeLibraryPath(path);
        string previous = LibraryFolder;
        bool sameDirectory = SamePath(previous, folder);
        if (sameDirectory && HasWorkDirectory) { await SyncShelf(); return; }

        var copied = new List<string>();
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        SetLoading(true);
        try
        {
            await Task.Run(delegate
            {
                Directory.CreateDirectory(folder);
                if (copyBooks && !sameDirectory)
                    foreach (string source in Directory.GetFiles(previous).Where(IsBookFile))
                        names.Add(Path.GetFileName(source), CopyToLibrary(source, folder, copied));
                Directory.GetFiles(folder);
            });
            if (IsDisposed)
            {
                foreach (string copy in copied) DiscardImportCopy(copy);
                return;
            }
            SaveProgress();
            string previousSetting = state.LibraryDirectory;
            string previousSelection = state.SelectedBook;
            var added = new List<Book>();
            var oldBooks = state.Library.Where(book => SamePath(book.Folder, previous)).ToLookup(book => book.File, StringComparer.OrdinalIgnoreCase);
            var existing = new HashSet<string>(state.Library.Where(book => SamePath(book.Folder, folder))
                .Select(book => book.File), StringComparer.OrdinalIgnoreCase);
            var newFiles = new HashSet<string>(copied.Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                Book old = oldBooks[name.Key].OrderByDescending(book => book.ManagedCopy).FirstOrDefault();
                if (old == null || !existing.Add(name.Value)) continue;
                added.Add(new Book
                {
                    Name = old.ManagedCopy ? old.Name : Path.GetFileNameWithoutExtension(name.Value),
                    Folder = folder, File = name.Value, ManagedCopy = old.ManagedCopy && newFiles.Contains(name.Value), Hidden = old.Hidden,
                    Chapter = old.Chapter, Offset = old.Offset
                });
            }
            state.Library.AddRange(added);
            state.LibraryDirectory = folder;
            string selectedCopy;
            if (!sameDirectory)
                state.SelectedBook = previousSelection != null && names.TryGetValue(previousSelection, out selectedCopy) ? selectedCopy : null;
            try { SaveState(); }
            catch
            {
                state.LibraryDirectory = previousSetting;
                state.SelectedBook = previousSelection;
                state.Library.RemoveRange(state.Library.Count - added.Count, added.Count);
                throw;
            }

        }
        catch
        {
            foreach (string copy in copied) DiscardImportCopy(copy);
            throw;
        }
        finally { if (!IsDisposed) SetLoading(false); }
        if (!sameDirectory)
        {
            if (activeBook != null) ClearCurrentBook();
            shelfBooks.Clear();
            shelf.CanRestoreHidden = false;
            SelectShelfBook(null);
        }
        await SyncShelf();
    }

    private static string CopyToLibrary(string source, string folder, List<string> copied)
    {
        string filename = Path.GetFileName(source);
        string basename = Path.GetFileNameWithoutExtension(filename);
        string extension = Path.GetExtension(filename);
        for (int suffix = 1; ; suffix++)
        {
            string name = suffix == 1 ? filename : basename + " (" + suffix + ")" + extension;
            string target = Path.Combine(folder, name);
            if (File.Exists(target))
            {
                if (SameBookContents(source, target)) return name;
                continue;
            }
            if (Directory.Exists(target)) continue;
            string temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var input = File.OpenRead(source))
                using (var output = new FileStream(temporary, FileMode.CreateNew))
                    input.CopyTo(output);
                File.Move(temporary, target);
                copied.Add(target);
                return name;
            }
            finally { DiscardImportCopy(temporary); }
        }
    }

    private static bool SameBookContents(string first, string second)
    {
        if (new FileInfo(first).Length != new FileInfo(second).Length) return false;
        using (var hash = SHA256.Create())
        using (var left = File.OpenRead(first))
        using (var right = File.OpenRead(second))
            return hash.ComputeHash(left).SequenceEqual(hash.ComputeHash(right));
    }

    private async void RestoreHiddenBooks(object sender, EventArgs args)
    {
        if (loadingBook || managingLibrary) return;
        var hidden = state.Library.Where(book => book.Hidden && SamePath(book.Folder, LibraryFolder)).ToList();
        foreach (Book book in hidden) book.Hidden = false;
        try { SaveState(); }
        catch (IOException error)
        {
            foreach (Book book in hidden) book.Hidden = true;
            MessageBox.Show(this, error.Message, "无法恢复已隐藏小说");
            return;
        }
        catch (UnauthorizedAccessException error)
        {
            foreach (Book book in hidden) book.Hidden = true;
            MessageBox.Show(this, error.Message, "无法恢复已隐藏小说");
            return;
        }
        await SyncShelf();
    }

    private async void ImportBook(object sender, EventArgs args)
    {
        if (loadingBook || !HasWorkDirectory) return;
        string source;
        using (var dialog = new OpenFileDialog { Title = "导入本地小说", Filter = "小说文件 (*.txt;*.epub)|*.txt;*.epub", CheckFileExists = true })
        {
            DialogResult selection;
            showingFileDialog = true;
            try { selection = dialog.ShowDialog(this); }
            finally { showingFileDialog = false; pointerEntered = false; }
            if (selection != DialogResult.OK) return;
            source = dialog.FileName;
        }
        try { await ImportFile(source); }
        catch (Exception error) { if (!IsDisposed) MessageBox.Show(this, error.Message, "导入小说时出错"); }
    }

    private async Task ImportFile(string source)
    {
        if (!HasWorkDirectory)
            throw new InvalidOperationException("请先设置本地阅读的工作目录。");
        if (!IsBookFile(source))
            throw new InvalidDataException("请选择 TXT 或 EPUB 文件。");
        source = Path.GetFullPath(source);
        string folder = LibraryFolder;
        bool inFolder = SamePath(Path.GetDirectoryName(source), folder);
        string name = inFolder ? Path.GetFileName(source) : Guid.NewGuid().ToString("N") + Path.GetExtension(source);
        string target = Path.Combine(folder, name);
        LoadedBook pending = null;
        SetLoading(true);
        try
        {
            pending = await Task.Run(delegate
            {
                Directory.CreateDirectory(folder);
                try
                {
                    if (!inFolder) File.Copy(source, target);
                    return Books.Load(target);
                }
                catch { if (!inFolder) DiscardImportCopy(target); throw; }
            });
            if (IsDisposed) { if (!inFolder) DiscardImportCopy(target); return; }
            SaveProgress();
            var book = inFolder ? state.Library.Find(entry => SamePath(entry.File, name) && SamePath(entry.Folder, folder)) : null;
            bool added = book == null;
            if (added)
            {
                book = new Book { Name = Path.GetFileNameWithoutExtension(source), File = name, Folder = folder, ManagedCopy = !inFolder };
                state.Library.Add(book);
            }
            bool wasHidden = book.Hidden;
            string previousSelection = state.SelectedBook;
            book.Hidden = false;
            state.SelectedBook = book.File;
            try { SaveState(); }
            catch
            {
                if (added) state.Library.Remove(book);
                book.Hidden = wasHidden;
                state.SelectedBook = previousSelection;
                if (!inFolder) DiscardImportCopy(target);
                throw;
            }
            if (!shelfBooks.Contains(book)) shelfBooks.Add(book);
            SelectShelfBook(book);
            DisplayBook(book, pending);
        }
        finally
        {
            if (pending != null && pending != loadedBook) pending.Dispose();
            if (!IsDisposed) SetLoading(false);
        }
    }

    private static void DiscardImportCopy(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private string LibraryCopyPath(Book book)
    {
        string file = book.File;
        if (string.IsNullOrWhiteSpace(file) || file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            file != file.TrimEnd(' ', '.') || Path.GetFileName(file) != file)
            throw new InvalidDataException("书架中的文件名无效。");
        return Path.Combine(book.Folder ?? LibraryFolder, file);
    }

    private void SelectShelfBook(Book book)
    {
        changingBook = true;
        try { shelf.SelectedBook = book; }
        finally { changingBook = false; }
    }

    private void ManageLibrary(object sender, EventArgs args)
    {
        if (loadingBook || shelfBooks.Count == 0) return;

        managingLibrary = true;
        try
        {
            using (var dialog = new ReaderLibraryDialog(shelfBooks, shelf.SelectedBook))
            {
                DialogResult choice = dialog.ShowDialog(this);
                if (choice != DialogResult.OK && choice != DialogResult.Yes) return;
                try { RemoveBooks(dialog.SelectedBooks, choice == DialogResult.Yes); }
                catch (IOException error) { MessageBox.Show(this, error.Message, "无法更新书架"); }
                catch (UnauthorizedAccessException error) { MessageBox.Show(this, error.Message, "无法更新书架"); }
            }
        }
        finally { managingLibrary = false; }
    }

    private void RemoveBooks(IList<Book> books, bool deleteFiles)
    {
        if (loadingBook || books == null) return;
        var removed = new HashSet<Book>(books);
        removed.IntersectWith(shelfBooks.Where(book => SamePath(book.Folder, LibraryFolder)));
        if (removed.Count == 0) return;

        foreach (Book book in removed) book.Hidden = true;
        try { SaveState(); }
        catch
        {
            foreach (Book book in removed) book.Hidden = false;
            throw;
        }

        var failed = new List<Book>();
        if (deleteFiles)
        {
            foreach (var group in removed.GroupBy(book => book.File, StringComparer.OrdinalIgnoreCase).ToList())
            {
                try
                {
                    string path = LibraryCopyPath(group.First());
                    if (!IsBookFile(path)) throw new InvalidDataException("只能删除工作目录里的 EPUB 或 TXT 文件。");
                    File.Delete(path);
                    foreach (Book book in state.Library.Where(book => SamePath(book.Folder, LibraryFolder) &&
                        SamePath(book.File, group.Key))) removed.Add(book);
                }
                catch (InvalidDataException) { failed.AddRange(group); }
                catch (IOException) { failed.AddRange(group); }
                catch (UnauthorizedAccessException) { failed.AddRange(group); }
            }
            foreach (Book book in failed)
            {
                book.Hidden = false;
                removed.Remove(book);
            }
            state.Library.RemoveAll(removed.Contains);
        }

        bool clearedActive = removed.Contains(activeBook);
        Book selection = shelf.SelectedBook;
        int replacementIndex = shelfBooks.FindIndex(removed.Contains);
        shelfBooks.RemoveAll(removed.Contains);
        if (removed.Contains(selection) || clearedActive)
            selection = shelfBooks.Count == 0 ? null : shelfBooks[Math.Min(replacementIndex, shelfBooks.Count - 1)];
        if (clearedActive || removed.Any(book => SamePath(state.SelectedBook, book.File)))
            state.SelectedBook = selection == null ? null : selection.File;
        if (clearedActive) ClearCurrentBook();
        SelectShelfBook(selection);
        shelf.CanRestoreHidden = state.Library.Any(book => book.Hidden && SamePath(book.Folder, LibraryFolder));
        SaveState();
        if (activeBook == null && selection != null) OpenSelectedBook();
        if (failed.Count > 0)
        {
            string titles = string.Join("、", failed.Take(5));
            throw new IOException(failed.Count + " 本小说的文件未能删除，仍保留在书架。\n" + titles +
                (failed.Count > 5 ? " 等" : ""));
        }
    }

    private void ClearCurrentBook()
    {
        ForgetBookSearch();
        if (readingOnly) SetReadingOnly(false);
        if (contentsOpen) SetContentsOpen(false);
        activeChapter = -1;
        activeBook = null;
        loadedBook.Dispose();
        loadedBook = null;
        localFooter.Hide();
        contentsTree.Nodes.Clear();
        contentsNodes.Clear();
        text.Clear();
        LayoutContents();
        ApplyAppearance();
    }

    private async void OpenSelectedBook()
    {
        var book = shelf.SelectedBook;
        if (loadingBook || book == null || book == activeBook) return;
        SetLoading(true);
        SaveProgress();
        LoadedBook pending = null;
        try
        {
            string path = LibraryCopyPath(book);
            pending = await Task.Run(() => Books.Load(path));
            if (!IsDisposed) { DisplayBook(book, pending); SaveQuietly(); }
        }
        catch (Exception error)
        {
            if (IsDisposed) return;
            SelectShelfBook(activeBook);
            MessageBox.Show(this, error.Message, "打不开小说");
        }
        finally
        {
            if (pending != null && pending != loadedBook) pending.Dispose();
            if (!IsDisposed) SetLoading(false);
        }
    }

    private void SetLoading(bool loading)
    {
        loadingBook = loading;
        UpdateWorkDirectoryControls();
        UseWaitCursor = loading;
    }

    private void UpdateWorkDirectoryControls()
    {
        bool configured = HasWorkDirectory;
        shelf.HasWorkDirectory = configured;
        shelf.Enabled = emptyImport.Enabled = !loadingBook;
        import.Enabled = configured && !loadingBook;
        emptyTitle.Text = configured ? "书架还是空的" : "设置本地工作目录";
        emptyDescription.Text = configured ? "导入 EPUB 或 TXT，也可以直接把书放进工作目录。" :
            "本地小说和导入副本都放在这里，目录里的书会自动加入书架。";
        ConfigureButton(emptyImport, configured ? "导入小说" : "设置工作目录",
            configured ? ReaderGlyph.Plus : ReaderGlyph.Settings, ReaderButtonStyle.Accent, ReaderTheme.Paper);
        emptyState.PerformLayout();
    }

    private void DisplayBook(Book book, LoadedBook loaded)
    {
        int index = Math.Max(0, Math.Min(book.Chapter, loaded.Chapters.Count - 1));
        ChapterWindow window = loaded.ReadWindow(index, book.Offset);
        ForgetBookSearch();
        if (loadedBook != null) loadedBook.Dispose();
        activeChapter = -1;
        resizeOffset = null;
        activeBook = book;
        loadedBook = loaded;
        state.SelectedBook = book.File;
        localFooter.Visible = !readingOnly;
        LayoutContents();
        ApplyAppearance();
        BuildContents(loaded.Contents);
        if (contentsOpen && !paper.Visible) SetContentsOpen(false);
        if (localSelected) FocusLocalReading();
        RenderChapter(index, book.Offset, window, false);
    }

    private void BuildContents(List<ContentsEntry> entries)
    {
        contentsTree.BeginUpdate();
        try
        {
            contentsTree.Nodes.Clear();
            contentsNodes.Clear();
            var parents = new List<TreeNode>();
            foreach (var entry in entries)
            {
                int level = Math.Min(entry.Level, parents.Count);
                if (level < parents.Count) parents.RemoveRange(level, parents.Count - level);
                var siblings = level == 0 ? contentsTree.Nodes : parents[level - 1].Nodes;
                var node = siblings.Add(entry.Name);
                node.Tag = entry;
                parents.Add(node);
                if (entry.Chapter >= 0) contentsNodes.Add(node);
            }
            foreach (TreeNode root in contentsTree.Nodes) root.Expand();
        }
        finally { contentsTree.EndUpdate(); }
    }

    private void SelectCurrentContents()
    {
        TreeNode best = null;
        int offset = paper.Visible ? CurrentOffset() : activeBook.Offset;
        int bestOffset = -1;
        foreach (var node in contentsNodes)
        {
            var entry = (ContentsEntry)node.Tag;
            if (entry.Chapter != activeChapter) continue;
            if (best == null || entry.Offset <= offset && entry.Offset >= bestOffset)
            {
                best = node;
                bestOffset = entry.Offset;
            }
        }
        contentsTree.SelectedNode = best;
        if (best != null && contentsOpen) best.EnsureVisible();
    }

    private void ShowChapter(int index, int offset)
    {
        ShowChapterWindow(index, offset, offset == int.MaxValue);
    }

    private void ShowChapterWindow(int index, int offset, bool endOfWindow)
    {
        try { RenderChapter(index, offset, loadedBook.ReadWindow(index, offset), endOfWindow); }
        catch (IOException error) { MessageBox.Show(this, error.Message, "无法读取章节"); }
    }

    private void RenderChapter(int index, int offset, ChapterWindow window, bool endOfWindow)
    {
        changingChapter = true;
        try
        {
            text.Rtf = EpubLayout.WithTypography(window.Chapter, ReaderFont.Resolve(state.LocalFont).Family, LocalFontSize);
            activeChapter = index;
            chapterWindowStart = window.Start;
            chapterWindowEnd = window.End;
            text.SelectAll();
            text.SelectionColor = CurrentInk;
            text.Select(0, 0);
            if (readingOnly) ApplyReadingScrollBar();
            if (endOfWindow)
                SendMessage(text.Handle, VerticalScrollMessage, (IntPtr)7, IntPtr.Zero);
            else
                ScrollToOffset(offset);
        }
        finally { changingChapter = false; }
        SelectCurrentContents();
        UpdatePageControls();
    }

    private void ScrollToOffset(int offset)
    {
        int position = Math.Max(0, Math.Min(text.TextLength, offset - chapterWindowStart));
        text.Select(position, 0);
        int line = (int)SendMessage(text.Handle, LineFromChar, IntPtr.Zero, (IntPtr)position);
        int current = (int)SendMessage(text.Handle, GetFirstVisibleLine, IntPtr.Zero, IntPtr.Zero);
        SendMessage(text.Handle, LineScroll, IntPtr.Zero, (IntPtr)(line - current));
    }

    private int CurrentOffset()
    {
        if (!text.IsHandleCreated) return 0;
        int line = (int)SendMessage(text.Handle, GetFirstVisibleLine, IntPtr.Zero, IntPtr.Zero);
        return chapterWindowStart + Math.Max(0, (int)SendMessage(text.Handle, LineIndex, (IntPtr)line, IntPtr.Zero));
    }

    private void TurnPage(int direction)
    {
        if (activeChapter < 0 || !paper.Visible) return;
        int before = CurrentOffset();
        SendMessage(text.Handle, VerticalScrollMessage, (IntPtr)(direction < 0 ? 2 : 3), IntPtr.Zero);
        if (CurrentOffset() == before)
        {
            if (TurnChapterWindow(direction)) return;
            int target = activeChapter + direction;
            if (target >= 0 && target < loadedBook.Chapters.Count)
                ShowChapter(target, direction < 0 ? int.MaxValue : 0);
        }
        UpdatePageControls();
        SaveQuietly();
    }

    private bool TurnChapterWindow(int direction)
    {
        if (activeChapter < 0 || !paper.Visible || chapterWindowEnd == 0) return false;
        if (direction < 0 && chapterWindowStart > 0)
            ShowChapterWindow(activeChapter, chapterWindowStart - 1, true);
        else if (direction > 0 && chapterWindowEnd < loadedBook.Chapters[activeChapter].Length)
            ShowChapterWindow(activeChapter, chapterWindowEnd, false);
        else return false;
        SaveQuietly();
        return true;
    }

    private void UpdatePageControls()
    {
        bool loaded = activeChapter >= 0;
        var chapters = loadedBook == null ? null : loadedBook.Chapters;
        contentsButton.Enabled = searchButton.Enabled = loaded;
        if (!loaded || !paper.Visible)
        {
            previous.Enabled = next.Enabled = false;
            if (!loaded) readingProgress = 0;
        }
        else
        {
            var scroll = new ScrollInfo { Size = (uint)Marshal.SizeOf(typeof(ScrollInfo)), Mask = 7 };
            bool canScroll = GetScrollInfo(text.Handle, 1, ref scroll) &&
                scroll.Position < scroll.Maximum - Math.Max(0, (int)scroll.Page - 1);
            bool moreInChapter = chapterWindowEnd > 0 && chapterWindowEnd < chapters[activeChapter].Length;
            previous.Enabled = activeChapter > 0 || CurrentOffset() > 0;
            next.Enabled = activeChapter + 1 < chapters.Count || canScroll || moreInChapter;
            int length = chapterWindowEnd == 0 ? text.TextLength : chapters[activeChapter].Length;
            double fraction = canScroll || moreInChapter ? (double)CurrentOffset() / Math.Max(1, length - 1) : 1;
            readingProgress = Math.Min(1, (activeChapter + fraction) / chapters.Count);
        }
        chapterStatus.Text = loaded ? (activeChapter + 1) + " / " + chapters.Count + "  " + chapters[activeChapter].Name : "";
        pageProgress.Invalidate();
    }

    private void SaveProgress()
    {
        if (activeBook == null || activeChapter < 0 || !paper.Visible || pointerHidden || resizeOffset.HasValue ||
            !text.IsHandleCreated || WindowState == FormWindowState.Minimized) return;
        activeBook.Chapter = activeChapter;
        activeBook.Offset = CurrentOffset();
    }

    private static ReaderState LoadState()
    {
        if (File.Exists(StateFile))
        {
            try
            {
                using (var stream = File.OpenRead(StateFile))
                    return (ReaderState)Serializer.Deserialize(stream);
            }
            catch (IOException) { }
            catch (InvalidOperationException) { }
        }
        return new ReaderState();
    }

    private void SaveState()
    {
        SaveProgress();
        state.Window = WindowState == FormWindowState.Normal ? Bounds : borderlessRestoreBounds ?? RestoreBounds;
        state.LocalTab = localSelected;
        string temporary = StateFile + ".tmp";
        using (var stream = File.Create(temporary))
            Serializer.Serialize(stream, state);
        if (File.Exists(StateFile)) File.Replace(temporary, StateFile, null);
        else File.Move(temporary, StateFile);
    }

    private void SaveQuietly()
    {
        try { SaveState(); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void OnHandleCreated(EventArgs args)
    {
        base.OnHandleCreated(args);
        if (!SystemInformation.HighContrast)
        {
            int caption = ColorTranslator.ToWin32(ReaderTheme.Caption);
            int foreground = ColorTranslator.ToWin32(ReaderTheme.HeaderText);
            DwmSetWindowAttribute(Handle, 35, ref caption, sizeof(int));
            DwmSetWindowAttribute(Handle, 36, ref foreground, sizeof(int));
        }
        hotkeyRegistered = RegisterHotKey(Handle, HotkeyId, 0x4003, (uint)Keys.R);
    }

    protected override void OnHandleDestroyed(EventArgs args)
    {
        UpdateReadingShortcuts(false);
        if (hotkeyRegistered) UnregisterHotKey(Handle, HotkeyId);
        hotkeyRegistered = false;
        base.OnHandleDestroyed(args);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0231) windowMoving = true;
        if (message.Msg == 0x0232) windowMoving = false;
        if (message.Msg == 0x0312 && message.WParam.ToInt32() == ReadingOnlyHotkeyId)
        {
            if (!windowOptions.Visible && !fontMenu.Visible && !shelf.DroppedDown) SetReadingOnly(!readingOnly);
            return;
        }
        if (message.Msg == 0x0312 && message.WParam.ToInt32() == RestoreChromeHotkeyId)
        {
            SetReadingOnly(false);
            return;
        }
        if (message.Msg == 0x0312 && message.WParam.ToInt32() == HotkeyId)
        {
            if (pointerHidden)
                RevealPointerHiddenWindow(true);
            else if (Visible && WindowState != FormWindowState.Minimized && Form.ActiveForm == this)
                MinimizeReader();
            else
            {
                pointerEntered = false;
                if (WindowState == FormWindowState.Minimized) WindowState = lastVisibleState;
                Activate();
            }
        }
        base.WndProc(ref message);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (localSelected && activeBook != null && !loadingBook && !windowOptions.Visible && !fontMenu.Visible && !shelf.DroppedDown)
        {
            if (keyData == (Keys.Control | Keys.F)) { SetSearchOpen(true); return true; }
            if (keyData == Keys.Escape && searchOpen) { SetSearchOpen(false); return true; }
            if (keyData == Keys.F3 || keyData == (Keys.Shift | Keys.F3))
            {
                StepMatch(keyData == Keys.F3 ? 1 : -1);
                return true;
            }
            if (keyData == (Keys.Alt | Keys.Left) && searchOrigin.HasValue) { ReturnFromSearch(); return true; }
        }
        if ((keyData == Keys.F9 && (readingOnly || CanEnterReadingOnly) ||
            keyData == Keys.Escape && readingOnly) && !windowOptions.Visible && !fontMenu.Visible && !shelf.DroppedDown)
        {
            SetReadingOnly(keyData == Keys.F9 && !readingOnly);
            return true;
        }
        if ((keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.Shift | Keys.Tab)) &&
            !windowOptions.Visible && !shelf.DroppedDown)
        {
            SelectView(!localSelected, true);
            return true;
        }
        if (localSelected && activeBook != null && paper.Visible && !shelf.Focused && !shelf.DroppedDown &&
            !contentsTree.ContainsFocus && !searchPanel.ContainsFocus && !windowOptions.Visible &&
            (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.PageUp || keyData == Keys.PageDown))
        {
            TurnPage(keyData == Keys.Left || keyData == Keys.PageUp ? -1 : 1);
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopSearch();
            searchDelay.Dispose();
            if (loadedBook != null) loadedBook.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnFormClosing(FormClosingEventArgs args)
    {
        if (loadingBook && args.CloseReason == CloseReason.UserClosing)
        {
            args.Cancel = true;
            return;
        }
        if (fontMenu.Visible) fontMenu.Close();
        if (fontResizeTimer.Enabled) CommitLocalFontSize();
        SaveQuietly();
        readingOnly = false;
        saveTimer.Dispose();
        shelfTimer.Stop();
        shelfTimer.Dispose();
        hoverTimer.Dispose();
        windowOptions.Dispose();
        hints.Dispose();
        fontResizeTimer.Dispose();
        fontMenu.Dispose();
        if (readingEye != null)
        {
            readingEye.Dispose();
            readingEye = null;
        }
        foreach (var grip in readingGrips) grip.Dispose();
        if (readingBodyInput != null) readingBodyInput.Dispose();
        if (backdrop != null)
        {
            backdrop.Dispose();
            backdrop = null;
            translucentArea = null;
        }
        base.OnFormClosing(args);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "ShowWindow")]
    private static extern bool ShowNativeWindow(IntPtr window, int command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct ScrollInfo
    {
        public uint Size, Mask;
        public int Minimum, Maximum;
        public uint Page;
        public int Position, TrackPosition;
    }

    [DllImport("user32.dll")]
    private static extern bool GetScrollInfo(IntPtr window, int bar, ref ScrollInfo state);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
