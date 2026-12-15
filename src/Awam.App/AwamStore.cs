using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.App;

public enum NoticeKind
{
    Info,
    Success,
    Error,
}

public sealed record PendingAction(
    string Title,
    string Message,
    string ConfirmLabel,
    bool Destructive,
    Func<Task> Execute);

/// <summary>
/// UI-facing application state. Discrete structural state lives in AwAUI <see cref="State{T}"/>; monitoring goes through
/// a single immutable <see cref="MonitorSnapshot"/> state so every component that reads it updates once per sample.
/// </summary>
public sealed class AwamStore : IDisposable
{
    public static readonly int[] IntervalOptions = [500, 1000, 2000, 5000];
    public const int DemoInitialTick = 17331; // 24 h at 5 s + a dense 64 s tail at 1 s
    static readonly AwamPage[] s_pages = Enum.GetValues<AwamPage>();

    readonly HashSet<string> _collapsedGroups = new(StringComparer.Ordinal) { "group:sys" };
    readonly object _engineGate = new();
    HistoryJournal? _journal;
    Timer? _noticeTimer;
    int _noticeVersion;
    bool _running;
    bool _disposed;

    public AwamStore(MonitorEngine engine, HardwareInfo hardware, bool primeSnapshot = false, HistoryJournal? journal = null)
    {
        Engine = engine;
        Hardware = hardware;
        _journal = journal;
        IsDemo = new State<bool>(engine.Sampler.IsDemo);
        // Real mode restores retained disk-backed history before the first snapshot is published, so sparklines,
        // performance charts and the history page immediately continue from the previous session.
        if (_journal is not null && !engine.Sampler.IsDemo && engine.History.Count == 0)
            _journal.Load(engine.History, DateTimeOffset.Now);
        MonitorSnapshot initial = MonitorSnapshot.Empty;
        if (primeSnapshot) initial = engine.SampleOnce();
        Snapshot = new State<MonitorSnapshot>(initial);
        engine.SnapshotProduced += OnEngineSnapshot;
    }

    public HistoryJournal? Journal => _journal;
    public bool HistoryPersistenceEnabled => _journal is not null && !IsDemo.Peek();
    public string? HistoryDirectory => _journal?.DirectoryPath;
    public string? HistoryPersistenceError => _journal?.LastError;

    /// <summary>Forces pending real samples to disk (used by diagnostics/tests and on shutdown).</summary>
    public void FlushHistory() => _journal?.Flush();

    public MonitorEngine Engine { get; private set; }
    public HardwareInfo Hardware { get; private set; }
    public HistoryStore History => Engine.History;
    public CoreUsageHistory CoreHistory => Engine.CoreHistory;
    public bool IsRunning => _running;

    /// <summary>Element ref of the header search input, used by the Ctrl+F shortcut.</summary>
    public Ref<Element> SearchInputRef { get; } = new();

    public State<MonitorSnapshot> Snapshot { get; }
    public State<AwamPage> Page { get; } = new(AwamPage.Processes);
    public State<ProcessViewMode> ViewMode { get; } = new(ProcessViewMode.Applications);
    public State<string> Query { get; } = new(string.Empty);
    public State<ProcessSortColumn> SortColumn { get; } = new(ProcessSortColumn.Name);
    public State<bool> SortDescending { get; } = new(false);
    public State<int> SelectedPid { get; } = new(0);
    public State<int> LayoutVersion { get; } = new(0);
    public State<int> PerformanceDevice { get; } = new(0);
    public State<bool> IsLight { get; } = new(false);
    public State<bool> Paused { get; } = new(false);
    public State<int> IntervalMs { get; } = new(1000);
    public State<bool> IsDemo { get; }
    public State<string?> NoticeText { get; } = new((string?)null);
    public State<NoticeKind> NoticeKindState { get; } = new(NoticeKind.Info);
    public State<PendingAction?> Pending { get; } = new((PendingAction?)null);

    public ChartPalette Palette => IsLight.Value ? ChartPalette.Light : ChartPalette.Dark;

    public static AwamStore CreateDefault(bool demo, bool primeDemoSnapshot = false, bool enablePersistence = false, HistoryJournal? journal = null)
    {
        journal ??= enablePersistence ? new HistoryJournal() : null;
        if (demo)
        {
            var engine = CreateDemoEngine();
            // Demo snapshots are never enqueued to the journal; the journal instance (if any) is retained so switching
            // to live monitoring later can restore disk-backed history.
            return new AwamStore(engine, DemoSnapshotFactory.DemoHardware, primeSnapshot: primeDemoSnapshot, journal: journal);
        }
        var native = SystemSamplerFactory.Create(false);
        var nativeEngine = new MonitorEngine(native);
        return new AwamStore(nativeEngine, SystemSamplerFactory.GetHardware(false, native), primeSnapshot: false, journal: journal);
    }

