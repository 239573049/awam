using System;
using Awam.Core;
using AwAUI.UI;
using AwAUI.Platform;
using ButtonNode = AwAUI.UI.Button;

namespace Awam.App;

/// <summary>Root component. Reads only structural state (page, theme, overlays) so 1 Hz monitoring never rebuilds the whole shell.</summary>
public sealed partial class AwamApp : Component
{
    readonly AwamStore _store;
    readonly bool _autoStart;
    readonly Ref<Element> _rootRef = new();

    public AwamApp() : this(AwamStore.CreateDefault(false), autoStart: true)
    {
    }

    public AwamApp(AwamStore store, bool autoStart = true)
    {
        _store = store;
        _autoStart = autoStart;
    }

    public AwamStore Store => _store;

    protected override string? GlobalStyleSheet => AppStyles.Css;

    protected override void OnMount()
    {
        if (_autoStart) _store.Start();
        // Focus the root container once so keyboard shortcuts work immediately (events still bubble from child controls).
        _rootRef.Current?.Focus();
    }

    protected override void OnUnmount()
    {
        _store.Dispose();
    }

    void OnRootKeyDown(KeyEvent e)
    {
        if (_store.HandleShortcut(e)) e.PreventDefault();
    }

    protected override Node Build()
    {
        var page = _store.Page.Value;
        bool light = _store.IsLight.Value;
        bool animate = !_store.ReduceMotion.Value && AwA.Arc.ArcThemeManager.MotionLevel == AwA.Arc.ArcMotionLevel.Full;
        bool hasModal = _store.Pending.Value is not null;
        bool hasNotice = _store.NoticeText.Value is not null;
        bool hasContextMenu = _store.ContextMenu.Value is not null;
        bool hasUpdateDialog = _store.UpdateDialogOpen.Value;

        Node body = page switch
        {
            AwamPage.Processes => new Div
            {
                Class = (AwAUI.UI.ClassValue)"content-page",
                Children = [new OverviewStrip(), new ProcessPage()],
            },
            AwamPage.Performance => new PerformancePage(),
            AwamPage.Services => new ServicesPage(),
            AwamPage.Startup => new StartupPage(),
            AwamPage.Connections => new ConnectionsPage(),
            AwamPage.History => new HistoryPage(),
            AwamPage.Files => new FilesPage(),
            AwamPage.Settings => new SettingsPage(),
            _ => new AboutPage(),
        };

        var rootChildren = new NodeList
        {
            new TitleBarView(),
            new HeaderView(),
            new NavView(),
            new Div { Key = page.ToString(), Class = (ClassValue)(animate ? "main page-enter" : "main"), Children = [body] },
            new FooterView(),
            ResizeEdge(_store, "re-n", WindowResizeEdge.North),
            ResizeEdge(_store, "re-s", WindowResizeEdge.South),
            ResizeEdge(_store, "re-w", WindowResizeEdge.West),
            ResizeEdge(_store, "re-e", WindowResizeEdge.East),
            ResizeEdge(_store, "re-nw", WindowResizeEdge.NorthWest),
            ResizeEdge(_store, "re-ne", WindowResizeEdge.NorthEast),
            ResizeEdge(_store, "re-sw", WindowResizeEdge.SouthWest),
            ResizeEdge(_store, "re-se", WindowResizeEdge.SouthEast),
        };
        if (hasContextMenu)
            rootChildren.Add(new Portal { Children = [new ContextMenuOverlay()] });
        if (hasUpdateDialog)
            rootChildren.Add(new Portal { Children = [new UpdateDialogView()] });
        if (hasModal)
            rootChildren.Add(new Portal { Children = [new ModalView()] });
        if (hasNotice)
            rootChildren.Add(new Portal { Children = [new ToastView()] });

        return Provide(_store, new Div
        {
            Ref = _rootRef,
            TabIndex = 0,
            OnKeyDown = OnRootKeyDown,
            OnPointerMove = e =>
            {
                _store.UpdateHeaderDrag(e.Position.X);
                _store.UpdateColumnResize(e.Position.X);
                _store.UpdateDataTableDrag(e.Position.X);
            },
            OnPointerUp = _ =>
            {
                _store.EndHeaderDrag();
                _store.EndColumnResize();
                _store.EndDataTableInteractions();
            },
            Class = (AwAUI.UI.ClassValue)((light ? "app theme-light" : "app") + (animate ? " motion" : "")),
            Children = rootChildren,
        });
    }

