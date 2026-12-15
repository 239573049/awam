using System;
using System.Collections.Generic;
using Awam.Core;
using AwAUI.UI;
using ButtonNode = AwAUI.UI.Button;

namespace Awam.App;

public sealed partial class ProcessPage : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        var mode = store.ViewMode.Value;
        string query = store.Query.Value;
        var column = store.SortColumn.Value;
        bool descending = store.SortDescending.Value;
        int selectedPid = store.SelectedPid.Value;
        _ = store.LayoutVersion.Value; // group expand/collapse changes re-render the row list

        var rows = ProcessViewLogic.BuildRows(snap, mode, query, column, descending, store.IsCollapsed);
        ProcessInfo? selected = selectedPid != 0 ? snap.FindProcess(selectedPid) : null;

        string modeHint = mode switch
        {
            ProcessViewMode.Applications => "按应用聚合 · 子进程跟随应用显示",
            ProcessViewMode.Tree => "进程树 · 缩进表示父子关系",
            _ => "列表视图 · 全部进程平铺",
        };
        if (!string.IsNullOrWhiteSpace(query)) modeHint += $" · 筛选「{query.Trim()}」";

        var toolbarChildren = new NodeList
        {
            new Text($"{snap.TotalProcesses} 个进程") { Class = (AwAUI.UI.ClassValue)"card-title" },
            new Text(modeHint) { Class = (AwAUI.UI.ClassValue)"card-sub" },
            new Div { Class = (AwAUI.UI.ClassValue)"spacer" },
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"seg",
                Children =
                [
                    ViewModeButton(store, ProcessViewMode.Applications, "应用", mode),
                    ViewModeButton(store, ProcessViewMode.Tree, "树", mode),
                    ViewModeButton(store, ProcessViewMode.List, "列表", mode),
                ],
            },
            Ui.Button(
                "kill-selected",
                "结束任务",
                _ => { if (selected is { } p) store.RequestKill(p, false); },
                "btn danger",
                disabled: selected is null,
                tooltip: "结束当前选中的进程"),
        };

        Node tableBody;
        if (snap.IsEmpty)
        {
            tableBody = new Div
            {
                Class = (AwAUI.UI.ClassValue)"empty-inline",
                Children =
                [
                    new Text("正在采集系统数据…") { Class = (AwAUI.UI.ClassValue)"empty-title" },
                    new Text("原生 Windows 采样器正在读取进程、CPU、内存、磁盘、网络与 GPU 计数器。") { Class = (AwAUI.UI.ClassValue)"empty-text" },
                ],
            };
        }
        else if (rows.Count == 0)
        {
            tableBody = new Div
            {
                Class = (AwAUI.UI.ClassValue)"empty-inline",
                Children =
                [
                    new Text("没有匹配的进程") { Class = (AwAUI.UI.ClassValue)"empty-title" },
                    new Text($"没有名称或 PID 包含「{query.Trim()}」的进程。清除搜索条件即可查看全部进程。") { Class = (AwAUI.UI.ClassValue)"empty-text" },
                    Ui.Button("clear-search-empty", "清除筛选", _ => store.SetQuery(string.Empty), "btn"),
                ],
            };
        }
        else
        {
            var list = new Div { Class = (AwAUI.UI.ClassValue)"tbody" };
            list.Attributes["data-row-count"] = rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 0; i < rows.Count; i++)
                list.Children.Add(BuildRow(store, rows[i], column, selectedPid, snap.MemoryTotalBytes));
            tableBody = list;
        }

        var tableCard = new Div
        {
            Class = (AwAUI.UI.ClassValue)"card table-card",
            Children =
            [
                new Div { Class = (AwAUI.UI.ClassValue)"card-toolbar", Children = toolbarChildren },
                BuildHeader(store, column, descending),
                tableBody,
            ],
        };

        Node side = selected is not null ? new ProcessDetailPanel() : new HardwarePanel();
        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"page",
            Children = [tableCard, side],
        };
    }

    static ButtonNode ViewModeButton(AwamStore store, ProcessViewMode value, string label, ProcessViewMode current) =>
        new()
        {
            Id = "view-" + value.ToString().ToLowerInvariant(),
            Class = (AwAUI.UI.ClassValue)(current == value ? "seg-btn is-active" : "seg-btn"),
            OnClick = _ => store.SetViewMode(value),
            Children = [new Text(label)],
        };

    static Div BuildHeader(AwamStore store, ProcessSortColumn current, bool descending)
    {
        var col = current;
        ButtonNode Head(string label, ProcessSortColumn column, string id, bool isName = false)
        {
            bool active = col == column;
            string cls = (isName ? "th name" : "th") + (active ? " is-active" : "");
            var children = new NodeList { new Text(label) };
            if (active)
                children.Add(new Text(descending ? "▼" : "▲") { Class = (AwAUI.UI.ClassValue)"th-arrow" });
            return new ButtonNode
            {
                Id = id,
                Class = (AwAUI.UI.ClassValue)cls,
                OnClick = _ => store.SetSort(column),
                Children = children,
            };
        }

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"thead",
            Children =
            [
                Head("名称", ProcessSortColumn.Name, "sort-name", isName: true),
                Head("PID", ProcessSortColumn.Pid, "sort-pid"),
                Head("CPU", ProcessSortColumn.Cpu, "sort-cpu"),
                Head("内存", ProcessSortColumn.Memory, "sort-memory"),
                Head("磁盘读取", ProcessSortColumn.DiskRead, "sort-read"),
                Head("磁盘写入", ProcessSortColumn.DiskWrite, "sort-write"),
                Head("GPU", ProcessSortColumn.Gpu, "sort-gpu"),
                Head("线程", ProcessSortColumn.Threads, "sort-threads"),
                Head("优先级", ProcessSortColumn.Priority, "sort-priority"),
            ],
        };
    }

    static Node BuildRow(AwamStore store, ProcessRow row, ProcessSortColumn sortColumn, int selectedPid, long totalMemory)
    {
        if (row.IsGroup)
        {
            var group = new Div
            {
                Key = row.Key,
                Class = (AwAUI.UI.ClassValue)"trow group",
                OnClick = _ => store.ToggleGroup(row.Key),
                Children =
                [
                    new Div
                    {
                        Class = (AwAUI.UI.ClassValue)"tcell name",
                        Children =
                        [
                            new Div
                            {
                                Class = (AwAUI.UI.ClassValue)"group-title",
                                Children =
                                [
                                    new Text(row.Collapsed ? "▸" : "▾") { Class = (AwAUI.UI.ClassValue)"chev" },
                                    new Text(row.Title),
                                    new Div { Class = (AwAUI.UI.ClassValue)"group-count", Children = [new Text(row.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))] },
                                ],
                            },
                        ],
                    },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num" },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Percent(row.CpuPercent))] },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Bytes(row.MemoryBytes))] },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Rate(row.DiskRead))] },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Rate(row.DiskWrite))] },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Percent(row.GpuPercent))] },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num" },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num" },
                ],
            };
            group.Attributes["data-group"] = row.Key;
            group.Attributes["data-collapsed"] = row.Collapsed ? "true" : "false";
            return group;
        }

        var p = row.Process;
        string indent = row.Depth switch { 1 => " pindent-1", 2 => " pindent-2", >= 3 => " pindent-3", _ => "" };
        bool selected = p.Pid == selectedPid;
        double memPercent = row.MemoryPercent;

        var div = new Div
        {
            Key = row.Key,
            Class = (AwAUI.UI.ClassValue)(selected ? "trow is-selected" : "trow"),
            OnClick = _ => store.SelectProcess(p.Pid),
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"tcell name",
                    Children =
                    [
                        new Div { Class = (AwAUI.UI.ClassValue)"chev" },
                        new Div
                        {
                            Class = (AwAUI.UI.ClassValue)("pname-wrap" + indent),
                            Children =
                            [
                                new Div
                                {
                                    Class = (AwAUI.UI.ClassValue)Ui.BadgeClass(p.Meta.BadgeIndex),
                                    Children = [new Text(p.Meta.Initial)],
                                },
                                new Div
                                {
                                    Class = (AwAUI.UI.ClassValue)"pnames",
                                    Children =
                                    [
                                        new Text(p.FriendlyName) { Class = (AwAUI.UI.ClassValue)"pfriendly" },
                                        new Text(Formatting.ExeLabel(p.Meta.ExeName)) { Class = (AwAUI.UI.ClassValue)"pexename" },
                                    ],
                                },
                            ],
                        },
                    ],
                },
                new Div { Class = (AwAUI.UI.ClassValue)"tcell num mono", Children = [new Text(p.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture))] },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(p.CpuPercent, 16.0)),
                    Children = [new Text(Formatting.Percent(p.CpuPercent))],
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.MemoryHeat(memPercent)),
                    Children = [new Text(Formatting.Bytes(p.WorkingSetBytes))],
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(p.DiskReadBytesPerSec / 1048576.0, 8.0)),
                    Children = [new Text(Formatting.Rate(p.DiskReadBytesPerSec))],
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(p.DiskWriteBytesPerSec / 1048576.0, 8.0)),
                    Children = [new Text(Formatting.Rate(p.DiskWriteBytesPerSec))],
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(p.GpuPercent, 12.0)),
                    Children = [new Text(Formatting.Percent(p.GpuPercent))],
                },
                new Div { Class = (AwAUI.UI.ClassValue)"tcell num mono", Children = [new Text(p.Threads.ToString(System.Globalization.CultureInfo.InvariantCulture))] },
                new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Priority(p.PriorityClass))] },
            ],
        };
        div.Attributes["data-process-id"] = p.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture);
        div.Attributes["data-process-name"] = p.Name;
        return div;
    }
}

