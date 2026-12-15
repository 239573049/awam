using System;
using System.Collections.Generic;

namespace Awam.Core;

public enum ProcessRowKind
{
    Group,
    Process,
}

/// <summary>One row in the process view. Groups and processes share the same shape so the renderer stays simple.</summary>
public sealed class ProcessRow
{
    public ProcessRowKind Kind { get; init; }
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public int Depth { get; init; }
    public bool Collapsed { get; init; }
    public int Count { get; init; }
    public ProcessCategory Category { get; init; }
    public ProcessInfo Process { get; init; }
    public double CpuPercent { get; init; }
    public double GpuPercent { get; init; }
    public double MemoryPercent { get; init; }
    public long MemoryBytes { get; init; }
    public double DiskRead { get; init; }
    public double DiskWrite { get; init; }
    public bool IsGroup => Kind == ProcessRowKind.Group;
}

public readonly struct ProcessInfoComparer : IComparer<ProcessInfo>
{
    readonly ProcessSortColumn _column;
    readonly bool _descending;

    public ProcessInfoComparer(ProcessSortColumn column, bool descending)
    {
        _column = column;
        _descending = descending;
    }

    public int Compare(ProcessInfo a, ProcessInfo b)
    {
        int c = _column switch
        {
            ProcessSortColumn.Name => string.Compare(a.FriendlyName, b.FriendlyName, StringComparison.CurrentCultureIgnoreCase),
            ProcessSortColumn.Pid => a.Pid.CompareTo(b.Pid),
            ProcessSortColumn.Cpu => a.CpuPercent.CompareTo(b.CpuPercent),
            ProcessSortColumn.Memory => a.WorkingSetBytes.CompareTo(b.WorkingSetBytes),
            ProcessSortColumn.DiskRead => a.DiskReadBytesPerSec.CompareTo(b.DiskReadBytesPerSec),
            ProcessSortColumn.DiskWrite => a.DiskWriteBytesPerSec.CompareTo(b.DiskWriteBytesPerSec),
            ProcessSortColumn.Threads => a.Threads.CompareTo(b.Threads),
            ProcessSortColumn.Gpu => a.GpuPercent.CompareTo(b.GpuPercent),
            ProcessSortColumn.Priority => Formatting.PriorityRank(a.PriorityClass).CompareTo(Formatting.PriorityRank(b.PriorityClass)),
            _ => 0,
        };
        if (c == 0)
        {
            c = string.Compare(a.Meta.ExeName, b.Meta.ExeName, StringComparison.OrdinalIgnoreCase);
            if (c == 0) c = a.Pid.CompareTo(b.Pid);
        }
        return _descending ? -c : c;
    }
}