    static MonitorEngine CreateDemoEngine()
    {
        var now = DateTimeOffset.Now;
        var sampler = new DemoSystemSampler(now, initialTick: DemoInitialTick);
        var engine = new MonitorEngine(sampler, new HistoryStore());
        // 24 h overview at 5 s cadence, followed by a dense 64 s tail at 1 s cadence so the 60 s sparklines and
        // performance charts are fully populated the moment demo mode opens.
        const int recentCount = 64;
        const long recentInitialTick = DemoInitialTick - recentCount;
        // Seeder timestamps end at anchor - step. Coarse block ends at now-69s; the dense tail covers
        // now-64s .. now-1s at 1 s cadence, and the first live sample lands at now.
        DemoHistorySeeder.Seed(engine, now.AddSeconds(-64), TimeSpan.FromHours(24).Subtract(TimeSpan.FromSeconds(64)), TimeSpan.FromSeconds(5), initialTick: 0);
        DemoHistorySeeder.Seed(engine, now, TimeSpan.FromSeconds(64), TimeSpan.FromSeconds(1), initialTick: recentInitialTick);
        return engine;
    }

    void OnEngineSnapshot(MonitorSnapshot snapshot)
    {
        if (_disposed) return;
        Snapshot.Value = snapshot;
        _journal?.Enqueue(snapshot);
    }

    /// <summary>Starts background sampling. Call from the root component's OnMount.</summary>
    public void Start()
    {
        lock (_engineGate)
        {
            if (_running || _disposed) return;
            _running = true;
            Engine.IsPaused = Paused.Value;
            Engine.Start();
        }
    }

    public void RefreshNow()
    {
        if (_disposed) return;
        _ = Task.Run(() =>
        {
            try
            {
                var snap = Engine.SampleOnce();
                OnEngineSnapshot(snap);
            }
            catch (Exception ex)
            {
                Notify("刷新失败：" + ex.Message, NoticeKind.Error);
            }
        });
    }

