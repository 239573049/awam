using System;
using System.Globalization;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class HistoryPage : Component
{
    const int Buckets = 320;

    readonly State<int> _windowSeconds = new(3600);
    readonly State<HistoryMetric> _metric = new(HistoryMetric.Cpu);
    readonly State<long> _selectedMs = new(0);
    AwamStore? _store;

    static readonly (int Seconds, string Label)[] s_windows =
    [
        (60, "1 分钟"),
        (900, "15 分钟"),
        (3600, "1 小时"),
        (21600, "6 小时"),
        (86400, "24 小时"),
        (604800, "7 天"),
        (2592000, "30 天"),
    ];

    static readonly (HistoryMetric Metric, string Label)[] s_metrics =
    [
        (HistoryMetric.Cpu, "CPU"),
        (HistoryMetric.Memory, "内存"),
        (HistoryMetric.Disk, "磁盘"),
        (HistoryMetric.Net, "网络"),
        (HistoryMetric.Gpu, "GPU"),
    ];

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _store = store;
        int windowSeconds = _windowSeconds.Value;
        var metric = _metric.Value;
        long requestedSelected = _selectedMs.Value;
        bool light = store.IsLight.Value;
        var palette = light ? ChartPalette.Light : ChartPalette.Dark;

        var window = TimeSpan.FromSeconds(windowSeconds);
        var frame = store.History.Query(window, Buckets);
        bool hasData = frame.BucketCount > 0 && frame.SamplesInRange > 0 && frame.EndMs > frame.StartMs;
        long effectiveSelected = requestedSelected > 0 && hasData && requestedSelected >= frame.StartMs && requestedSelected <= frame.EndMs
            ? requestedSelected
            : frame.EndMs;
        bool isLatest = requestedSelected <= 0 || !hasData || effectiveSelected == frame.EndMs;
        double durationMs = Math.Max(1, frame.EndMs - frame.StartMs);
        float selectedRatio = hasData ? (float)Math.Clamp((effectiveSelected - frame.StartMs) / durationMs, 0.0, 1.0) : 1f;

        float[] seriesValues = hasData ? frame.For(metric) : [];
        Color color = MetricColor(metric, palette);
        float yMax = metric is HistoryMetric.Disk or HistoryMetric.Net
            ? ChartRenderer.NiceMax(frame.Max(metric), 1f)
            : 100f;
        bool percentUnit = metric is not (HistoryMetric.Disk or HistoryMetric.Net);

        float selectedValue = 0f;
        if (seriesValues.Length > 0)
        {
            int index = Math.Clamp((int)MathF.Round(selectedRatio * (seriesValues.Length - 1)), 0, seriesValues.Length - 1);
            selectedValue = float.IsFinite(seriesValues[index]) ? seriesValues[index] : 0f;
        }
        string bigValue = hasData ? selectedValue.ToString(percentUnit ? "0.0" : "0.0", CultureInfo.InvariantCulture) : "—";
        string bigUnit = hasData ? (percentUnit ? "%" : "MB/s") : "";

        var windowChips = new NodeList();
        foreach (var item in s_windows)
        {
            int seconds = item.Seconds;
            windowChips.Add(new Button
            {
                Id = "history-window-" + seconds,
                Class = (ClassValue)(seconds == windowSeconds ? "chip is-active" : "chip"),
                OnClick = _ => { _windowSeconds.Value = seconds; _selectedMs.Value = 0; },
                Children = [new Text(item.Label)],
            });
        }
        var metricChips = new NodeList();
        foreach (var item in s_metrics)
        {
            var value = item.Metric;
            metricChips.Add(new Button
            {
                Id = "history-metric-" + value.ToString().ToLowerInvariant(),
                Class = (ClassValue)(value == metric ? "chip is-active" : "chip"),
                OnClick = _ => _metric.Value = value,
                Children = [new Text(item.Label)],
            });
        }

        var toolbar = new Div
        {
            Class = (ClassValue)"history-toolbar",
            Children =
            [
                new Text("历史回溯") { Class = (ClassValue)"card-title" },
                new Div { Class = (ClassValue)"seg", Children = windowChips },
                new Div { Class = (ClassValue)"spacer" },
                new Div { Class = (ClassValue)"seg", Children = metricChips },
                Ui.IconTextButton(
                    "history-export",
                    UiIcons.Download,
                    "导出 CSV",
                    _ => BeginExport(frame, windowSeconds, metric),
                    "btn sm",
                    disabled: !hasData,
                    tooltip: "将当前时间范围与指标粒度的降采样历史导出为 CSV 文件",
                    iconSize: "12px"),
            ],
        };

        DrawingSurface chart;
        if (hasData)
        {
            chart = ChartRenderer.InteractiveChart(
                [new ChartSeries(metric.ToString(), seriesValues, color)],
                yMax, palette, strokeWidth: 2f, grid: true, smooth: true, endDots: false,
                selectedRatio: selectedRatio,
                onClick: ratio =>
                {
                    long ts = frame.StartMs + (long)Math.Round(ratio * (frame.EndMs - frame.StartMs));
                    _selectedMs.Value = ts;
                },
                className: "chart-main chart-h280");
        }
        else
        {
            chart = new DrawingSurface { Class = (ClassValue)"chart-main chart-h280" };
        }

        string metricLabel = MetricLabel(metric);
        var header = new Div
        {
            Class = (ClassValue)"perf-header",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"perf-big",
                    Children =
                    [
                        new Text(isLatest ? $"当前 {metricLabel}" : $"所选时刻 {metricLabel}") { Class = (ClassValue)"perf-big-label" },
                        new Text(bigValue) { Class = (ClassValue)"perf-big-value" },
                        string.IsNullOrEmpty(bigUnit) ? null : new Text(bigUnit) { Class = (ClassValue)"perf-big-unit" },
                    ],
                },
                new Div
                {
                    Class = (ClassValue)"perf-head-right",
                    Children =
                    [
                        new Text(hasData ? $"{windowSeconds switch { 60 => "最近 1 分钟", 900 => "最近 15 分钟", 3600 => "最近 1 小时", 21600 => "最近 6 小时", 86400 => "最近 24 小时", 604800 => "最近 7 天", _ => "最近 30 天" }}" : "暂无历史数据") { Class = (ClassValue)"perf-title" },
                        new Text(hasData ? $"{frame.SamplesInRange.ToString("N0", CultureInfo.InvariantCulture)} 个采样 · {Buckets} 个显示桶 · 单击曲线选择时刻" : "开始采样后会自动写入环形缓冲区") { Class = (ClassValue)"perf-desc" },
                    ],
                },
            ],
        };

        var axisChildren = new NodeList();
        for (int i = 0; i <= 4; i++)
        {
            long ts = hasData ? frame.StartMs + (long)(durationMs * i / 4.0) : 0;
            axisChildren.Add(new Text(hasData ? AxisLabel(ts, windowSeconds) : ""));
        }
        var axis = new Div { Class = (ClassValue)"history-axis", Children = axisChildren };

        var contextChildren = new NodeList
        {
            new Div { Class = (ClassValue)("legend-dot " + MetricDotClass(metric)) },
            new Text(isLatest ? $"最新 · {Formatting.DateTimeShort(effectiveSelected)}" : $"所选 · {Formatting.DateTimeShort(effectiveSelected)}") { Class = (ClassValue)"strong-text" },
            hasData ? new Text($"CPU {Formatting.Percent(BucketValue(frame, effectiveSelected, HistoryMetric.Cpu))} · 内存 {Formatting.Percent(BucketValue(frame, effectiveSelected, HistoryMetric.Memory))} · 磁盘 {BucketValue(frame, effectiveSelected, HistoryMetric.Disk):0.0} MB/s · 网络 {BucketValue(frame, effectiveSelected, HistoryMetric.Net):0.0} MB/s · GPU {Formatting.Percent(BucketValue(frame, effectiveSelected, HistoryMetric.Gpu))}") : null,
            new Div { Class = (ClassValue)"spacer" },
            isLatest ? null : Ui.IconTextButton("history-latest", UiIcons.Clock, "回到最新", _ => _selectedMs.Value = 0, "btn sm ghost", iconSize: "12px"),
        };
        var context = new Div { Class = (ClassValue)"history-context", Children = contextChildren };

        long oldestMs = 0, newestMs = 0;
        store.History.TryGetTimeRange(out oldestMs, out newestMs);
        string coverage = oldestMs > 0 ? $"{Formatting.DateTimeShort(oldestMs)} 至 {Formatting.DateTimeShort(newestMs)}" : "尚无样本";
        string storageHint = store.HistoryPersistenceEnabled
            ? $"真实历史每 {AwamStore.FormatInterval(store.IntervalMs.Value)} 记录一次并分批写入本机日志（{store.HistoryDirectory}），保留最近 30 天，重新打开会从磁盘恢复；最忙进程快照仅保留最近约 4.8 小时。"
            : store.Journal is not null
                ? "当前为演示数据源：合成历史仅保存在内存，不写入磁盘；切换回实时数据源会从本机历史日志恢复真实历史。"
                : "历史仅保存在本机内存，退出后清空（以 --no-history 启动或未启用持久化时）。";
        string hintText = store.History.IsEmpty
            ? "历史数据尚未产生。保持应用运行，或切换到“演示数据”立即载入 24 小时合成样本。"
            : $"环形缓冲覆盖 {coverage}（{Formatting.DurationShort(TimeSpan.FromMilliseconds(Math.Max(0, newestMs - oldestMs)))}）· {storageHint} 若查看时长超过已记录范围，左侧曲线只绘制已有部分。";
        if (!string.IsNullOrEmpty(store.HistoryPersistenceError))
            hintText += $" 上次历史日志写入失败：{store.HistoryPersistenceError}";
        var hint = new Text(hintText) { Class = (ClassValue)"history-hint" };

        var main = new Div
        {
            Class = (ClassValue)"history-main",
            Children =
            [
                header,
                new Div { Class = (ClassValue)"history-chart-wrap", Children = [chart] },
                axis,
                context,
                hint,
            ],
        };

        // Right column: busiest processes near the selected timestamp.
        var sideChildren = new NodeList
        {
            new Div
            {
                Class = (ClassValue)"side-head",
                Children =
                [
                    new Div
                    {
                        Class = (ClassValue)"spacer",
                        Style = "flex-direction: column; align-items: flex-start;",
                        Children =
                        [
                            new Text("最忙进程") { Class = (ClassValue)"side-title" },
                            new Text($"{Formatting.DateTimeShort(effectiveSelected)} 前后") { Class = (ClassValue)"side-sub" },
                        ],
                    },
                ],
            },
        };
        var sideScroll = new Div { Class = (ClassValue)"side-scroll" };
        var top = hasData ? store.History.FindNearestTopProcesses(effectiveSelected, 5500) : null;
        if (top is null)
        {
            sideScroll.Children.Add(new Div
            {
                Class = (ClassValue)"empty-inline",
                Children =
                [
                    new Text(hasData ? "该时段没有最忙进程快照" : "暂无数据") { Class = (ClassValue)"empty-title" },
                    new Text(hasData ? "最忙进程快照只保留每个采样点 CPU 最高的 5 个进程（默认约最近 4.8 小时）。更早的历史时刻仍可回看聚合指标曲线。" : "历史曲线产生后，这里会列出所选时刻最忙的进程。") { Class = (ClassValue)"empty-text" },
                ],
            });
        }
        else
        {
            sideScroll.Children.Add(new Text("按 CPU 使用率排序 · 该采样点 CPU 最高的进程") { Class = (ClassValue)"tip-line" });
            for (int i = 0; i < top.Entries.Length; i++)
            {
                var entry = top.Entries[i];
                sideScroll.Children.Add(new Div
                {
                    Class = (ClassValue)"list-row",
                    Children =
                    [
                        new Div { Class = (ClassValue)"rank", Children = [new Text((i + 1).ToString(CultureInfo.InvariantCulture))] },
                        new Div
                        {
                            Style = "flex: 1; min-width: 0; display: flex; flex-direction: column;",
                            Children =
                            [
                                new Text(entry.Name) { Class = (ClassValue)"strong-text" },
                                new Text($"PID {entry.Pid} · 内存 {entry.MemoryPercent:0.0}%") { Class = (ClassValue)"core-head" },
                            ],
                        },
                        new Text(Formatting.Percent(entry.CpuPercent)) { Class = (ClassValue)"strong-text" },
                    ],
                });
            }
            sideScroll.Children.Add(new Text($"快照时间：{Formatting.Clock(top.TimestampMs)} · 与所选时刻相差 {Math.Abs(top.TimestampMs - effectiveSelected)} 毫秒") { Class = (ClassValue)"tip-line" });
        }
        sideChildren.Add(sideScroll);
        var side = new Div { Class = (ClassValue)"history-side", Children = sideChildren };

        return new Div
        {
            Class = (ClassValue)"content-page",
            Children =
            [
                new Div
                {
                    Class = (ClassValue)"card",
                    Style = "flex: 1; min-height: 0;",
                    Children =
                    [
                        toolbar,
                        new Div { Class = (ClassValue)"history-layout", Children = [main, side] },
                    ],
                },
            ],
        };
    }

    void BeginExport(HistoryFrame frame, int windowSeconds, HistoryMetric metric) => _ = ExportCsvAsync(frame, windowSeconds, metric);

    async Task ExportCsvAsync(HistoryFrame frame, int windowSeconds, HistoryMetric metric)
    {
        if (_store is not { } store) return;
        string suggested = $"awam-history-{windowSeconds}s-{metric.ToString().ToLowerInvariant()}-{DateTime.Now:yyyyMMdd-HHmmss}.csv";
        var result = await FileExport.SaveTextAsync(
            Root?.StorageProvider,
            "导出历史 CSV",
            suggested,
            "csv",
            "CSV 文件",
            "*.csv",
            HistoryCsv.Build(frame)).ConfigureAwait(true);
        if (result.Saved) store.Notify($"已导出 {frame.BucketCount} 个时间桶的历史数据（UTC 时间戳 + 5 项指标）为 CSV。", NoticeKind.Success);
        else if (!result.Canceled) store.Notify("导出 CSV 失败：" + result.Error, NoticeKind.Error);
    }

    static string MetricLabel(HistoryMetric metric) => metric switch
    {
        HistoryMetric.Cpu => "CPU 利用率",
        HistoryMetric.Memory => "内存使用率",
        HistoryMetric.Disk => "磁盘吞吐量",
        HistoryMetric.Net => "网络吞吐量",
        _ => "GPU 利用率",
    };

    static string MetricDotClass(HistoryMetric metric) => metric switch
    {
        HistoryMetric.Cpu => "cpu",
        HistoryMetric.Memory => "memory",
        HistoryMetric.Disk => "disk",
        HistoryMetric.Net => "net",
        _ => "gpu",
    };

    static Color MetricColor(HistoryMetric metric, ChartPalette palette) => metric switch
    {
        HistoryMetric.Cpu => palette.Cpu,
        HistoryMetric.Memory => palette.Memory,
        HistoryMetric.Disk => palette.Disk,
        HistoryMetric.Net => palette.Net,
        _ => palette.Gpu,
    };

    static float BucketValue(HistoryFrame frame, long timestampMs, HistoryMetric metric)
    {
        var values = frame.For(metric);
        if (values.Length == 0 || frame.EndMs <= frame.StartMs) return 0f;
        double ratio = Math.Clamp((timestampMs - frame.StartMs) / (double)(frame.EndMs - frame.StartMs), 0.0, 1.0);
        int index = Math.Clamp((int)Math.Round(ratio * (values.Length - 1)), 0, values.Length - 1);
        return float.IsFinite(values[index]) ? values[index] : 0f;
    }

    static string AxisLabel(long timestampMs, int windowSeconds)
    {
        var t = DateTimeOffset.FromUnixTimeMilliseconds(timestampMs).ToLocalTime();
        if (windowSeconds >= 86400 * 2) return t.ToString("MM-dd", CultureInfo.InvariantCulture);
        if (windowSeconds >= 86400) return t.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
        return t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    }
}
