using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI;
using AwAUI.Platform;
using AwAUI.Text;
using AwAUI.Threading;
using AwAUI.UI;
using ClassValue = AwAUI.UI.ClassValue;

namespace Awam.App;

/// <summary>Hosts the separate non-activating hover-card window near the tray icon (implemented in the desktop app).</summary>
public interface ITrayCardHost
{
    void ShowAt(TrayAnchor anchor);
    void Hide();
    void CloseWindow();
}

public static class TrayCardStyles
{
    public const string Css = """
        .tray-card-host, .tray-card-stage {
            --tc-bg: #151f2c;
            --tc-card: #1b2838;
            --tc-border: #2b3d52;
            --tc-text: #eaf1fb;
            --tc-text2: #a6b6ca;
            --tc-muted: #7d90a7;
            --tc-track: #24354a;
            --tc-accent: #57adff;
            --tc-purple: #9b8cff;
            --tc-pink: #f472b6;
            --tc-green: #34d399;
            --tc-amber: #f5a524;
            --tc-red: #f87171;
            width: 100%;
            height: 100%;
            font-family: "Microsoft YaHei UI", "Segoe UI", "Noto Sans SC", "Noto Sans", sans-serif;
        }
        .tray-card-host.theme-light, .tray-card-stage.theme-light {
            --tc-bg: #ffffff;
            --tc-card: #f4f8fc;
            --tc-border: #d7e2ee;
            --tc-text: #122034;
            --tc-text2: #4b5f77;
            --tc-muted: #7a8ba0;
            --tc-track: #e3edf7;
            --tc-accent: #1677d2;
            --tc-purple: #7666e8;
            --tc-pink: #db4b93;
            --tc-green: #0d9f75;
            --tc-amber: #b45309;
            --tc-red: #dc2626;
        }
        .tray-card-host { background-color: var(--tc-bg); }
        .tray-card-stage {
            display: flex; align-items: center; justify-content: center;
            background: linear-gradient(135deg, #dce7f2 0%, #eef4fa 55%, #d8e5f1 100%);
        }
        .tray-card-preview-frame { width: 320px; height: 276px; }
        .tray-card {
            width: 100%; height: 100%; box-sizing: border-box; padding: 12px 14px; gap: 8px;
            display: flex; flex-direction: column; background-color: var(--tc-bg); color: var(--tc-text);
            border: 1px solid var(--tc-border); border-radius: 12px;
        }
        .tray-card-head { height: 22px; flex-shrink: 0; display: flex; align-items: center; gap: 7px; }
        .tray-card-logo { width: 20px; height: 20px; border-radius: 6px; overflow: hidden; flex-shrink: 0; background-color: transparent; }
        .tray-card-title { font-size: 12px; font-weight: 700; color: var(--tc-text); white-space: nowrap; }
        .tray-card-sub { font-size: 9.5px; color: var(--tc-muted); white-space: nowrap; }
        .tray-card-pill {
            height: 18px; padding: 0 7px; border-radius: 999px; display: flex; align-items: center;
            border: 1px solid var(--tc-border); background-color: var(--tc-card); color: var(--tc-text2);
            font-size: 9px; white-space: nowrap;
        }
        .tray-card-pill.live { color: var(--tc-green); border-color: rgba(52, 211, 153, 0.35); }
        .tray-card-pill.warn { color: var(--tc-amber); border-color: rgba(245, 165, 36, 0.35); }
        .tray-card-tiles { flex: 1; min-height: 0; display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
        .tray-tile {
            min-width: 0; min-height: 0; padding: 8px 10px; border-radius: 9px; background-color: var(--tc-card);
            border: 1px solid var(--tc-border); display: flex; flex-direction: column; justify-content: space-between; gap: 4px;
        }
        .tray-tile-top { display: flex; align-items: center; justify-content: space-between; gap: 6px; }
        .tray-tile-label { font-size: 10px; color: var(--tc-text2); font-weight: 600; letter-spacing: 0.2px; }
        .tray-tile-dot { width: 6px; height: 6px; border-radius: 999px; flex-shrink: 0; }
        .tray-tile-dot.cpu, .tray-meter-fill.cpu { background-color: var(--tc-accent); }
        .tray-tile-dot.mem, .tray-meter-fill.mem { background-color: var(--tc-purple); }
        .tray-tile-dot.gpu, .tray-meter-fill.gpu { background-color: var(--tc-pink); }
        .tray-tile-dot.net, .tray-meter-fill.net { background-color: var(--tc-green); }
        .tray-tile-value { font-size: 19px; font-weight: 700; color: var(--tc-text); line-height: 22px; white-space: nowrap; }
        .tray-tile-value.small { font-size: 12.5px; line-height: 18px; padding-top: 2px; }
        .tray-tile-sub { font-size: 9.5px; color: var(--tc-muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .tray-meter { height: 4px; border-radius: 999px; background-color: var(--tc-track); overflow: hidden; }
        .tray-meter-fill { height: 4px; border-radius: 999px; }
        .tray-card-foot {
            height: 19px; flex-shrink: 0; display: flex; align-items: center; justify-content: space-between; gap: 8px;
            font-size: 9.5px; color: var(--tc-text2);
        }
        .tray-card-foot-text { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .tray-card-foot-hint { color: var(--tc-muted); white-space: nowrap; }
        """;
}

