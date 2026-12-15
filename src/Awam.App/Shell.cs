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
        bool hasModal = _store.Pending.Value is not null;
        bool hasNotice = _store.NoticeText.Value is not null;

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
            new HeaderView(),
            new NavView(),
            new Div { Class = (AwAUI.UI.ClassValue)"main", Children = [body] },
            new FooterView(),
        };
        if (hasModal)
            rootChildren.Add(new Portal { Children = [new ModalView()] });
        if (hasNotice)
            rootChildren.Add(new Portal { Children = [new ToastView()] });

        return Provide(_store, new Div
        {
            Ref = _rootRef,
            TabIndex = 0,
            OnKeyDown = OnRootKeyDown,
            Class = (AwAUI.UI.ClassValue)(light ? "app theme-light" : "app"),
            Children = rootChildren,
        });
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

        var searchChildren = new NodeList
        {
            new Div { Class = (AwAUI.UI.ClassValue)"search-glyph" },
            new Input
            {
                Id = "global-search",
                Ref = store.SearchInputRef,
                Class = (AwAUI.UI.ClassValue)"search-input",
                Value = query,
                Placeholder = "搜索名称、PID 或路径…",
                OnInput = e =>
                {
                    store.SetQuery(e.Value);
                    if (store.Page.Peek() != AwamPage.Processes) store.Navigate(AwamPage.Processes);
                },
            },
            string.IsNullOrEmpty(query)
                ? new Div { Class = (AwAUI.UI.ClassValue)"search-kbd", Children = [new Text("Ctrl F")] }
                : Ui.Button("clear-search", "清除", _ => store.SetQuery(string.Empty), "btn sm ghost"),
        };

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"header",
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"brand",
                    Children =
                    [
                        new Div { Class = (AwAUI.UI.ClassValue)"brand-logo", Children = [new Text("A")] },
                        new Text("Awam") { Class = (AwAUI.UI.ClassValue)"brand-name" },
                        new Div { Class = (AwAUI.UI.ClassValue)"brand-tag", Children = [new Text("AwAUI")] },
                    ],
                },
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
                        Ui.Button("refresh-now", "刷新", _ => store.RefreshNow(), "btn ghost", tooltip: "立即采样一次"),
                        Ui.Button("toggle-pause", paused ? "继续" : "暂停", _ => store.SetPaused(!store.Paused.Peek()), paused ? "btn active" : "btn", tooltip: "暂停或恢复采样"),
                        Ui.Button("toggle-theme", light ? "深色" : "浅色", _ => store.ToggleTheme(), "btn ghost", tooltip: "切换深色 / 浅色主题"),
                        Ui.Button("open-settings", "设置", _ => store.Navigate(AwamPage.Settings), "btn"),
                    ],
                },
            ],
        };
    }
}