    static Div ResizeEdge(AwamStore store, string cls, WindowResizeEdge edge) => new()
    {
        Class = (AwAUI.UI.ClassValue)("resize-edge " + cls),
        OnPointerDown = e =>
        {
            if (e.Button == PointerButtons.Left) store.HostWindow?.BeginDragResize(edge);
        },
    };
}

/// <summary>Frameless title bar: brand, drag region, and caption buttons (minimize / maximize / close).</summary>
public sealed partial class TitleBarView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var window = store.HostWindow;
        bool maximized = store.IsMaximized.Value;
        bool topmost = store.IsTopmost.Value;
        bool demo = store.IsDemo.Value;

        var drag = new Div
        {
            Id = "title-drag",
            Class = (AwAUI.UI.ClassValue)"title-drag",
            OnPointerDown = e =>
            {
                if (e.Button == PointerButtons.Left) window?.BeginDragMove();
            },
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"title-logo",
                    Children = [new Image { Source = AppIcon.Source, Width = 22, Height = 22, Alt = "Awam" }],
                },
                new Text("Awam") { Class = (AwAUI.UI.ClassValue)"title-name" },
                new Text("Awa Task Manager") { Class = (AwAUI.UI.ClassValue)"title-tagline" },
                new Div { Class = (AwAUI.UI.ClassValue)"spacer" },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)(demo ? "title-chip warn" : "title-chip"),
                    Children = [new Text(demo ? Loc.T("演示数据源") : Loc.T("实时系统监视"))],
                },
            ],
        };

        var controls = new Div
        {
            Class = (AwAUI.UI.ClassValue)"title-controls",
            Children =
            [
                Ui.IconButton("title-pin", UiIcons.Pin, topmost ? Loc.T("取消窗口置顶") : Loc.T("窗口置顶"), _ => store.ToggleTopmost(),
                    topmost ? "title-btn active" : "title-btn", size: "13px"),
                Ui.IconButton("title-minimize", UiIcons.Minus, Loc.T("最小化"), _ => window?.Minimize(), "title-btn", size: "14px"),
                Ui.IconButton("title-maximize", maximized ? UiIcons.Restore : UiIcons.Maximize, maximized ? Loc.T("还原") : Loc.T("最大化"),
                    _ => window?.ToggleMaximize(), "title-btn", size: "13px"),
                Ui.IconButton("title-close", UiIcons.Close, Loc.T("关闭"), _ => window?.Close(), "title-btn close", size: "15px"),
            ],
        };
        return new Div { Id = "titlebar", Class = (AwAUI.UI.ClassValue)"titlebar", Children = [drag, controls] };
    }
}

public sealed partial class HeaderView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        string query = store.Query.Value;
        bool paused = store.Paused.Value;
        bool light = store.IsLight.Value;
        var availableUpdate = store.AvailableUpdate.Value;
        string languageShort = Loc.Current switch
        {
            AppLanguage.English => "EN",
            AppLanguage.Korean => "한국어",
            _ => "中文",
        };

        var searchChildren = new NodeList
        {
            new Icon(UiIcons.Search) { Size = "14px", Class = (AwAUI.UI.ClassValue)"search-icon" },
            new Input
            {
                Id = "global-search",
                Ref = store.SearchInputRef,
                Class = (AwAUI.UI.ClassValue)"search-input",
                Value = query,
                Placeholder = Loc.T("搜索名称、PID 或路径…"),
                OnInput = e =>
                {
                    store.SetQuery(e.Value);
                    if (store.Page.Peek() != AwamPage.Processes) store.Navigate(AwamPage.Processes);
                },
            },
            string.IsNullOrEmpty(query)
                ? new Div { Class = (AwAUI.UI.ClassValue)"search-kbd", Children = [new Text("Ctrl F")] }
                : Ui.IconButton("clear-search", UiIcons.Close, Loc.T("清除搜索"), _ => store.SetQuery(string.Empty), "btn sm ghost icon-btn", size: "12px"),
        };

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"header",
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"search-wrap",
                    Children = searchChildren,
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"header-actions",
                    Children =
                    [
                        Ui.IconTextButton("lang-switch", UiIcons.Globe, languageShort, _ => store.CycleLanguage(), "btn ghost lang-btn",
                            tooltip: Loc.F("切换界面语言（当前：{0}）", Localizer.LanguageName(Loc.Current)), iconSize: "13px"),
                        Ui.IconButton("open-repo", UiIcons.Github, Loc.T("打开 GitHub 仓库"), async _ => await OpenRepositoryAsync(), "btn ghost icon-btn"),
                        Ui.IconButton("open-updates", UiIcons.Download,
                            availableUpdate is null ? Loc.F("检查更新（当前 v{0}）", AwamStore.AppVersion) : Loc.F("有可用更新 {0}", availableUpdate.Tag),
                            _ => store.OpenUpdateDialog(), availableUpdate is null ? "btn ghost icon-btn" : "btn icon-btn update-available"),
                        Ui.IconButton("refresh-now", UiIcons.Refresh, Loc.T("立即采样 (F5)"), _ => store.RefreshNow(), "btn ghost icon-btn"),
                        Ui.IconButton("toggle-pause", paused ? UiIcons.Play : UiIcons.Pause, paused ? Loc.T("继续采样 (Ctrl+P)") : Loc.T("暂停采样 (Ctrl+P)"),
                            _ => store.SetPaused(!store.Paused.Peek()), paused ? "btn active icon-btn" : "btn icon-btn", size: "13px"),
                        Ui.IconButton("toggle-theme", light ? UiIcons.Moon : UiIcons.Sun, light ? Loc.T("切换到深色主题 (Ctrl+L)") : Loc.T("切换到浅色主题 (Ctrl+L)"),
                            _ => store.ToggleTheme(), "btn ghost icon-btn"),
                        Ui.IconButton("open-settings", UiIcons.Settings, Loc.T("设置"), _ => store.Navigate(AwamPage.Settings), "btn icon-btn"),
                    ],
                },
            ],
        };
    }

    async System.Threading.Tasks.Task OpenRepositoryAsync()
    {
        try
        {
            var launcher = Root?.Launcher;
            if (launcher is not null) await launcher.LaunchUriAsync(new Uri(UpdateService.RepoUrl)).ConfigureAwait(true);
        }
        catch
        {
            // Optional external link.
        }
    }
}