public sealed partial class TrayCardView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var s = store.Snapshot.Value;
        bool light = store.IsLight.Value;
        bool paused = store.Paused.Value;
        bool demo = store.IsDemo.Value;
        bool empty = s.IsEmpty;

        string cpuText = empty ? "—" : Formatting.PercentWhole(s.CpuPercent);
        string memText = empty ? "—" : Formatting.PercentWhole(s.MemoryPercent);
        string gpuText = !empty && s.GpuAvailable ? Formatting.PercentWhole(s.GpuPercent) : "—";
        string netRecv = empty ? "—" : Formatting.Rate(s.NetRecvBytesPerSec);
        string netSend = empty ? "—" : Formatting.Rate(s.NetSendBytesPerSec);
        double cpu = empty ? 0 : Math.Clamp(s.CpuPercent, 0, 100);
        double mem = empty ? 0 : Math.Clamp(s.MemoryPercent, 0, 100);
        double gpu = !empty && s.GpuAvailable ? Math.Clamp(s.GpuPercent, 0, 100) : 0;
        double net = empty ? 0 : Math.Clamp(s.NetTotalBytesPerSec / (1024 * 1024) * 100, 0, 100);

        var head = new Div
        {
            Class = (ClassValue)"tray-card-head",
            Children =
            [
                new Div { Class = (ClassValue)"tray-card-logo", Children = [new Image { Source = AppIcon.Source, Width = 20, Height = 20, Alt = "Awam" }] },
                new Text("Awam") { Class = (ClassValue)"tray-card-title" },
                new Text(Loc.F("当前 v{0}", AwamStore.AppVersion)) { Class = (ClassValue)"tray-card-sub" },
                new Div { Class = (ClassValue)"spacer" },
                new Div
                {
                    Class = (ClassValue)(paused ? "tray-card-pill warn" : demo ? "tray-card-pill" : "tray-card-pill live"),
                    Children = [new Text(paused ? Loc.T("采样已暂停") : demo ? Loc.T("演示数据") : Loc.T("实时数据"))],
                },
            ],
        };

        var tiles = new Div
        {
            Class = (ClassValue)"tray-card-tiles",
            Children =
            [
                Tile(Loc.T("CPU"), cpuText, empty ? "—" : Loc.F("{0} 个逻辑处理器", store.Hardware.LogicalCores), "cpu", cpu, small: false),
                Tile(Loc.T("内存"), memText,
                    empty ? "—" : Loc.F("{0} / {1}", Formatting.Bytes(s.MemoryUsedBytes), Formatting.Bytes(s.MemoryTotalBytes)),
                    "mem", mem, small: false),
                Tile("GPU", gpuText,
                    empty ? "—" : s.GpuAvailable ? Loc.F("专用显存 {0}", Formatting.Bytes(s.GpuDedicatedBytes)) : Loc.T("不可用"),
                    "gpu", gpu, small: false),
                Tile(Loc.T("网络"), empty ? "—" : Loc.F("↓ {0}", netRecv), empty ? "—" : Loc.F("↑ {0}", netSend), "net", net, small: true),
            ],
        };

        var foot = new Div
        {
            Class = (ClassValue)"tray-card-foot",
            Children =
            [
                new Text(empty ? Loc.T("正在等待采样数据…") : Loc.F("磁盘  ↓{0}  ↑{1}", Formatting.Rate(s.DiskReadBytesPerSec), Formatting.Rate(s.DiskWriteBytesPerSec))) { Class = (ClassValue)"tray-card-foot-text" },
                new Text(Loc.T("右键查看更多")) { Class = (ClassValue)"tray-card-foot-hint" },
            ],
        };

        return new Div
        {
            Class = (ClassValue)(light ? "tray-card theme-light" : "tray-card"),
            Children = [head, tiles, foot],
        };
    }

    static Div Tile(string label, string value, string sub, string colorClass, double fraction, bool small)
    {
        string width = string.Create(CultureInfo.InvariantCulture, $"width:{Math.Clamp(fraction, 0, 100):0.#}%;");
        return new Div
        {
            Class = (ClassValue)"tray-tile",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"tray-tile-top",
                    Children =
                    [
                        new Text(label) { Class = (ClassValue)"tray-tile-label" },
                        new Div { Class = (ClassValue)("tray-tile-dot " + colorClass) },
                    ],
                },
                new Text(value) { Class = (ClassValue)(small ? "tray-tile-value small" : "tray-tile-value") },
                new Div
                {
                    Class = (ClassValue)"tray-meter",
                    Children =
                    [
                        new Div { Class = (ClassValue)("tray-meter-fill " + colorClass), Style = width },
                    ],
                },
                new Text(sub) { Class = (ClassValue)"tray-tile-sub" },
            ],
        };
    }
}

