using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;

internal sealed class ReaderFont
{
    private sealed class Face
    {
        public string Family;
        public PrivateFontCollection Collection;
        public FontFamily Preview;
    }

    public static readonly ReaderFont[] Choices = new[]
    {
        new ReaderFont("default", "系统字体", "Microsoft YaHei"),
        Bundled("source-serif", "思源宋体", "SourceHanSerifCN-Regular.otf", "Source Han Serif CN"),
        Bundled("source-sans", "思源黑体", "SourceHanSansCN-Regular.otf", "Source Han Sans CN"),
        Bundled("wenkai", "霞鹜文楷", "LXGWWenKaiScreen.ttf", "LXGW WenKai Screen"),
        Bundled("chill-song", "寒蝉活宋体", "ChillHuoSong_F_Regular.otf", "ChillHuoSong_F"),
        Bundled("chill-kai", "寒蝉正楷体", "ChillKai.ttf", "ChillKai"),
        new ReaderFont("song", "宋体", "SimSun"),
        new ReaderFont("hei", "黑体", "SimHei"),
        new ReaderFont("kai", "楷体", "KaiTi"),
        new ReaderFont("fangsong", "仿宋", "FangSong"),
        new ReaderFont("fz-song-three", "方正宋三", "方正宋三", "FZSongS-III", "FZSSJW--GB1-0"),
        new ReaderFont("fz-you-song", "方正悠宋", "方正悠宋", "FZYouSongS"),
        new ReaderFont("fz-lanting-hei", "方正兰亭黑", "方正兰亭黑", "FZLanTingHeiS"),
        new ReaderFont("fz-lanting-yuan", "方正兰亭圆", "方正兰亭圆", "FZLanTingYuanS"),
        new ReaderFont("ts-jinkai04", "仓耳今楷 04", "仓耳今楷04", "仓耳今楷 W04", "TsangerJinKai04", "TsangerJinKai-W04"),
        new ReaderFont("ts-jinkai05", "仓耳今楷 05", "仓耳今楷05", "仓耳今楷 W05", "TsangerJinKai05", "TsangerJinKai-W05"),
        new ReaderFont("ts-xuan04", "仓耳玄三 04", "仓耳玄三04", "仓耳玄三 W04", "TsangerXuanSan04", "TsangerXuanSan-W04"),
        new ReaderFont("ts-xuan05", "仓耳玄三 05", "仓耳玄三05", "仓耳玄三 W05", "TsangerXuanSan05", "TsangerXuanSan-W05"),
        new ReaderFont("ts-yun04", "仓耳云黑 04", "仓耳云黑04", "仓耳云黑 W04", "TsangerYunHei04", "TsangerYunHei-W04"),
        new ReaderFont("ts-yun05", "仓耳云黑 05", "仓耳云黑05", "仓耳云黑 W05", "TsangerYunHei05", "TsangerYunHei-W05"),
        new ReaderFont("ts-ming04", "仓耳明楷 04", "仓耳明楷04", "仓耳明楷 W04", "TsangerMingKai04", "TsangerMingKai-W04"),
        new ReaderFont("ts-huaxin", "仓耳华新", "仓耳华新", "TsangerHuaXin"),
        new ReaderFont("kinghwa", "京华老宋体", "京華老宋体", "京华老宋体", "KingHwa_OldSong", "KingHwa OldSong"),
        new ReaderFont("hanyi", "汉仪空山楷", "汉仪空山楷", "汉仪空山楷 W", "HYKongShanKai"),
        new ReaderFont("huiwen", "汇文正楷", "汇文正楷", "Huiwen-zhengkai", "Huiwen Zhengkai")
    };

    private const uint PrivateFont = 0x10;
    private readonly Lazy<Face> face;
    public readonly string Key;
    public readonly string Name;
    public string Family { get { return face.Value == null ? "Microsoft YaHei" : face.Value.Family; } }
    public bool Available { get { return face.Value != null; } }
    public bool Selectable { get { return Available || Key == "default"; } }

    private ReaderFont(string key, string name, params string[] families)
        : this(key, name, () => FindInstalled(families))
    {
    }

    private ReaderFont(string key, string name, Func<Face> load)
    {
        Key = key;
        Name = name;
        face = new Lazy<Face>(load);
    }

    private static ReaderFont Bundled(string key, string name, string file, string family)
    {
        return new ReaderFont(key, name, () => FindInstalled(new[] { family }) ?? RegisterBundled(file, family));
    }

    private static Face FindInstalled(string[] families)
    {
        foreach (string family in families)
        {
            try
            {
                var installed = new FontFamily(family);
                if (installed.IsStyleAvailable(FontStyle.Regular)) return new Face { Family = family, Preview = installed };
                installed.Dispose();
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    private static Face RegisterBundled(string file, string family)
    {
        try
        {
            using (var compressed = Assembly.GetExecutingAssembly().GetManifestResourceStream("Fonts." + file + ".gz"))
            {
                if (compressed == null) return null;
                string folder = Path.Combine(Program.Data, "fonts-v1");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, file);
                if (!File.Exists(path))
                {
                    string temporary = path + ".tmp";
                    using (var output = File.Create(temporary))
                    using (var input = new GZipStream(compressed, CompressionMode.Decompress))
                        input.CopyTo(output);
                    File.Move(temporary, path);
                }
                if (AddFontResourceEx(path, PrivateFont, IntPtr.Zero) == 0) return null;
                var result = new Face { Family = family };
                try
                {
                    result.Collection = new PrivateFontCollection();
                    result.Collection.AddFontFile(path);
                    var names = result.Collection.Families;
                    if (names.Length > 0 && names[0].IsStyleAvailable(FontStyle.Regular)) result.Preview = names[0];
                }
                catch (ArgumentException) { }
                return result;
            }
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static ReaderFont Resolve(string key)
    {
        foreach (var candidate in Choices)
            if (candidate.Key == key && candidate.Selectable) return candidate;
        return Choices[0];
    }

    public Font Create(float size)
    {
        var resolved = face.Value;
        if (resolved != null && resolved.Preview != null)
            return new Font(resolved.Preview, size);
        return resolved == null ? new Font(FontFamily.GenericSansSerif, size) : new Font(resolved.Family, size);
    }

    [DllImport("gdi32.dll", EntryPoint = "AddFontResourceExW", CharSet = CharSet.Unicode)]
    private static extern int AddFontResourceEx(string file, uint flags, IntPtr reserved);
}
