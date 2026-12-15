using System;
using System.Collections.Generic;
using System.Globalization;
using Awam.Core;
using AwAUI.Platform;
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

        var rows = ProcessViewLogic.BuildRows(snap, mode, query, column, descending, store.IsCollapsed, store.GetLeak);
        ProcessInfo? selected = selectedPid != 0 ? snap.FindProcess(selectedPid) : null;

        string modeHint = mode switch
        {
            ProcessViewMode.Applications => "按应用聚合 · 父行显示应用合计，可展开子进程",
            ProcessViewMode.Tree => "进程树 · 缩进表示父子关系",
            _ => "列表视图 · 全部进程平铺",
        };
        if (!string.IsNullOrWhiteSpace(query)) modeHint += $" · 筛选「{query.Trim()}」";

        var toolbarChildren = new NodeList
        {
            new Text($"{snap.TotalProcesses} 个进程") { Class = (AwAUI.UI.ClassValue)"card-title" },
            new Text(modeHint) { Class = (AwAUI.UI.ClassValue)"card-sub" },
            new Div { Class = (AwAUI.UI.ClassValue)"spacer" },
        };

        var leaks = store.LeakFindings;
        if (leaks.Length > 0)
        {
            var names = new List<string>();
            for (int i = 0; i < leaks.Length && i < 4; i++)
                names.Add($"{leaks[i].Name}（{(leaks[i].Kind == LeakKind.Memory ? "提交内存" : "句柄")}）");
            var leakPill = new Div
            {
                Class = (AwAUI.UI.ClassValue)"pill warn leak-header-pill",
                Children =
                [
                    new Icon(UiIcons.Alert) { Size = "12px" },
                    new Text($"疑似泄漏 {leaks.Length}"),
                ],
            };
            leakPill.Attributes["title"] = "已发现疑似资源泄漏：" + string.Join("、", names) + (leaks.Length > 4 ? " 等" : "");
            toolbarChildren.Add(leakPill);
        }

        toolbarChildren.Add(new Div
        {
            Class = (AwAUI.UI.ClassValue)"seg",
            Children =
            [
                ViewModeButton(store, ProcessViewMode.Applications, "应用", UiIcons.Layout, mode),
                ViewModeButton(store, ProcessViewMode.Tree, "树", UiIcons.Tree, mode),
                ViewModeButton(store, ProcessViewMode.List, "列表", UiIcons.List, mode),
            ],
        });
        toolbarChildren.Add(Ui.IconTextButton(
            "kill-selected",
            UiIcons.Close,
            "结束任务",
            _ => { if (selected is { } p) store.RequestKill(p, false); },
            "btn danger",
            disabled: selected is null,
            tooltip: selected is null ? "先选择进程或应用" : "结束当前选中的进程或应用（右键可结束全部子进程）"));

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
                    Ui.IconTextButton("clear-search-empty", UiIcons.Close, "清除筛选", _ => store.SetQuery(string.Empty), "btn"),
                ],
            };
        }
        else
        {
            var list = new Div { Class = (AwAUI.UI.ClassValue)"tbody" };
            list.Attributes["data-row-count"] = rows.Count.ToString(CultureInfo.InvariantCulture);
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

    static ButtonNode ViewModeButton(AwamStore store, ProcessViewMode value, string label, AwAUI.Svg.SvgDocument icon, ProcessViewMode current) =>
        Ui.IconTextButton(
            "view-" + value.ToString().ToLowerInvariant(),
            icon,
            label,
            _ => store.SetViewMode(value),
            current == value ? "seg-btn is-active" : "seg-btn",
            tooltip: label,
            iconSize: "12px");

    static Div BuildHeader(AwamStore store, ProcessSortColumn current, bool descending)
    {
        var col = current;
        ButtonNode Head(string label, ProcessSortColumn column, string id, string tip, bool isName = false)
        {
            bool active = col == column;
            string cls = (isName ? "th name" : "th") + (active ? " is-active" : "");
            var children = new NodeList { new Text(label) };
            if (active)
                children.Add(new Icon(descending ? UiIcons.ChevronDown : UiIcons.ChevronUp) { Size = "11px", Class = (AwAUI.UI.ClassValue)"th-arrow" });
            var button = new ButtonNode
            {
                Id = id,
                Class = (AwAUI.UI.ClassValue)cls,
                OnClick = _ => store.SetSort(column),
                Children = children,
            };
            button.Attributes["title"] = tip;
            return button;
        }

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"thead",
            Children =
            [
                Head("名称", ProcessSortColumn.Name, "sort-name", "按应用/进程名称排序", isName: true),
                Head("PID", ProcessSortColumn.Pid, "sort-pid", "按进程 ID 排序"),
                Head("CPU", ProcessSortColumn.Cpu, "sort-cpu", "按 CPU 使用率排序；应用父行显示所有子进程合计"),
                Head("内存", ProcessSortColumn.Memory, "sort-memory", "按专用工作集（进程独占且驻留物理内存的部分）排序；应用父行按子进程合计，共享页不重复计算。悬停内存单元格可查看提交内存与完整工作集。"),
                Head("磁盘读取", ProcessSortColumn.DiskRead, "sort-read", "按磁盘读取速率排序"),
                Head("磁盘写入", ProcessSortColumn.DiskWrite, "sort-write", "按磁盘写入速率排序"),
                Head("GPU", ProcessSortColumn.Gpu, "sort-gpu", "按 GPU 使用率排序"),
                Head("线程", ProcessSortColumn.Threads, "sort-threads", "按线程数排序"),
                Head("优先级", ProcessSortColumn.Priority, "sort-priority", "按优先级排序"),
            ],
        };
    }

    static Node BuildRow(AwamStore store, ProcessRow row, ProcessSortColumn sortColumn, int selectedPid, long totalMemory)
    {
        void AttachPointer(ElementNode node)
        {
            node.OnPointerDown = e =>
            {
                if (e.Button != PointerButtons.Right) return;
                e.PreventDefault();
                store.OpenRowContextMenu(row, e.Position.X, e.Position.Y);
            };
        }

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
                        Children = BuildGroupNameChildren(row),
                    },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num" },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Percent(row.CpuPercent))] },
                    MemoryCell(row, "tcell num mono " + Ui.MemoryHeat(row.MemoryPercent), true),
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Rate(row.DiskRead))] },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Rate(row.DiskWrite))] },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Percent(row.GpuPercent))] },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num" },
                    new Div { Class = (AwAUI.UI.ClassValue)"tcell num" },
                ],
            };
            AttachPointer(group);
            group.Attributes["data-group"] = row.Key;
            group.Attributes["data-collapsed"] = row.Collapsed ? "true" : "false";
            return group;
        }

        var p = row.Process;
        string indent = row.Depth switch { 1 => " pindent-1", 2 => " pindent-2", >= 3 => " pindent-3", _ => "" };
        bool selected = p.Pid == selectedPid;
        double memPercent = row.MemoryPercent;
        bool hasChildren = row.IsApplicationRoot && row.HasChildren;

        Node chevron;
        if (hasChildren)
        {
            var toggle = new Div
            {
                Class = (AwAUI.UI.ClassValue)"chev app-chev",
                OnClick = e =>
                {
                    e.StopPropagation();
                    store.ToggleGroup(row.Key);
                },
                Children = [new Icon(row.Collapsed ? UiIcons.ChevronRight : UiIcons.ChevronDown) { Size = "12px" }],
            };
            toggle.Attributes["title"] = row.Collapsed ? "展开子进程" : "折叠子进程";
            toggle.Attributes["data-app-toggle"] = p.Pid.ToString(CultureInfo.InvariantCulture);
            chevron = toggle;
        }
        else
        {
            chevron = new Div { Class = (AwAUI.UI.ClassValue)"chev" };
        }

        var nameChildren = new NodeList
        {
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
                            new Text(Formatting.ExeLabel(p.Meta.ExeName) + (row.IsApplicationRoot && row.MemberCount > 1 ? $" · {row.MemberCount} 个进程" : "")) { Class = (AwAUI.UI.ClassValue)"pexename" },
                        ],
                    },
                ],
            },
        };
        if (row.Leak is { } leak)
            nameChildren.Add(BuildLeakTag(leak));

        string rowClass = "trow" + (selected ? " is-selected" : "") + (row.IsApplicationRoot ? " app-parent" : "");
        var div = new Div
        {
            Key = row.Key,
            Class = (AwAUI.UI.ClassValue)rowClass,
            OnClick = _ => store.SelectProcess(p.Pid),
            Children =
            [
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)"tcell name",
                    Children = new NodeList { chevron, new Div { Class = (AwAUI.UI.ClassValue)"spacer pname-fill", Children = nameChildren } },
                },
                new Div { Class = (AwAUI.UI.ClassValue)"tcell num mono", Children = [new Text(p.Pid.ToString(CultureInfo.InvariantCulture))] },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(row.CpuPercent, 16.0)),
                    Children = [new Text(Formatting.Percent(row.CpuPercent))],
                },
                MemoryCell(row, "tcell num mono " + Ui.MemoryHeat(memPercent), false),
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(row.DiskRead / 1048576.0, 8.0)),
                    Children = [new Text(Formatting.Rate(row.DiskRead))],
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(row.DiskWrite / 1048576.0, 8.0)),
                    Children = [new Text(Formatting.Rate(row.DiskWrite))],
                },
                new Div
                {
                    Class = (AwAUI.UI.ClassValue)("tcell num mono " + Ui.Heat(row.GpuPercent, 12.0)),
                    Children = [new Text(Formatting.Percent(row.GpuPercent))],
                },
                new Div { Class = (AwAUI.UI.ClassValue)"tcell num mono", Children = [new Text(row.Threads.ToString(CultureInfo.InvariantCulture))] },
                new Div { Class = (AwAUI.UI.ClassValue)"tcell num", Children = [new Text(Formatting.Priority(p.PriorityClass))] },
            ],
        };
        AttachPointer(div);
        div.Attributes["data-process-id"] = p.Pid.ToString(CultureInfo.InvariantCulture);
        div.Attributes["data-process-name"] = p.Name;
        if (row.IsApplicationRoot)
        {
            div.Attributes["data-app-parent"] = "true";
            div.Attributes["data-member-count"] = row.MemberCount.ToString(CultureInfo.InvariantCulture);
            div.Attributes["data-collapsed"] = row.Collapsed ? "true" : "false";
            div.Attributes["data-memory-bytes"] = row.MemoryBytes.ToString(CultureInfo.InvariantCulture);
        }
        if (row.Leak is { } rowLeak)
            div.Attributes["data-leak"] = rowLeak.Kind == LeakKind.Memory ? "memory" : "handles";
        return div;
    }

    static NodeList BuildGroupNameChildren(ProcessRow row)
    {
        var children = new NodeList
        {
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"group-title",
                Children =
                [
                    new Icon(row.Collapsed ? UiIcons.ChevronRight : UiIcons.ChevronDown) { Size = "12px", Class = (AwAUI.UI.ClassValue)"chev" },
                    new Text(row.Title),
                    new Div { Class = (AwAUI.UI.ClassValue)"group-count", Children = [new Text(row.Count.ToString(CultureInfo.InvariantCulture))] },
                ],
            },
        };
        if (row.Leak is { } leak)
            children.Add(BuildLeakTag(leak));
        return children;
    }

    static Div MemoryCell(ProcessRow row, string cls, bool aggregateOnly)
    {
        string tip = aggregateOnly
            ? $"{row.Title}合计（{row.Count} 个进程）\n专用工作集：{Formatting.Bytes(row.MemoryBytes)}（占物理内存 {row.MemoryPercent:0.0}%）\n提交内存：{Formatting.Bytes(row.CommitBytes)}\n完整工作集（含共享页）：{Formatting.Bytes(row.WorkingSetBytes)}"
            : (row.IsApplicationRoot && row.MemberCount > 1)
                ? $"应用合计（{row.MemberCount} 个进程）\n专用工作集：{Formatting.Bytes(row.MemoryBytes)}（占物理内存 {row.MemoryPercent:0.0}%）\n提交内存：{Formatting.Bytes(row.CommitBytes)}\n完整工作集（含共享页）：{Formatting.Bytes(row.WorkingSetBytes)}"
                : $"专用工作集（内存列）：{Formatting.Bytes(row.MemoryBytes)}（占物理内存 {row.MemoryPercent:0.0}%）\n提交内存：{Formatting.Bytes(row.CommitBytes)}\n完整工作集（含共享页）：{Formatting.Bytes(row.WorkingSetBytes)}";
        var cell = new Div
        {
            Class = (AwAUI.UI.ClassValue)cls,
            Children = [new Text(Formatting.Bytes(row.MemoryBytes))],
        };
        cell.Attributes["title"] = tip;
        cell.Attributes["data-memory"] = row.MemoryBytes.ToString(CultureInfo.InvariantCulture);
        cell.Attributes["data-commit"] = row.CommitBytes.ToString(CultureInfo.InvariantCulture);
        return cell;
    }

    static Div BuildLeakTag(LeakFinding leak)
    {
        var tag = new Div
        {
            Class = (AwAUI.UI.ClassValue)"leak-tag",
            Children =
            [
                new Icon(UiIcons.Alert) { Size = "10px" },
                new Text(leak.Kind == LeakKind.Memory ? "疑似内存泄漏" : "句柄泄漏"),
            ],
        };
        tag.Attributes["title"] = LeakTooltip(leak);
        return tag;
    }

    internal static string LeakTooltip(LeakFinding leak)
    {
        string prefix = leak.Simulated ? "演示数据模拟：" : "";
        string span = $"{leak.ObservedMinutes:0} 分钟";
        return leak.Kind == LeakKind.Memory
            ? $"{prefix}提交内存从 {Formatting.Bytes(leak.Baseline)} 持续上升到 {Formatting.Bytes(leak.Current)}（+{Formatting.Bytes(leak.Growth)} / 观察 {span}）"
            : $"{prefix}句柄数从 {leak.Baseline} 持续上升到 {leak.Current}（+{leak.Growth} / 观察 {span}）";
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
        ProcessInfo[] members = [];
        ProcessAggregate aggregate = default;
        bool hasCluster = p.Category == ProcessCategory.Application
            && ProcessViewLogic.TryGetApplicationCluster(snap, p.Pid, out members, out aggregate)
            && members.Length > 1;
        LeakFinding? leak = store.GetLeak(p);
        if (leak is null && hasCluster)
        {
            for (int i = 0; i < members.Length; i++)
                if (store.GetLeak(members[i]) is { } memberLeak) { leak = memberLeak; break; }
        }
        string subtitle = hasCluster
            ? $"{Formatting.ExeLabel(p.Name)} · PID {p.Pid} · {members.Length} 个进程"
            : $"{Formatting.ExeLabel(p.Name)} · PID {p.Pid} · {category}";

        var children = new NodeList
        {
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
                            new Text(subtitle) { Class = (AwAUI.UI.ClassValue)"side-sub" },
                        ],
                    },
                    new Div { Class = (AwAUI.UI.ClassValue)(leak is null ? "pill success" : "pill warn"), Children = [new Text(leak is null ? "运行中" : "疑似泄漏")] },
                ],
            },
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"side-scroll",
                Children = BuildDetailSections(p, snap, path, parentName, isProtected, ecoEnabled, ecoError, hasCluster, members, aggregate, leak),
            },
            new Div
            {
                Class = (AwAUI.UI.ClassValue)"side-actions",
                Children =
                [
                    Ui.IconTextButton("detail-kill", UiIcons.Close, "结束任务", _ => store.RequestKill(p, false), "btn danger", disabled: isProtected),
                    Ui.IconTextButton("detail-kill-tree", UiIcons.Tree, "结束进程树", _ => store.RequestKill(p, true), "btn danger", disabled: isProtected),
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
                    Ui.IconTextButton(
                        "detail-eco",
                        UiIcons.Leaf,
                        isProtected || ecoError is not null ? "系统不支持" : ecoEnabled ? "关闭效率模式" : "开启效率模式",
                        _ => store.SetEfficiencyMode(p, !ecoEnabled),
                        "btn sm",
                        disabled: isProtected || ecoError is not null,
                        tooltip: ecoError ?? "EcoQoS：降低该进程的调度优先级，以减少耗电与发热（Windows 11 22H2+）",
                        iconSize: "13px"),
                ],
            },
        };

        return new Div
        {
            Class = (AwAUI.UI.ClassValue)"card side-card",
            Children = children,
        };
    }

    static NodeList BuildDetailSections(
        ProcessInfo p,
        MonitorSnapshot snap,
        string? path,
        string parentName,
        bool isProtected,
        bool ecoEnabled,
        string? ecoError,
        bool hasCluster,
        ProcessInfo[] members,
        ProcessAggregate aggregate,
        LeakFinding? leak)
    {
        var sections = new NodeList();
        if (leak is not null)
        {
            var leakBox = new Div
            {
                Class = (AwAUI.UI.ClassValue)"side-section leak-section",
                Children =
                [
                    new Text("资源泄漏提示") { Class = (AwAUI.UI.ClassValue)"section-label" },
                    new Div
                    {
                        Class = (AwAUI.UI.ClassValue)"leak-reason",
                        Children =
                        [
                            new Icon(UiIcons.Alert) { Size = "13px" },
                            new Text(ProcessPage.LeakTooltip(leak)) { Class = (AwAUI.UI.ClassValue)"detail-text" },
                        ],
                    },
                    new Text(leak.Simulated
                        ? "演示数据源为展示泄漏标记而模拟了持续上升；切换实时数据后，仅当提交内存或句柄连续观察至少 10 分钟仍持续增长才会标记。"
                        : "判定依据：至少观察 10 分钟，按时间五等分后每段最低值持续抬高，且线性趋势解释度 ≥ 80%。建议检查缓存/集合是否只增不减，或句柄是否未释放。") { Class = (AwAUI.UI.ClassValue)"tip-line" },
                ],
            };
            sections.Add(leakBox);
        }

        sections.Add(Section("资源使用", [
            Ui.KV("CPU", Formatting.Percent(p.CpuPercent), true),
            Ui.KV("GPU", Formatting.Percent(p.GpuPercent), true),
            Ui.KV("效率模式（EcoQoS）", isProtected ? "受保护" : ecoError is null ? (ecoEnabled ? "已开启" : "未开启") : "不可用"),
            Ui.KV("内存（专用工作集）", $"{Formatting.Bytes(p.EffectivePrivateWorkingSetBytes)} · {p.EffectivePrivateWorkingSetBytes * 100.0 / Math.Max(1, snap.MemoryTotalBytes):0.0}%"),
            Ui.KV("提交内存（Private Commit）", Formatting.Bytes(p.CommitBytes)),
            Ui.KV("完整工作集（含共享页）", Formatting.Bytes(p.WorkingSetBytes)),
            Ui.KV("磁盘读取", Formatting.Rate(p.DiskReadBytesPerSec)),
            Ui.KV("磁盘写入", Formatting.Rate(p.DiskWriteBytesPerSec)),
            Ui.KV("线程 / 句柄", $"{p.Threads.ToString(CultureInfo.InvariantCulture)} / {p.Handles.ToString(CultureInfo.InvariantCulture)}"),
            Ui.KV("基础优先级", $"{Formatting.Priority(p.PriorityClass)} ({Formatting.PriorityRank(p.PriorityClass) switch { 0 => "Idle", 1 => "Below Normal", 2 => "Normal", 3 => "Above Normal", 4 => "High", _ => "Realtime" }})"),
        ]));

        if (hasCluster)
        {
            sections.Add(Section($"应用整体（{members.Length} 个进程）", [
                Ui.KV("内存（专用工作集合计）", $"{Formatting.Bytes(aggregate.PrivateWorkingSetBytes)} · {aggregate.PrivateWorkingSetBytes * 100.0 / Math.Max(1, snap.MemoryTotalBytes):0.0}%", true),
                Ui.KV("提交内存合计", Formatting.Bytes(aggregate.CommitBytes), true),
                Ui.KV("完整工作集合计（含共享）", Formatting.Bytes(aggregate.WorkingSetBytes)),
                Ui.KV("CPU / GPU 合计", $"{Formatting.Percent(aggregate.CpuPercent)} / {Formatting.Percent(aggregate.GpuPercent)}"),
                Ui.KV("磁盘读 / 写合计", $"{Formatting.Rate(aggregate.DiskRead)} / {Formatting.Rate(aggregate.DiskWrite)}"),
                Ui.KV("线程 / 句柄合计", $"{aggregate.Threads.ToString(CultureInfo.InvariantCulture)} / {aggregate.Handles.ToString(CultureInfo.InvariantCulture)}"),
                new Text("应用内存按各子进程专用工作集合计，不重复计入进程间共享页。") { Class = (AwAUI.UI.ClassValue)"tip-line" },
            ]));
        }

        sections.Add(Section("进程标识", [
            Ui.KV("PID", p.Pid.ToString(CultureInfo.InvariantCulture), true),
            Ui.KV("父进程", $"{parentName} ({p.ParentPid})"),
            Ui.KV("会话 ID", p.SessionId.ToString(CultureInfo.InvariantCulture)),
            Ui.KV("启动时间", Formatting.StartedAt(p.CreateTime100ns)),
            Ui.KV("实例", Formatting.ExeLabel(p.Name)),
        ]));
        sections.Add(Section("可执行文件", [
            Ui.KV("说明", p.Meta.Description),
            new Text(path ?? "无法读取完整路径（可能需要更高权限或进程已退出）。") { Class = (AwAUI.UI.ClassValue)"detail-text" },
        ]));
        return sections;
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
                new Text("单击应用或进程行查看详细信息；右键单击行可打开操作菜单（结束、优先级、效率模式、复制、打开文件位置等）。") { Class = (AwAUI.UI.ClassValue)"tip-line" },
                new Text("内存列显示专用工作集（可跨进程合计）；悬停单元格或打开详情可对照提交内存与完整工作集。") { Class = (AwAUI.UI.ClassValue)"tip-line" },
                new Text("结束进程、结束进程树与调整优先级前都会请求确认。") { Class = (AwAUI.UI.ClassValue)"tip-line" },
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