public static class ProcessViewLogic
{
    public static bool Matches(in ProcessInfo p, string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var q = query.AsSpan().Trim();
        if (p.FriendlyName.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (q.Length <= 10 && int.TryParse(q, out int pid)) return p.Pid == pid;
        return false;
    }

    public static ProcessInfo[] FilterAndSort(ProcessInfo[] source, string? query, ProcessSortColumn column, bool descending, out int matched)
    {
        var list = new List<ProcessInfo>(source.Length);
        for (int i = 0; i < source.Length; i++)
            if (Matches(source[i], query)) list.Add(source[i]);
        matched = list.Count;
        var result = list.ToArray();
        Array.Sort(result, new ProcessInfoComparer(column, descending));
        return result;
    }

    /// <summary>Builds rows for the current view mode. Pure logic, unit-tested without the UI.</summary>
    public static List<ProcessRow> BuildRows(
        MonitorSnapshot snapshot,
        ProcessViewMode mode,
        string? query,
        ProcessSortColumn column,
        bool descending,
        Func<string, bool> isCollapsed)
    {
        var rows = new List<ProcessRow>(Math.Max(16, snapshot.Processes.Length + 4));
        if (snapshot.Processes.Length == 0) return rows;

        if (mode == ProcessViewMode.List)
        {
            var sorted = FilterAndSort(snapshot.Processes, query, column, descending, out _);
            for (int i = 0; i < sorted.Length; i++)
                rows.Add(MakeProcessRow(sorted[i], 0, snapshot.MemoryTotalBytes));
        }
        else if (mode == ProcessViewMode.Tree)
        {
            BuildTreeRows(rows, snapshot, query, column, descending);
        }
        else
        {
            BuildApplicationRows(rows, snapshot, query, column, descending, isCollapsed);
        }
        return rows;
    }

    sealed class NodeComparer : IComparer<ProcessInfo>
    {
        readonly ProcessInfoComparer _inner;
        public NodeComparer(ProcessInfoComparer inner) => _inner = inner;
        public int Compare(ProcessInfo a, ProcessInfo b) => _inner.Compare(a, b);
    }

    static Dictionary<int, ProcessInfo> Index(ProcessInfo[] processes)
    {
        var byPid = new Dictionary<int, ProcessInfo>(processes.Length);
        for (int i = 0; i < processes.Length; i++) byPid[processes[i].Pid] = processes[i];
        return byPid;
    }

    static void BuildTreeRows(List<ProcessRow> rows, MonitorSnapshot snapshot, string? query, ProcessSortColumn column, bool descending)
    {
        var byPid = Index(snapshot.Processes);
        var children = new Dictionary<int, List<ProcessInfo>>(byPid.Count);
        var roots = new List<ProcessInfo>();
        for (int i = 0; i < snapshot.Processes.Length; i++)
        {
            var p = snapshot.Processes[i];
            if (p.ParentPid != p.Pid && p.ParentPid > 0 && byPid.ContainsKey(p.ParentPid) && !CreatesCycle(p, byPid))
            {
                if (!children.TryGetValue(p.ParentPid, out var list)) children[p.ParentPid] = list = new List<ProcessInfo>();
                list.Add(p);
            }
            else
            {
                roots.Add(p);
            }
        }

        var comparer = new ProcessInfoComparer(column, descending);
        var nodeComparer = new NodeComparer(comparer);
        bool hasQuery = !string.IsNullOrWhiteSpace(query);
        var visited = new HashSet<int>();

        int Walk(ProcessInfo p, int depth)
        {
            if (depth > 16 || !visited.Add(p.Pid)) return 0;
            int included = hasQuery && Matches(p, query) ? 1 : 0;
            int insertAt = rows.Count;
            if (children.TryGetValue(p.Pid, out var kids))
            {
                kids.Sort(nodeComparer);
                for (int k = 0; k < kids.Count; k++)
                    included += Walk(kids[k], depth + 1);
            }
            if (!hasQuery || included > 0)
            {
                if (rows.Count == insertAt) rows.Add(MakeProcessRow(p, depth, snapshot.MemoryTotalBytes));
                else rows.Insert(insertAt, MakeProcessRow(p, depth, snapshot.MemoryTotalBytes));
            }
            return included;
        }

        roots.Sort(nodeComparer);
        for (int i = 0; i < roots.Count; i++) Walk(roots[i], 0);
    }

    static bool IsAncestorInCluster(int ancestorPid, int descendantPid, int rootPid, Dictionary<int, ProcessInfo> byPid)
    {
        int cur = descendantPid;
        for (int hop = 0; hop < 16; hop++)
        {
            if (!byPid.TryGetValue(cur, out var info)) return false;
            int next = info.ParentPid;
            if (next == ancestorPid) return true;
            if (cur == rootPid || next == cur || next <= 0) return false;
            cur = next;
        }
        return false;
    }

    static bool CreatesCycle(in ProcessInfo p, Dictionary<int, ProcessInfo> byPid)
    {
        int parent = p.ParentPid;
        for (int hop = 0; hop < 64 && parent != 0; hop++)
        {
            if (parent == p.Pid) return true;
            if (!byPid.TryGetValue(parent, out var next)) return false;
            if (next.ParentPid == next.Pid) return false;
            parent = next.ParentPid;
        }
        return false;
    }

    static void BuildApplicationRows(
        List<ProcessRow> rows,
        MonitorSnapshot snapshot,
        string? query,
        ProcessSortColumn column,
        bool descending,
        Func<string, bool> isCollapsed)
    {
        var byPid = Index(snapshot.Processes);
        var comparer = new ProcessInfoComparer(column, descending);
        var nodeComparer = new NodeComparer(comparer);
        bool hasQuery = !string.IsNullOrWhiteSpace(query);

        // The topmost Application ancestor owns the whole descendant subtree, including helper processes that
        // themselves own a window. If there is no Application ancestor, an Application is its own root and every
        // other process is standalone (negative marker).
        var clusterOf = new Dictionary<int, int>(byPid.Count);
        foreach (var p in snapshot.Processes)
        {
            int appAncestor = 0;
            int cur = p.ParentPid;
            if (cur > 0 && cur != p.Pid)
            {
                for (int hop = 0; hop < 32; hop++)
                {
                    if (!byPid.TryGetValue(cur, out var ancestor)) break;
                    if (ancestor.Category == ProcessCategory.Application) appAncestor = cur;
                    int next = ancestor.ParentPid;
                    if (next == cur || next <= 0 || !byPid.ContainsKey(next)) break;
                    cur = next;
                }
            }
            int found = appAncestor > 0 ? appAncestor : (p.Category == ProcessCategory.Application ? p.Pid : -p.Pid);
            clusterOf[p.Pid] = found;
        }

        // depth relative to the Application root (capped for stable compact indentation)
        int ClusterDepth(in ProcessInfo p, int appRoot)
        {
            if (appRoot <= 0 || p.Pid == appRoot) return 0;
            int depth = 0;
            int cur = p.Pid;
            for (int hop = 0; hop < 16 && cur != appRoot; hop++)
            {
                if (!byPid.TryGetValue(cur, out var info)) break;
                cur = info.ParentPid;
                depth++;
            }
            return Math.Min(Math.Max(depth, 1), 3);
        }

        var clusters = new Dictionary<int, List<ProcessInfo>>();
        foreach (var p in snapshot.Processes)
        {
            int key = clusterOf[p.Pid];
            if (!clusters.TryGetValue(key, out var list)) clusters[key] = list = new List<ProcessInfo>();
            list.Add(p);
        }

        var appRoots = new List<ProcessInfo>();
        foreach (var p in snapshot.Processes)
        {
            if (p.Category == ProcessCategory.Application && clusterOf[p.Pid] == p.Pid) appRoots.Add(p);
        }
        appRoots.Sort(nodeComparer);

        var appRows = new List<ProcessRow>(appRoots.Count * 2);
        int appCount = 0;
        double appCpu = 0, appGpu = 0, appRead = 0, appWrite = 0;
        long appMemory = 0;

        foreach (var root in appRoots)
        {
            if (!clusters.TryGetValue(root.Pid, out var members)) members = [root];
            var shown = new List<ProcessInfo>(members.Count);
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                if (m.Pid != root.Pid && hasQuery && !Matches(m, query)) continue;
                shown.Add(m);
            }
            bool rootMatches = !hasQuery || Matches(root, query);
            if (hasQuery && !rootMatches && shown.Count <= 1) continue;

            // Tree pre-order inside each app cluster: the root first, then descendants with each parent before its
            // children and siblings ordered by the active sort column. This keeps the indentation meaningful even
            // when a helper process's display name sorts before its parent's name.
            shown.Sort((a, b) =>
            {
                if (a.Pid == root.Pid) return -1;
                if (b.Pid == root.Pid) return 1;
                if (IsAncestorInCluster(a.Pid, b.Pid, root.Pid, byPid)) return -1;
                if (IsAncestorInCluster(b.Pid, a.Pid, root.Pid, byPid)) return 1;
                return nodeComparer.Compare(a, b);
            });

            foreach (var m in shown)
            {
                appCount++;
                appCpu += m.CpuPercent;
                appGpu += m.GpuPercent;
                appMemory += m.WorkingSetBytes;
                appRead += m.DiskReadBytesPerSec;
                appWrite += m.DiskWriteBytesPerSec;
            }

            if (isCollapsed("group:app")) continue;
            appRows.Add(MakeProcessRow(root, 0, snapshot.MemoryTotalBytes));
            for (int i = 1; i < shown.Count; i++)
                appRows.Add(MakeProcessRow(shown[i], ClusterDepth(shown[i], root.Pid), snapshot.MemoryTotalBytes));
        }

        if (appCount > 0)
        {
            rows.Add(MakeGroupRow("group:app", "应用", ProcessCategory.Application, 0, isCollapsed("group:app"), appCount, appCpu, appGpu, appMemory, appRead, appWrite, snapshot.MemoryTotalBytes));
            rows.AddRange(appRows);
        }

        // Background and System groups contain only standalone roots; descendants of apps are shown inside their app cluster.
        AddStandaloneGroup(rows, snapshot, query, nodeComparer, isCollapsed, ProcessCategory.Background, clusterOf, "group:bg", "后台进程");
        AddStandaloneGroup(rows, snapshot, query, nodeComparer, isCollapsed, ProcessCategory.System, clusterOf, "group:sys", "Windows 系统进程");
    }