public sealed partial class NavView : Component
{
    static readonly (AwamPage Page, string Label, AwAUI.Svg.SvgDocument Icon)[] s_tabs =
    [
        (AwamPage.Processes, "进程", UiIcons.Layout),
        (AwamPage.Performance, "性能", UiIcons.Activity),
        (AwamPage.Services, "服务", UiIcons.Server),
        (AwamPage.Startup, "启动", UiIcons.Power),
        (AwamPage.Connections, "连接", UiIcons.Network),
        (AwamPage.History, "历史", UiIcons.Clock),
        (AwamPage.Files, "文件", UiIcons.Folder),
        (AwamPage.Settings, "设置", UiIcons.Settings),
        (AwamPage.About, "关于", UiIcons.Info),
    ];

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var current = store.Page.Value;
        bool demo = store.IsDemo.Value;
        bool paused = store.Paused.Value;

        var children = new NodeList
        {
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"brand",
                Children = [new Text(Loc.T("本机监视工作台")) { Class = (AwAUI.UI.ClassValue)"card-sub" }],
            },
        };
        foreach (var tab in s_tabs)
        {
            var page = tab.Page;
            children.Add(Ui.IconTextButton(
                "nav-" + page.ToString().ToLowerInvariant(),
                tab.Icon,
                Loc.T(tab.Label),
                _ => store.Navigate(page),
                current == page ? "nav-item is-active" : "nav-item",
                iconSize: "14px"));
        }
        children.Add(new Div { Class = (AwAUI.UI.ClassValue)"nav-spacer" });
        children.Add(new Div
        {
            Class = (AwAUI.UI.ClassValue)"nav-meta",
            Children =
            [
                new Text(paused ? Loc.T("采样已暂停") : Loc.F("每 {0} 采样", AwamStore.FormatInterval(store.IntervalMs.Value))),
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)(demo ? "pill warn" : "pill success"),
                    Children = [new Text(demo ? Loc.T("演示数据") : Loc.T("实时数据"))],
                },
            ],
        });

        return new Div { Class = (AwAUI.UI.ClassValue)"nav", Children = children };
    }
}

/// <summary>Five overview cards with hand-drawn sparklines. Rebuilds at the sampling cadence (1 Hz by default), never per frame.</summary>
public sealed partial class OverviewStrip : Component
{
    const int SparkBuckets = 52;
    ChartMotionTicker? _ticker;

    protected override void OnUnmount()
    {
        _ticker?.Dispose();
        _ticker = null;
        base.OnUnmount();
    }

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        bool light = store.IsLight.Value;
        var palette = light ? ChartPalette.Light : ChartPalette.Dark;
        var frame = store.History.Query(TimeSpan.FromSeconds(60), SparkBuckets);
        var hardware = store.Hardware;
        bool empty = snap.IsEmpty;
        var ticker = _ticker ??= new ChartMotionTicker(() => store.IsWindowVisibleForAnimation);
        ticker.Active = !empty && !store.Paused.Peek();
        ticker.Begin(Root);
        var scroll = new ChartScroll(frame.EndMs, 60_000, store.IntervalMs.Peek(), ticker.Active);