/// <summary>Root component for the real hover-card window; supplies the store and card CSS.</summary>
public sealed partial class TrayCardWindowRoot : Component
{
    readonly AwamStore _store;

    public TrayCardWindowRoot(AwamStore store) => _store = store;

    protected override string? GlobalStyleSheet => TrayCardStyles.Css;

    protected override Node Build()
    {
        bool light = _store.IsLight.Value;
        return Provide(_store, new Div
        {
            Class = (ClassValue)(light ? "tray-card-host theme-light" : "tray-card-host"),
            Children = [new TrayCardView()],
        });
    }
}

/// <summary>Root used by Awam.Preview --tray-card to render the hover card deterministically on a neutral stage.</summary>
public sealed partial class TrayCardPreviewRoot : Component
{
    readonly AwamStore _store;

    public TrayCardPreviewRoot(AwamStore store) => _store = store;

    protected override string? GlobalStyleSheet => TrayCardStyles.Css;

    protected override Node Build()
    {
        bool light = _store.IsLight.Value;
        return Provide(_store, new Div
        {
            Class = (ClassValue)(light ? "tray-card-stage theme-light" : "tray-card-stage"),
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"tray-card-preview-frame",
                    Children = [new TrayCardView()],
                },
            ],
        });
    }
}

/// <summary>Creates/shows a small non-activating topmost AwAUI window beside the tray icon and hides it on leave.</summary>
public sealed class TrayCardHost : ITrayCardHost
{
    public const double CardWidth = 320;
    public const double CardHeight = 276;
    const uint SpiGetWorkArea = 0x0030;
    const int SmCxScreen = 0;
    const int SmCyScreen = 1;

    readonly AwamStore _store;
    Window? _window;
    bool _shown;
    bool _closed;