public sealed partial class ProcessDetailPanel : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var snap = store.Snapshot.Value;
        int pid = store.SelectedPid.Value;
        var found = snap.FindProcess(pid);
        if (found is not { } p) return new HardwarePanel();

        string? path = ProcessActions.TryGetPath(p.Pid);
        string parentName = p.ParentPid == 0 ? "系统根" : snap.FindProcess(p.ParentPid)?.FriendlyName ?? $"PID {p.ParentPid}";
        string category = p.Category switch
        {
            ProcessCategory.Application => "应用",
            ProcessCategory.Background => "后台进程",
            _ => "Windows 系统进程",
        };
        bool isProtected = ProcessActions.IsProtected(p.Pid);
        bool ecoEnabled = false;
        string? ecoError = isProtected ? "受保护的进程不支持效率模式。" : ProcessActions.GetEfficiencyMode(p.Pid, out ecoEnabled);

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"card side-card",
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"side-head",
                    Children =
                    [
                        new Div { Class = (AwAUI.UI.ClassValue)Ui.BadgeClass(p.Meta.BadgeIndex), Children = [new Text(p.Meta.Initial)] },
                        new Div
                        {
                            Class = (AwAUI.UI.ClassValue)"spacer",
                            Style = "flex-direction: column; align-items: flex-start; min-width: 0;",
                            Children =
                            [
                                new Text(p.FriendlyName) { Class = (AwAUI.UI.ClassValue)"side-title" },
                                new Text($"{Formatting.ExeLabel(p.Name)} · PID {p.Pid} · {category}") { Class = (AwAUI.UI.ClassValue)"side-sub" },
                            ],
                        },
                        new Div { Class = (AwAUI.UI.ClassValue)"pill success", Children = [new Text("运行中")] },
                    ],
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"side-scroll",
                    Children =
                    [
                        Section("资源使用", [
                            Ui.KV("CPU", Formatting.Percent(p.CpuPercent), true),
                            Ui.KV("GPU", Formatting.Percent(p.GpuPercent), true),
                            Ui.KV("效率模式（EcoQoS）", isProtected ? "受保护" : ecoError is null ? (ecoEnabled ? "已开启" : "未开启") : "不可用"),
                            Ui.KV("内存（工作集）", $"{Formatting.Bytes(p.WorkingSetBytes)} · {p.WorkingSetBytes * 100.0 / Math.Max(1, snap.MemoryTotalBytes):0.0}%"),
                            Ui.KV("专用内存", Formatting.Bytes(p.PrivateBytes)),
                            Ui.KV("磁盘读取", Formatting.Rate(p.DiskReadBytesPerSec)),
                            Ui.KV("磁盘写入", Formatting.Rate(p.DiskWriteBytesPerSec)),
                            Ui.KV("线程", p.Threads.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                            Ui.KV("句柄", p.Handles.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                            Ui.KV("基础优先级", $"{Formatting.Priority(p.PriorityClass)} ({Formatting.PriorityRank(p.PriorityClass) switch { 0 => "Idle", 1 => "Below Normal", 2 => "Normal", 3 => "Above Normal", 4 => "High", _ => "Realtime" }})"),
                        ]),
                        Section("进程标识", [
                            Ui.KV("PID", p.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture), true),
                            Ui.KV("父进程", $"{parentName} ({p.ParentPid})"),
                            Ui.KV("会话 ID", p.SessionId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                            Ui.KV("启动时间", Formatting.StartedAt(p.CreateTime100ns)),
                            Ui.KV("实例", Formatting.ExeLabel(p.Name)),
                        ]),
                        Section("可执行文件", [
                            Ui.KV("说明", p.Meta.Description),
                            new Text(path ?? "无法读取完整路径（可能需要更高权限或进程已退出）。") { Class = (AwAUI.UI.ClassValue)"detail-text" },
                        ]),
                    ],
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"side-actions",
                    Children =
                    [
                        Ui.Button("detail-kill", "结束任务", _ => store.RequestKill(p, false), "btn danger", disabled: isProtected),
                        Ui.Button("detail-kill-tree", "结束进程树", _ => store.RequestKill(p, true), "btn danger", disabled: isProtected),
                    ],
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"side-actions",
                    Children =
                    [
                        new Text("优先级") { Class = (AwAUI.UI.ClassValue)"card-sub" },
                        Ui.Button("prio-low", "低", _ => store.ChangePriority(p, 0x40, "低"), "btn sm", disabled: isProtected),
                        Ui.Button("prio-normal", "普通", _ => store.ChangePriority(p, 0x20, "普通"), "btn sm", disabled: isProtected),
                        Ui.Button("prio-high", "高", _ => store.ChangePriority(p, 0x80, "高"), "btn sm", disabled: isProtected),
                    ],
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"side-actions",
                    Children =
                    [
                        new Text("效率模式") { Class = (AwAUI.UI.ClassValue)"card-sub" },
                        Ui.Button(
                            "detail-eco",
                            isProtected || ecoError is not null ? "系统不支持" : ecoEnabled ? "关闭效率模式" : "开启效率模式",
                            _ => store.SetEfficiencyMode(p, !ecoEnabled),
                            "btn sm",
                            disabled: isProtected || ecoError is not null,
                            tooltip: ecoError ?? "EcoQoS：降低该进程的调度优先级，以减少耗电与发热（Windows 11 22H2+）"),
                    ],
                },
            ],
        };
    }

    static Div Section(string title, NodeList children)
    {
        var div = new Div { Class = (AwAUI.UI.ClassValue)"side-section" };
        div.Children.Add(new Text(title) { Class = (AwAUI.UI.ClassValue)"section-label" });
        foreach (var child in children) div.Children.Add(child);
        return div;
    }
}