        Node cpu = Card("cpu", "CPU", 1, store,
            empty ? "—" : Formatting.StatPercent(snap.CpuPercent), empty ? "" : "%",
            empty ? Loc.T("等待第一个采样…") : snap.CpuFrequencyMHz <= 0 ? hardware.CpuName : Loc.F("{0} 线程 · {1:0.00} GHz 基准", snap.CpuPerCore.Length, snap.CpuFrequencyMHz / 1000.0),
            frame.Cpu, 100f, "100%", palette.Cpu, palette, empty, ticker, scroll);

        Node memory = Card("memory", Loc.T("内存"), 2, store,
            empty ? "—" : Formatting.StatBytes(snap.MemoryUsedBytes).Value, empty ? "" : Formatting.StatBytes(snap.MemoryUsedBytes).Unit,
            empty ? "—" : Loc.F("共 {0} · 已用 {1:0.0}%", Formatting.Bytes(snap.MemoryTotalBytes), snap.MemoryPercent),
            frame.Memory, 100f, "100%", palette.Memory, palette, empty, ticker, scroll);

        Node disk = Card("disk", Loc.T("磁盘"), 3, store,
            empty ? "—" : Formatting.StatRate(snap.DiskTotalBytesPerSec).Value, empty ? "" : Formatting.StatRate(snap.DiskTotalBytesPerSec).Unit,
            empty ? "—" : Formatting.RatePair(Loc.T("读"), snap.DiskReadBytesPerSec, Loc.T("写"), snap.DiskWriteBytesPerSec),
            frame.Disk, ChartRenderer.NiceMax(frame.Max(HistoryMetric.Disk), 1f), $"{ChartRenderer.NiceMax(frame.Max(HistoryMetric.Disk), 1f):0.#} MB/s", palette.Disk, palette, empty, ticker, scroll);

        Node network = Card("net", Loc.T("网络"), 4, store,
            empty ? "—" : Formatting.StatRate(snap.NetTotalBytesPerSec).Value, empty ? "" : Formatting.StatRate(snap.NetTotalBytesPerSec).Unit,
            empty ? "—" : Formatting.RatePair(Loc.T("收"), snap.NetRecvBytesPerSec, Loc.T("发"), snap.NetSendBytesPerSec),
            frame.Net, ChartRenderer.NiceMax(frame.Max(HistoryMetric.Net), 1f), $"{ChartRenderer.NiceMax(frame.Max(HistoryMetric.Net), 1f):0.#} MB/s", palette.Net, palette, empty, ticker, scroll);

        Node gpu = Card("gpu", "GPU", 5, store,
            empty || !snap.GpuAvailable ? "—" : Formatting.StatPercent(snap.GpuPercent), empty || !snap.GpuAvailable ? "" : "%",
            empty ? "—" : !snap.GpuAvailable ? Loc.T("未检测到 GPU 性能计数器") : Loc.F("专用显存 {0}", Formatting.Bytes(snap.GpuDedicatedBytes)),
            snap.GpuAvailable ? frame.Gpu : [], 100f, "100%", palette.Gpu, palette, empty || !snap.GpuAvailable, ticker, scroll);

        _ = hardware;
        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"overview",
            Children = [cpu, memory, disk, network, gpu],
        };
    }

    static Node Card(string kind, string label, int device, AwamStore store, string value, string unit, string sub, float[] series, float yMax, string scale, AwAUI.Color color, ChartPalette palette, bool empty, ChartMotionTicker ticker, ChartScroll scroll)
    {
        var chart = new DrawingSurface
        {
            Class = (AwAUI.UI.ClassValue)"sparkline",
            Ref = ticker.Track(),
            Draw = ctx => ChartRenderer.DrawSparkline(
                ctx.DrawingContext,
                ctx.ContentBox,
                empty ? [] : series,
                color,
                yMax,
                palette.Grid,
                palette.GridStrong,
                scroll.Fraction()),
        };

        var card = new Div
        {
            Class = (AwAUI.UI.ClassValue)"stat-card clickable",
            OnClick = _ =>
            {
                store.PerformanceDevice.Value = device;
                store.Navigate(AwamPage.Performance);
            },
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"stat-left",
                    Children =
                    [
                        new Div
                        {
                            Class = (AwAUI.UI.ClassValue)"stat-head",
                            Children =
                            [
                                new Div { Class = (AwAUI.UI.ClassValue)("dot " + kind) },
                                new Text(label),
                            ],
                        },
                        new Div
                        {
                            Class = (AwAUI.UI.ClassValue)"stat-value-row",
                            Children =
                            [
                                new Text(value) { Class = (AwAUI.UI.ClassValue)"stat-value" },
                                string.IsNullOrEmpty(unit) ? null : new Text(unit) { Class = (AwAUI.UI.ClassValue)"stat-unit" },
                            ],
                        },
                        new Text(sub) { Class = (AwAUI.UI.ClassValue)"stat-sub" },
                    ],
                },
                new Div { Class = (AwAUI.UI.ClassValue)"stat-chart", Children = [chart] },
                new Text(scale) { Class = (AwAUI.UI.ClassValue)"stat-scale" },
            ],
        };
        card.Attributes["data-stat"] = kind;
        return card;
    }
}

