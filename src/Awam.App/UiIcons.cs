using AwAUI.Icons.Lucide;
using AwAUI.Svg;

namespace Awam.App;

/// <summary>Application icon set: the curated Lucide subset shipped with AwAUI plus a few Lucide-style SVG glyphs.</summary>
public static class UiIcons
{
    static SvgDocument Stroke(string body) =>
        SvgDocument.Parse("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\">" + body + "</svg>");

    static SvgDocument Fill(string body) =>
        SvgDocument.Parse("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\" fill=\"currentColor\">" + body + "</svg>");

    public static SvgDocument Search => LucideIcons.Search;
    public static SvgDocument Refresh => LucideIcons.RefreshCw;
    public static SvgDocument Sun => LucideIcons.Sun;
    public static SvgDocument Moon => LucideIcons.Moon;
    public static SvgDocument Settings => LucideIcons.Settings;
    public static SvgDocument Minus => LucideIcons.Minus;
    public static SvgDocument Close => LucideIcons.X;
    public static SvgDocument ChevronDown => LucideIcons.ChevronDown;
    public static SvgDocument ChevronRight => LucideIcons.ChevronRight;
    public static SvgDocument ChevronUp => LucideIcons.ChevronUp;
    public static SvgDocument Copy => LucideIcons.Copy;
    public static SvgDocument Folder => LucideIcons.Folder;
    public static SvgDocument Alert => LucideIcons.TriangleAlert;
    public static SvgDocument Info => LucideIcons.Info;
    public static SvgDocument Layout => LucideIcons.LayoutDashboard;
    public static SvgDocument Window => LucideIcons.PanelLeft;
    public static SvgDocument Check => LucideIcons.Check;
    public static SvgDocument Ellipsis => LucideIcons.Ellipsis;

    public static SvgDocument Pause { get; } = Stroke("<path d=\"M9 5v14M15 5v14\"/>");
    public static SvgDocument Play { get; } = Fill("<path d=\"M7 4l13 8-13 8z\"/>");
    public static SvgDocument Leaf { get; } = Stroke("<path d=\"M20 4c-8 0-16 4-16 12 0 2 2 4 4 4 8 0 12-8 12-16zM4 20l8-8\"/>");
    public static SvgDocument Maximize { get; } = Stroke("<rect x=\"5\" y=\"5\" width=\"14\" height=\"14\" rx=\"1\"/>");
    public static SvgDocument Restore { get; } = Stroke("<rect x=\"5\" y=\"9\" width=\"10\" height=\"10\" rx=\"1\"/><path d=\"M9 5h10v10\"/>");
    public static SvgDocument Download { get; } = Stroke("<path d=\"M12 3v13M7 11l5 5 5-5M5 20h14\"/>");
    public static SvgDocument Activity { get; } = Stroke("<path d=\"M3 12h4l3-8 4 16 3-8h4\"/>");
    public static SvgDocument Server { get; } = Stroke("<rect x=\"4\" y=\"4\" width=\"16\" height=\"6\" rx=\"1\"/><rect x=\"4\" y=\"14\" width=\"16\" height=\"6\" rx=\"1\"/><path d=\"M8 7h.01M8 17h.01\"/>");
    public static SvgDocument Power { get; } = Stroke("<path d=\"M12 3v9M6.3 6.8a8 8 0 1 0 11.4 0\"/>");
    public static SvgDocument Network { get; } = Stroke("<path d=\"M12 3v6M5 21v-6h14v6M12 9l-7 6M12 9l7 6\"/>");
    public static SvgDocument Clock { get; } = Stroke("<circle cx=\"12\" cy=\"12\" r=\"9\"/><path d=\"M12 7v5l3 2\"/>");
    public static SvgDocument AppWindow { get; } = Stroke("<rect x=\"4\" y=\"5\" width=\"16\" height=\"14\" rx=\"2\"/><path d=\"M4 9h16\"/>");
    public static SvgDocument Tree { get; } = Stroke("<path d=\"M6 4v16M18 8v4c0 2-2 3-4 3H6M18 8a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM6 20a2 2 0 1 0 0-4 2 2 0 0 0 0 4z\"/>");
    public static SvgDocument List { get; } = Stroke("<path d=\"M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01\"/>");
    public static SvgDocument Terminal { get; } = Stroke("<path d=\"M4 6l5 6-5 6M12 18h8\"/>");
}