    void RefreshAfterAction()
    {
        if (_disposed) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(280).ConfigureAwait(false);
                var snap = Engine.SampleOnce();
                OnEngineSnapshot(snap);
            }
            catch { }
        });
    }

    public void SetPaused(bool paused)
    {
        Paused.Value = paused;
        Engine.IsPaused = paused;
        Notify(paused ? "已暂停采样，界面保留最后一帧数据。" : "已恢复采样。", NoticeKind.Info);
    }

    public void SetInterval(int intervalMs)
    {
        if (Array.IndexOf(IntervalOptions, intervalMs) < 0) return;
        IntervalMs.Value = intervalMs;
        lock (_engineGate)
        {
            Engine.Interval = TimeSpan.FromMilliseconds(intervalMs);
            if (_running)
            {
                Engine.Stop();
                Engine.IsPaused = Paused.Value;
                Engine.Start();
            }
        }
        Notify($"采样间隔已设为 {FormatInterval(intervalMs)}。", NoticeKind.Info);
    }

    public static string FormatInterval(int ms) => ms < 1000 ? $"{ms} 毫秒" : $"{ms / 1000} 秒";

    public void SwitchDemo(bool demo)
    {
        if (IsDemo.Value == demo || _disposed) return;
        int restoredSamples = 0;
        lock (_engineGate)
        {
            bool wasRunning = _running;
            _running = false;
            Engine.Stop();
            Engine.SnapshotProduced -= OnEngineSnapshot;
            _journal?.Flush(); // persist pending real samples before swapping the engine
            Engine.Dispose();

            if (demo)
            {
                Engine = CreateDemoEngine();
                Hardware = DemoSnapshotFactory.DemoHardware;
            }
            else
            {
                var native = SystemSamplerFactory.Create(false);
                var liveEngine = new MonitorEngine(native);
                if (_journal is not null && liveEngine.History.Count == 0)
                    _journal.Load(liveEngine.History, DateTimeOffset.Now);
                restoredSamples = liveEngine.History.Count;
                Engine = liveEngine;
                Hardware = SystemSamplerFactory.GetHardware(false, native);
            }
            Engine.Interval = TimeSpan.FromMilliseconds(IntervalMs.Peek());
            Engine.IsPaused = Paused.Peek();
            Engine.SnapshotProduced += OnEngineSnapshot;
            IsDemo.Value = demo;

            if (demo)
            {
                Snapshot.Value = Engine.SampleOnce();
            }
            else
            {
                Snapshot.Value = MonitorSnapshot.Empty;
                OnEngineSnapshot(Engine.SampleOnce());
            }
            SelectedPid.Value = 0;
            LayoutVersion.Value = LayoutVersion.Peek() + 1;
            if (wasRunning)
            {
                _running = true;
                Engine.Start();
            }
        }
        Notify(demo
            ? "已切换到演示数据源，历史缓冲已载入 24 小时合成样本（演示历史不写入磁盘）。"
            : restoredSamples > 0
                ? $"已切换到实时系统采样，已从本机历史日志恢复 {Formatting.Count(restoredSamples)} 个真实样本。"
                : "已切换到实时系统采样，历史缓冲从当前时刻开始记录并将在后台分批写入本机日志。",
            NoticeKind.Info);
    }

    public void ToggleTheme() => IsLight.Value = !IsLight.Value;

    public void Navigate(AwamPage page) => Page.Value = page;

    public void CyclePage(int delta)
    {
        int current = Array.IndexOf(s_pages, Page.Peek());
        if (current < 0) current = 0;
        int next = ((current + delta) % s_pages.Length + s_pages.Length) % s_pages.Length;
        Page.Value = s_pages[next];
    }

    public void FocusSearch() => SearchInputRef.Current?.Focus();

    /// <summary>
    /// Process-level keyboard shortcuts (active while the Awam window has focus; not OS-global hotkeys).
    /// Returns true when the key was consumed. Global registration (for example Ctrl+Alt+Esc) is a future item.
    /// </summary>
    public bool HandleShortcut(KeyEvent e)
    {
        bool ctrl = (e.Modifiers & KeyModifiers.Control) != 0;
        bool shift = (e.Modifiers & KeyModifiers.Shift) != 0;
        string key = e.Key;
        if (string.IsNullOrEmpty(key)) return false;
        if (key.Equals("F5", StringComparison.OrdinalIgnoreCase))
        {
            RefreshNow();
            return true;
        }
        if (!ctrl) return false;
        if (key.Equals("f", StringComparison.OrdinalIgnoreCase))
        {
            FocusSearch();
            return true;
        }
        if (key.Equals("Tab", StringComparison.OrdinalIgnoreCase))
        {
            CyclePage(shift ? -1 : 1);
            return true;
        }
        if (key.Equals("p", StringComparison.OrdinalIgnoreCase))
        {
            SetPaused(!Paused.Peek());
            return true;
        }
        if (key.Equals("l", StringComparison.OrdinalIgnoreCase))
        {
            IsLight.Value = !IsLight.Peek();
            return true;
        }
        if (key.Length == 1 && key[0] is >= '1' and <= '9')
        {
            int index = key[0] - '1';
            if (index < s_pages.Length)
            {
                Page.Value = s_pages[index];
                return true;
            }
        }
        return false;
    }

    public void SetQuery(string value) => Query.Value = value ?? string.Empty;

    public void SetViewMode(ProcessViewMode mode)
    {
        if (ViewMode.Value == mode) return;
        ViewMode.Value = mode;
        LayoutVersion.Value = LayoutVersion.Peek() + 1;
    }

    public void SetSort(ProcessSortColumn column)
    {
        if (SortColumn.Value == column)
            SortDescending.Value = !SortDescending.Peek();
        else
        {
            SortColumn.Value = column;
            SortDescending.Value = column != ProcessSortColumn.Name;
        }
    }

    public bool IsCollapsed(string groupKey) => _collapsedGroups.Contains(groupKey);

    public void ToggleGroup(string groupKey)
    {
        if (!_collapsedGroups.Remove(groupKey)) _collapsedGroups.Add(groupKey);
        LayoutVersion.Value = LayoutVersion.Peek() + 1;
    }

    public void SelectProcess(int pid) => SelectedPid.Value = SelectedPid.Value == pid ? 0 : pid;

    public void SelectProcessExplicit(int pid) => SelectedPid.Value = pid;

    public void Notify(string text, NoticeKind kind = NoticeKind.Info)
    {
        NoticeText.Value = text;
        NoticeKindState.Value = kind;
        int version = Interlocked.Increment(ref _noticeVersion);
        _noticeTimer?.Dispose();
        _noticeTimer = new Timer(_ =>
        {
            if (version == Volatile.Read(ref _noticeVersion) && !_disposed) NoticeText.Value = null;
        }, null, 4800, Timeout.Infinite);
    }

    public void RequestConfirm(string title, string message, string confirmLabel, bool destructive, Func<Task> execute)
    {
        Pending.Value = new PendingAction(title, message, confirmLabel, destructive, execute);
    }

    public void DismissPending() => Pending.Value = null;

    public void ConfirmPending()
    {
        var pending = Pending.Value;
        if (pending is null) return;
        Pending.Value = null;
        _ = pending.Execute();
    }

    public void RequestKill(ProcessInfo process, bool entireTree, string? displayName = null)
    {
        string label = displayName ?? process.FriendlyName;
        if (ProcessActions.IsProtected(process.Pid))
        {
            Notify($"{label} (PID {process.Pid}) 是受保护的系统或当前进程，不能结束。", NoticeKind.Error);
            return;
        }
        string title = entireTree ? "结束进程树" : "结束任务";
        string message = entireTree
            ? $"将结束「{label}」(PID {process.Pid}) 及其全部子进程。未保存的数据可能会丢失。"
            : $"将结束「{label}」(PID {process.Pid})。未保存的数据可能会丢失。";
        RequestConfirm(title, message, entireTree ? "结束进程树" : "结束任务", true, async () =>
        {
            string? error = await Task.Run(() => ProcessActions.Kill(process.Pid, entireTree, process.CreateTime100ns)).ConfigureAwait(false);
            if (error is null)
            {
                Notify($"已结束 {label} (PID {process.Pid})。", NoticeKind.Success);
                RefreshAfterAction();
            }
            else
            {
                Notify(error, NoticeKind.Error);
            }
        });
    }

    public void RequestKillPid(int pid, string displayName, Action? onCompleted = null)
    {
        if (ProcessActions.IsProtected(pid))
        {
            Notify($"{displayName} (PID {pid}) 是受保护的系统或当前进程，不能结束。", NoticeKind.Error);
            return;
        }
        RequestConfirm("结束任务", $"将结束「{displayName}」(PID {pid})。未保存的数据可能会丢失。", "结束任务", true, async () =>
        {
            string? error = await Task.Run(() => ProcessActions.Kill(pid, false)).ConfigureAwait(false);
            if (error is null)
            {
                Notify($"已结束 {displayName} (PID {pid})。", NoticeKind.Success);
                onCompleted?.Invoke();
            }
            else
            {
                Notify(error, NoticeKind.Error);
            }
        });
    }

    public void ResetUiDefaults()
    {
        if (IsLight.Peek()) IsLight.Value = false;
        if (Paused.Peek()) SetPaused(false);
        if (IntervalMs.Peek() != 1000) SetInterval(1000);
        Query.Value = string.Empty;
        ViewMode.Value = ProcessViewMode.Applications;
        SortColumn.Value = ProcessSortColumn.Name;
        SortDescending.Value = false;
        SelectedPid.Value = 0;
        LayoutVersion.Value = LayoutVersion.Peek() + 1;
        Notify("已恢复默认界面偏好：深色主题、1 秒采样、按应用分组、名称升序。", NoticeKind.Success);
    }

    public void ChangePriority(ProcessInfo process, uint priorityClass, string label)
    {
        if (ProcessActions.IsProtected(process.Pid))
        {
            Notify("该进程受保护，不能调整优先级。", NoticeKind.Error);
            return;
        }
        RequestConfirm("调整优先级", $"将「{process.FriendlyName}」(PID {process.Pid}) 的优先级设为「{label}」？", "应用", false, async () =>
        {
            string? error = await Task.Run(() => ProcessActions.SetPriority(process.Pid, priorityClass)).ConfigureAwait(false);
            if (error is null)
            {
                Notify($"{process.FriendlyName} 的优先级已设为「{label}」。", NoticeKind.Success);
                RefreshAfterAction();
            }
            else
            {
                Notify(error, NoticeKind.Error);
            }
        });
    }

    public void SetEfficiencyMode(ProcessInfo process, bool enable)
    {
        if (ProcessActions.IsProtected(process.Pid))
        {
            Notify("该进程受保护，不能调整效率模式。", NoticeKind.Error);
            return;
        }
        _ = ApplyEfficiencyAsync(process, enable);
    }

    async Task ApplyEfficiencyAsync(ProcessInfo process, bool enable)
    {
        string? error = await Task.Run(() => ProcessActions.SetEfficiencyMode(process.Pid, enable)).ConfigureAwait(false);
        if (error is null)
        {
            Notify($"{process.FriendlyName} 的效率模式已{(enable ? "开启" : "关闭")}。", NoticeKind.Success);
            RefreshAfterAction();
        }
        else
        {
            Notify(error, NoticeKind.Error);
        }
    }

    public void RequestDisconnect(ConnectionInfo connection)
    {
        RequestConfirm("断开连接", $"将断开 {connection.LocalEndpoint} → {connection.RemoteEndpoint}（{connection.FriendlyName}，PID {connection.Pid}）？", "断开", true, async () =>
        {
            string? error = await Task.Run(() => ConnectionCatalog.Disconnect(connection)).ConfigureAwait(false);
            if (error is null) Notify("连接已断开。", NoticeKind.Success);
            else Notify(error, NoticeKind.Error);
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_engineGate)
        {
            _running = false;
            Engine.SnapshotProduced -= OnEngineSnapshot;
            _journal?.Flush();
            Engine.Dispose();
        }
        _journal?.Dispose();
        _noticeTimer?.Dispose();
        _noticeTimer = null;
    }
}