public sealed partial class FooterView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        bool paused = store.Paused.Value;
        bool demo = store.IsDemo.Value;
        string duration = snap.IsEmpty ? "—" : $"{snap.SampleDurationMs:0.0} ms";
        var children = new NodeList
        {
            new Text("Awam v" + AwamStore.AppVersion + " · MIT · AwAUI 0.2.19 · Arc") { Class = (AwAUI.UI.ClassValue)"footer-strong" },
            new Text(Loc.F("·  {0} 个进程", snap.TotalProcesses)),
            new Text(Loc.F("·  {0} 线程", Formatting.Count(snap.TotalThreads))),
            new Text(Loc.F("·  {0} 句柄", Formatting.Count(snap.TotalHandles))),
            new Text(Loc.F("·  采样 {0}", duration)),
            new Text(Loc.F("·  历史 {0} 点", Formatting.Count(store.History.Count))),
            new Div { Class = (AwAUI.UI.ClassValue)"spacer" },
            new Div { Class = (AwAUI.UI.ClassValue)(paused ? "footer-dot paused" : "footer-dot") },
            new Text(paused ? Loc.T("已暂停") : demo ? Loc.T("演示采样中") : Loc.T("实时采样中")),
            new ButtonNode
            {
                Class = (AwAUI.UI.ClassValue)"pill",
                OnClick = _ => store.Navigate(AwamPage.Settings),
                Children = [new Text(Loc.F("每 {0} 刷新", AwamStore.FormatInterval(store.IntervalMs.Value)))],
            },
            new ButtonNode
            {
                Class = (AwAUI.UI.ClassValue)"pill",
                OnClick = _ => store.SetPaused(!store.Paused.Peek()),
                Children = [new Text(paused ? Loc.T("恢复采样") : Loc.T("暂停采样"))],
            },
        };
        return new Div { Class = (AwAUI.UI.ClassValue)"footer", Children = children };
    }
}

public sealed partial class ModalView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var pending = store.Pending.Value;
        if (pending is null) return new Div();
        bool light = store.IsLight.Value;

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)(light ? "overlay-backdrop app-scope theme-light" : "overlay-backdrop app-scope"),
            Children =
            [
                new Div
                {
                    Class = (ClassValue)ArcDesign.Enter("modal"),
                    Children =
                    [
                        new Text(pending.Title) { Class = (AwAUI.UI.ClassValue)"modal-title" },
                        new Text(pending.Message) { Class = (AwAUI.UI.ClassValue)"modal-message" },
                        new Div
                        {
                            Class = (AwAUI.UI.ClassValue)"modal-actions",
                            Children =
                            [
                                Ui.Button("modal-cancel", Loc.T("取消"), _ => store.DismissPending(), "btn"),
                                Ui.Button("modal-confirm", pending.ConfirmLabel, _ => store.ConfirmPending(), pending.Destructive ? "btn danger-solid" : "btn primary"),
                            ],
                        },
                    ],
                },
            ],
        };
    }
}

public sealed partial class ToastView : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        string text = store.NoticeText.Value ?? string.Empty;
        var kind = store.NoticeKindState.Value;
        string kindClass = kind switch
        {
            NoticeKind.Success => "toast success",
            NoticeKind.Error => "toast error",
            _ => "toast info",
        };
        bool light = store.IsLight.Value;
        return new Div
        {
            Class = (ClassValue)ArcDesign.Enter(light ? kindClass + " app-scope theme-light" : kindClass + " app-scope"),
            Children =
            [
                new Div { Class = (AwAUI.UI.ClassValue)"toast-mark" },
                new Text(text) { Class = (AwAUI.UI.ClassValue)"toast-text" },
            ],
        };
    }
}