    static void AddStandaloneGroup(
        List<ProcessRow> rows,
        MonitorSnapshot snapshot,
        string? query,
        IComparer<ProcessInfo> comparer,
        Func<string, bool> isCollapsed,
        ProcessCategory category,
        Dictionary<int, int> clusterOf,
        string key,
        string title)
    {
        bool hasQuery = !string.IsNullOrWhiteSpace(query);
        var members = new List<ProcessInfo>();
        for (int i = 0; i < snapshot.Processes.Length; i++)
        {
            var p = snapshot.Processes[i];
            if (p.Category != category) continue;
            if (clusterOf[p.Pid] > 0) continue; // already shown inside an Application cluster
            if (hasQuery && !Matches(p, query)) continue;
            members.Add(p);
        }
        if (members.Count == 0) return;
        members.Sort(comparer);
        int count = members.Count;
        double cpu = 0, gpu = 0, read = 0, write = 0;
        long memory = 0;
        for (int i = 0; i < members.Count; i++)
        {
            cpu += members[i].CpuPercent;
            gpu += members[i].GpuPercent;
            memory += members[i].WorkingSetBytes;
            read += members[i].DiskReadBytesPerSec;
            write += members[i].DiskWriteBytesPerSec;
        }
        bool collapsed = isCollapsed(key);
        rows.Add(MakeGroupRow(key, title, category, 0, collapsed, count, cpu, gpu, memory, read, write, snapshot.MemoryTotalBytes));
        if (collapsed) return;
        for (int i = 0; i < members.Count; i++)
            rows.Add(MakeProcessRow(members[i], 0, snapshot.MemoryTotalBytes));
    }