public sealed partial class NavView : Component
{
    static readonly (AwamPage Page, string Label)[] s_tabs =
    [
        (AwamPage.Processes, "进程"),
        (AwamPage.Performance, "性能"),
        (AwamPage.Services, "服务"),
        (AwamPage.Startup, "启动"),
        (AwamPage.Connections, "连接"),
        (AwamPage.History, "历史"),
        (AwamPage.Files, "文件"),
        (AwamPage.Settings, "设置"),
        (AwamPage.About, "关于"),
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
                Children = [new Text("本机监视工作台") { Class = (AwAUI.UI.ClassValue)"card-sub" }],
            },
        };
        foreach (var tab in s_tabs)
        {
            var page = tab.Page;
            children.Add(Ui.Button(
                "nav-" + page.ToString().ToLowerInvariant(),
                tab.Label,
                _ => store.Navigate(page),
                current == page ? "nav-item is-active" : "nav-item"));
        }
        children.Add(new Div { Class = (AwAUI.UI.ClassValue)"nav-spacer" });
        children.Add(new Div
        {
            Class = (AwAUI.UI.ClassValue)"nav-meta",
            Children =
            [
                new Text(paused ? "采样已暂停" : $"每 {AwamStore.FormatInterval(store.IntervalMs.Value)} 采样"),
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)(demo ? "pill warn" : "pill success"),
                    Children = [new Text(demo ? "演示数据" : "实时数据")],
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

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        bool light = store.IsLight.Value;
        var palette = light ? ChartPalette.Light : ChartPalette.Dark;
        var frame = store.History.Query(TimeSpan.FromSeconds(60), SparkBuckets);
        var hardware = store.Hardware;
        bool empty = snap.IsEmpty;

        Node cpu = Card("cpu", "CPU", 1, store,
            empty ? "—" : Formatting.StatPercent(snap.CpuPercent), empty ? "" : "%",
            empty ? "等待第一个采样…" : $"{snap.CpuPerCore.Length} 线程 · {snap.CpuFrequencyMHz / 1000.0:0.00} GHz 基准",
            frame.Cpu, 100f, "100%", palette.Cpu, palette, empty);

        Node memory = Card("memory", "内存", 2, store,
            empty ? "—" : Formatting.StatBytes(snap.MemoryUsedBytes).Value, empty ? "" : Formatting.StatBytes(snap.MemoryUsedBytes).Unit,
            empty ? "—" : $"共 {Formatting.Bytes(snap.MemoryTotalBytes)} · 已用 {snap.MemoryPercent:0.0}%",
            frame.Memory, 100f, "100%", palette.Memory, palette, empty);

        Node disk = Card("disk", "磁盘", 3, store,
            empty ? "—" : Formatting.StatRate(snap.DiskTotalBytesPerSec).Value, empty ? "" : Formatting.StatRate(snap.DiskTotalBytesPerSec).Unit,
            empty ? "—" : Formatting.RatePair("读", snap.DiskReadBytesPerSec, "写", snap.DiskWriteBytesPerSec),
            frame.Disk, ChartRenderer.NiceMax(frame.Max(HistoryMetric.Disk), 1f), $"{ChartRenderer.NiceMax(frame.Max(HistoryMetric.Disk), 1f):0.#} MB/s", palette.Disk, palette, empty);

        Node network = Card("net", "网络", 4, store,
            empty ? "—" : Formatting.StatRate(snap.NetTotalBytesPerSec).Value, empty ? "" : Formatting.StatRate(snap.NetTotalBytesPerSec).Unit,
            empty ? "—" : Formatting.RatePair("收", snap.NetRecvBytesPerSec, "发", snap.NetSendBytesPerSec),
            frame.Net, ChartRenderer.NiceMax(frame.Max(HistoryMetric.Net), 1f), $"{ChartRenderer.NiceMax(frame.Max(HistoryMetric.Net), 1f):0.#} MB/s", palette.Net, palette, empty);

        Node gpu = Card("gpu", "GPU", 5, store,
            empty || !snap.GpuAvailable ? "—" : Formatting.StatPercent(snap.GpuPercent), empty || !snap.GpuAvailable ? "" : "%",
            empty ? "—" : !snap.GpuAvailable ? "未检测到 GPU 性能计数器" : $"专用显存 {Formatting.Bytes(snap.GpuDedicatedBytes)}",
            snap.GpuAvailable ? frame.Gpu : [], 100f, "100%", palette.Gpu, palette, empty || !snap.GpuAvailable);

        _ = hardware;
        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"overview",
            Children = [cpu, memory, disk, network, gpu],
        };
    }

    static Node Card(string kind, string label, int device, AwamStore store, string value, string unit, string sub, float[] series, float yMax, string scale, AwAUI.Color color, ChartPalette palette, bool empty)
    {
        var chart = new DrawingSurface
        {
            Class = (AwAUI.UI.ClassValue)"sparkline",
            Draw = ctx => ChartRenderer.DrawSparkline(
                ctx.DrawingContext,
                ctx.ContentBox,
                empty ? [] : series,
                color,
                yMax,
                palette.Grid,
                palette.GridStrong),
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
            new Text("Awam v0.3.0 · MIT · AwAUI 0.2.16") { Class = (AwAUI.UI.ClassValue)"footer-strong" },
            new Text($"·  {snap.TotalProcesses} 个进程"),
            new Text($"·  {Formatting.Count(snap.TotalThreads)} 线程"),
            new Text($"·  {Formatting.Count(snap.TotalHandles)} 句柄"),
            new Text($"·  采样 {duration}"),
            new Text($"·  历史 {Formatting.Count(store.History.Count)} 点"),
            new Div { Class = (AwAUI.UI.ClassValue)"spacer" },
            new Div { Class = (AwAUI.UI.ClassValue)(paused ? "footer-dot paused" : "footer-dot") },
            new Text(paused ? "已暂停" : demo ? "演示采样中" : "实时采样中"),
            new ButtonNode
            {
                Class = (AwAUI.UI.ClassValue)"pill",
                OnClick = _ => store.Navigate(AwamPage.Settings),
                Children = [new Text($"每 {AwamStore.FormatInterval(store.IntervalMs.Value)} 刷新")],
            },
            new ButtonNode
            {
                Class = (AwAUI.UI.ClassValue)"pill",
                OnClick = _ => store.SetPaused(!store.Paused.Peek()),
                Children = [new Text(paused ? "恢复采样" : "暂停采样")],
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

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"overlay-backdrop",
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"modal",
                    Children =
                    [
                        new Text(pending.Title) { Class = (AwAUI.UI.ClassValue)"modal-title" },
                        new Text(pending.Message) { Class = (AwAUI.UI.ClassValue)"modal-message" },
                        new Div
                        {
                            Class = (AwAUI.UI.ClassValue)"modal-actions",
                            Children =
                            [
                                Ui.Button("modal-cancel", "取消", _ => store.DismissPending(), "btn"),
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
        return new Div
        {
            Class = (AwAUI.UI.ClassValue)kindClass,
            Children =
            [
                new Div { Class = (AwAUI.UI.ClassValue)"toast-mark" },
                new Text(text) { Class = (AwAUI.UI.ClassValue)"toast-text" },
            ],
        };
    }
}