public sealed partial class HardwarePanel : Component
{
    protected override Node Build()
    {
        var store = Use<AwamStore>();
        var hw = store.Hardware;
        var snap = store.Snapshot.Value;
        var scroll = new Div { Class = (AwAUI.UI.ClassValue)"side-scroll" };
        scroll.Children.Add(new Div
        {
            Class = (AwAUI.UI.ClassValue)"side-section",
            Children =
            [
                new Text("操作提示") { Class = (AwAUI.UI.ClassValue)"section-label" },
                new Text("单击应用或进程行查看详细信息，再次单击取消选择。") { Class = (AwAUI.UI.ClassValue)"tip-line" },
                new Text("结束进程、结束进程树与调整优先级前都会请求确认。") { Class = (AwAUI.UI.ClassValue)"tip-line" },
                new Text("页面切换在纯 C# 组件树内完成，曲线由 DrawingSurface 原生自绘。") { Class = (AwAUI.UI.ClassValue)"tip-line" },
            ],
        });

        string coreText = hw.PhysicalCores > 0 && hw.PhysicalCores != hw.LogicalCores
            ? $"{hw.PhysicalCores} 个物理核心 · {hw.LogicalCores} 个逻辑处理器"
            : $"{hw.LogicalCores} 个逻辑处理器";
        scroll.Children.Add(Ui.HwRow("cpu", "CPU", "处理器", hw.CpuName, $"{coreText} · 基准 {hw.CpuBaseMHz / 1000.0:0.00} GHz"));

        double memPercent = snap.MemoryTotalBytes > 0 ? snap.MemoryUsedBytes * 100.0 / snap.MemoryTotalBytes : 0;
        scroll.Children.Add(Ui.HwRow("mem", "RAM", "内存", Formatting.Bytes(hw.MemoryTotalBytes), $"当前已用 {memPercent:0.0}% · {hw.MemoryType}"));

        if (hw.GpuName != "未检测到 GPU")
        {
            string vram = hw.GpuMemoryBytes > 0 ? $"{Formatting.Bytes(hw.GpuMemoryBytes)} 显存" : "已启用硬件计数器采样";
            scroll.Children.Add(Ui.HwRow("gpu", "GPU", "显卡", hw.GpuName, vram));
        }

        for (int i = 0; i < Math.Min(hw.Disks.Length, 3); i++)
        {
            var disk = hw.Disks[i];
            string title = string.IsNullOrWhiteSpace(disk.Name) ? "固定磁盘" : disk.Name;
            string detail = string.IsNullOrWhiteSpace(disk.Label) ? disk.FileSystem : $"{disk.Label} · {disk.FileSystem}";
            scroll.Children.Add(Ui.HwRow("disk", "SSD", title, detail, $"{Formatting.Bytes(disk.TotalBytes)} · {disk.DriveLetter}"));
        }

        for (int i = 0; i < Math.Min(hw.Adapters.Length, 2); i++)
        {
            var net = hw.Adapters[i];
            scroll.Children.Add(Ui.HwRow("net", "NET", net.Name, net.Description, $"{Formatting.BitRate(net.LinkSpeedBps)} · {net.Addresses}"));
        }

        var osSection = new Div { Class = (AwAUI.UI.ClassValue)"side-section" };
        osSection.Children.Add(new Text("操作系统") { Class = (AwAUI.UI.ClassValue)"section-label" });
        osSection.Children.Add(Ui.KV("版本", $"{hw.OsName} {hw.OsVersion}".Trim()));
        osSection.Children.Add(Ui.KV("架构", hw.Architecture));
        osSection.Children.Add(Ui.KV("权限", hw.IsAdministrator ? "管理员" : "标准用户"));
        scroll.Children.Add(osSection);

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"card side-card",
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"side-head",
                    Children =
                    [
                        new Text("本机配置") { Class = (AwAUI.UI.ClassValue)"side-title" },
                        new Text($"{hw.MachineName} · {hw.UserName}") { Class = (AwAUI.UI.ClassValue)"side-sub" },
                    ],
                },
                scroll,
            ],
        };
    }
}