    public struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    static extern uint GetDpiForSystem();
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, out Rect pvParam, uint fWinIni);
    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int nIndex);

    public TrayCardHost(AwamStore store) => _store = store;

    public bool IsVisible => _shown && _window is { IsVisible: true };

    public void ShowAt(TrayAnchor anchor)
    {
        if (_closed) return;
        var dispatcher = _store.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            var copy = anchor;
            dispatcher.Post(() => ShowAt(copy));
            return;
        }
        if (_closed) return;
        if (_window is null)
        {
            var window = new Window(new WindowOptions
            {
                Title = "Awam",
                Size = new Size((float)CardWidth, (float)CardHeight),
                Resizable = false,
                Decorations = WindowDecorations.None,
                ShowInTaskbar = false,
                ShowActivated = false,
                CanActivate = false,
                Topmost = true,
                Icon = AppIcon.WindowBitmap,
                StartupLocation = WindowStartupLocation.Manual,
            });
            window.Content = new TrayCardWindowRoot(_store);
            _window = window;
        }
        var placement = ComputePlacement(anchor, GetWorkArea(), GetDpiScale(), CardWidth, CardHeight);
        var point = new Point((float)placement.X, (float)placement.Y);
        if (!_shown)
        {
            _window.Position = point;
            _window.Show();
            _shown = true;
            _window.Position = point;
        }
        else
        {
            if (!_window.IsVisible) _window.Show();
            _window.Position = point;
        }
        _window.Topmost = true;
    }

    public void Hide()
    {
        var dispatcher = _store.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Post(Hide);
            return;
        }
        if (_shown && _window is not null && !_window.IsClosed && _window.IsVisible)
            _window.Hide();
    }

    public void CloseWindow()
    {
        var dispatcher = _store.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Post(CloseWindow);
            return;
        }
        _closed = true;
        if (_shown && _window is not null && !_window.IsClosed)
            _window.Close();
        _shown = false;
    }

    static double GetDpiScale()
    {
        try
        {
            uint dpi = GetDpiForSystem();
            return dpi >= 72 ? dpi / 96.0 : 1.0;
        }
        catch
        {
            return 1.0;
        }
    }

    static Rect GetWorkArea()
    {
        if (SystemParametersInfoW(SpiGetWorkArea, 0, out Rect rect, 0) && rect.Right > rect.Left && rect.Bottom > rect.Top)
            return rect;
        return new Rect { Left = 0, Top = 0, Right = GetSystemMetrics(SmCxScreen), Bottom = GetSystemMetrics(SmCyScreen) };
    }

    /// <summary>Places the card beside the icon in logical screen coordinates, clamped inside the work area.</summary>
    public static TrayCardPosition ComputePlacement(TrayAnchor anchor, Rect workArea, double scale, double cardWidth, double cardHeight)
    {
        if (scale <= 0) scale = 1.0;
        double workLeft = workArea.Left / scale, workTop = workArea.Top / scale;
        double workRight = workArea.Right / scale, workBottom = workArea.Bottom / scale;
        double anchorLeft = anchor.Left / scale, anchorRight = anchor.Right / scale;
        double anchorTop = anchor.Top / scale, anchorBottom = anchor.Bottom / scale;
        double anchorCenterX = (anchorLeft + anchorRight) * 0.5;
        double anchorCenterY = (anchorTop + anchorBottom) * 0.5;
        double x = Math.Clamp(anchorCenterX - cardWidth * 0.5, workLeft + 8, Math.Max(workLeft + 8, workRight - cardWidth - 8));
        double y;
        if (anchorCenterY < (workTop + workBottom) * 0.5)
            y = anchorBottom + 10;
        else
            y = anchorTop - cardHeight - 10;
        y = Math.Clamp(y, workTop + 8, Math.Max(workTop + 8, workBottom - cardHeight - 8));
        return new TrayCardPosition(x, y);
    }
}

public readonly record struct TrayCardPosition(double X, double Y);

/// <summary>Preview-only application root that renders only the tray hover card on a neutral stage.</summary>
public sealed class AwamTrayCardPreviewApplication : Application
{
    readonly AwamStore _store;

    public AwamTrayCardPreviewApplication(AwamStore store) => _store = store;

    public override void OnFrameworkInitializationCompleted()
    {
        if (Lifetime is SingleViewApplicationLifetime single)
            single.MainView = new TrayCardPreviewRoot(_store);
    }
}