    static ProcessRow MakeProcessRow(in ProcessInfo p, int depth, long totalMemory) => new()
    {
        Kind = ProcessRowKind.Process,
        Key = "proc:" + p.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture),
        Title = p.FriendlyName,
        Depth = depth,
        Process = p,
        CpuPercent = p.CpuPercent,
        GpuPercent = p.GpuPercent,
        MemoryBytes = p.WorkingSetBytes,
        MemoryPercent = totalMemory > 0 ? p.WorkingSetBytes * 100.0 / totalMemory : 0,
        DiskRead = p.DiskReadBytesPerSec,
        DiskWrite = p.DiskWriteBytesPerSec,
    };

    static ProcessRow MakeGroupRow(string key, string title, ProcessCategory category, int depth, bool collapsed, int count, double cpu, double gpu, long memory, double read, double write, long totalMemory) => new()
    {
        Kind = ProcessRowKind.Group,
        Key = key,
        Title = title,
        Category = category,
        Depth = depth,
        Collapsed = collapsed,
        Count = count,
        CpuPercent = cpu,
        GpuPercent = gpu,
        MemoryBytes = memory,
        MemoryPercent = totalMemory > 0 ? memory * 100.0 / totalMemory : 0,
        DiskRead = read,
        DiskWrite = write,
    };
}
