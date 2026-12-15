using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.Svg;
using AwAUI.UI;

namespace Awam.App;

/// <summary>
/// Resolves process icons. Live applications use the real executable icon via SHGetFileInfo + DrawIconEx into a
/// 32x32 DIB (cached by path); demo/background/system processes use a curated vector glyph so tables never show
/// filename initials as fake icons.
/// </summary>
public static class ProcessIcons
{
    const uint ShgfiIcon = 0x100;
    const uint ShgfiLargeIcon = 0;
    const uint DiNormal = 0x0003;
    const int IconSize = 32;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShFileInfo
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfoHeader
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfoW(string pszPath, uint dwFileAttributes, out ShFileInfo psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr hIcon, int cx, int cy, uint istepIfAniCur, IntPtr hbrFlickerFreeDraw, uint diFlags);

    [DllImport("user32.dll")]
    static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

    static readonly ConcurrentDictionary<(int Pid, long CreateTime), string> s_paths = new();
    static readonly ConcurrentDictionary<string, ImageSource?> s_images = new(StringComparer.OrdinalIgnoreCase);

    public static Node Node(ProcessInfo process, bool demo, int box = 23, int glyph = 12)
    {
        if (!demo && process.Category == ProcessCategory.Application && TryGetLiveImage(process, out var source))
        {
            return new Div
            {
                Class = (ClassValue)"app-icon image",
                Style = $"width:{box}px;height:{box}px;",
                Children =
                [
                    new Image { Source = source, Width = Math.Max(12, box - 3), Height = Math.Max(12, box - 3), Alt = process.FriendlyName },
                ],
            };
        }
        var (icon, colorClass) = Fallback(process.Meta.ExeName);
        return new Div
        {
            Class = (ClassValue)("app-icon glyph " + colorClass),
            Style = $"width:{box}px;height:{box}px;",
            Children = [new Icon(icon) { Size = glyph + "px" }],
        };
    }

    public static bool TryGetLiveImage(ProcessInfo process, out ImageSource source)
    {
        source = null!;
        string path = s_paths.GetOrAdd((process.Pid, process.CreateTime100ns), static key => ProcessActions.TryGetPath(key.Pid) ?? string.Empty);
        if (string.IsNullOrEmpty(path)) return false;
        var image = s_images.GetOrAdd(path, static p => ExtractImage(p));
        if (image is null) return false;
        source = image;
        return true;
    }

    static ImageSource? ExtractImage(string path)
    {
        try
        {
            var info = new ShFileInfo();
            IntPtr result = SHGetFileInfoW(path, 0, out info, (uint)Marshal.SizeOf<ShFileInfo>(), ShgfiIcon | ShgfiLargeIcon);
            if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
            try { return IconToImageSource(info.hIcon); }
            finally { DestroyIcon(info.hIcon); }
        }
        catch
        {
            return null;
        }
    }

    static unsafe ImageSource? IconToImageSource(IntPtr icon)
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) return null;
        IntPtr memDc = CreateCompatibleDC(screenDc);
        if (memDc == IntPtr.Zero) { ReleaseDC(IntPtr.Zero, screenDc); return null; }
        IntPtr dib = IntPtr.Zero;
        IntPtr old = IntPtr.Zero;
        try
        {
            var header = new BitmapInfoHeader
            {
                biSize = (uint)sizeof(BitmapInfoHeader),
                biWidth = IconSize,
                biHeight = -IconSize,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0,
            };
            dib = CreateDIBSection(memDc, ref header, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero || bits == IntPtr.Zero) return null;
            old = SelectObject(memDc, dib);
            byte* clear = stackalloc byte[IconSize * IconSize * 4];
            new Span<byte>(clear, IconSize * IconSize * 4).Clear();
            Buffer.MemoryCopy(clear, (void*)bits, IconSize * IconSize * 4, IconSize * IconSize * 4);
            DrawIconEx(memDc, 0, 0, icon, IconSize, IconSize, 0, IntPtr.Zero, DiNormal);

            byte[] bgra = new byte[IconSize * IconSize * 4];
            Marshal.Copy(bits, bgra, 0, bgra.Length);
            bool hasAlpha = false;
            for (int i = 3; i < bgra.Length; i += 4)
                if (bgra[i] != 0) { hasAlpha = true; break; }
            byte[] rgba = new byte[bgra.Length];
            for (int i = 0; i < bgra.Length; i += 4)
            {
                rgba[i] = bgra[i + 2];
                rgba[i + 1] = bgra[i + 1];
                rgba[i + 2] = bgra[i];
                rgba[i + 3] = hasAlpha ? bgra[i + 3] : (byte)255;
            }
            var bitmap = Bitmap.FromRgbaUnpremultiplied(rgba, new PixelSize(IconSize, IconSize));
            return ImageSource.FromBitmap(bitmap);
        }
        finally
        {
            if (old != IntPtr.Zero) SelectObject(memDc, old);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    public static (SvgDocument Icon, string ColorClass) Fallback(string exeName)
    {
        string n = exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exeName[..^4] : exeName;
        return n.ToLowerInvariant() switch
        {
            "msedge" or "chrome" or "firefox" or "brave" or "opera" or "iexplore" => (UiIcons.Globe, "blue"),
            "explorer" or "files" or "nautilus" => (UiIcons.Folder, "orange"),
            "code" or "code - insiders" or "cursor" or "devenv" or "idea64" or "pycharm64" or "rider64" => (UiIcons.Code, "blue"),
            "windowsterminal" or "pwsh" or "powershell" or "cmd" or "conhost" or "openconsole" or "wt" or "bash" or "wsl" => (UiIcons.Terminal, "slate"),
            "teams" or "ms-teams" or "wechat" or "weixin" or "qq" or "dingtalk" or "feishu" or "slack" or "discord" => (UiIcons.Chat, "green"),
            "spotify" or "music" or "cloudmusic" or "qqmusic" => (UiIcons.Play, "green"),
            "steam" or "game" => (UiIcons.Play, "purple"),
            "mspaint" or "paint" or "photoshop" or "figma" => (UiIcons.Palette, "pink"),
            "notepad" or "notepad++" or "wordpad" => (UiIcons.Note, "amber"),
            "taskmgr" or "perfmon" => (UiIcons.Activity, "teal"),
            "system" or "registry" or "memcompression" or "secure system" or "idle" => (UiIcons.Settings, "slate"),
            "svchost" or "services" or "lsass" or "csrss" or "smss" or "wininit" or "winlogon" or "dwm" => (UiIcons.Server, "purple"),
            "msmpeng" or "securityhealthservice" => (UiIcons.Server, "teal"),
            _ => (UiIcons.AppWindow, ColorFromName(n)),
        };
    }

    static string ColorFromName(string name)
    {
        int hash = 0;
        for (int i = 0; i < name.Length; i++) hash = unchecked(hash * 31 + char.ToUpperInvariant(name[i]));
        return ((hash & 0x7fffffff) % 6) switch
        {
            0 => "blue",
            1 => "purple",
            2 => "green",
            3 => "orange",
            4 => "pink",
            _ => "slate",
        };
    }
}
