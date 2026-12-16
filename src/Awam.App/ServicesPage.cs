using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Awam.Core;
using AwAUI.UI;

namespace Awam.App;

public sealed partial class ServicesPage : Component
{
    readonly State<ServiceInfo[]> _services = new([]);
    readonly State<bool> _loading = new(true);
    readonly State<string?> _error = new((string?)null);
    readonly State<string> _query = new(string.Empty);
    readonly State<int> _filter = new(0);
    AwamStore? _store;

    protected override void OnMount()
    {
        base.OnMount();
        _ = LoadAsync();
    }

    void Refresh() { _ = LoadAsync(); }

    async Task LoadAsync()
    {
        _loading.Value = true;
        try
        {
            var result = await Task.Run(() =>
            {
                var list = ServiceCatalog.Load(out string? err);
                return (List: list, Error: err);
            }).ConfigureAwait(true);
            _services.Value = result.List;
            _error.Value = result.Error;
        }
        catch (Exception ex)
        {
            _error.Value = ex.Message;
        }
        finally
        {
            _loading.Value = false;
        }
    }

    protected override Node Build()
    {
        var store = Use<AwamStore>();
        _store = store;
        var services = _services.Value;
        bool loading = _loading.Value;
        string? error = _error.Value;
        string query = _query.Value;
        int filter = _filter.Value;

        var filtered = new List<ServiceInfo>(services.Length);
        int running = 0;
        for (int i = 0; i < services.Length; i++)
        {
            var s = services[i];
            if (s.IsRunning) running++;
            if (filter == 1 && !s.IsRunning) continue;
            if (filter == 2 && s.IsRunning) continue;
            if (!string.IsNullOrWhiteSpace(query) &&
                !s.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !s.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;
            filtered.Add(s);
        }

        var toolbar = new Div
        {
            Class = (ClassValue)"toolbar-row",
            Children =
            [
                new Text(Loc.T("服务")) { Class = (ClassValue)"card-title" },
                new Text(Loc.F("{0} / {1} 个服务 · {2} 个正在运行", filtered.Count, services.Length, running)) { Class = (ClassValue)"card-sub" },
                new Div { Class = (ClassValue)"spacer" },
                new Input
                {
                    Id = "services-search",
                    Class = (ClassValue)"input-box",
                    Value = query,
                    Placeholder = Loc.T("搜索服务名或显示名称…"),
                    OnInput = e => _query.Value = e.Value,
                },
                new AwA.Arc.SegmentedControl
                {
                    Value = filter.ToString(CultureInfo.InvariantCulture),
                    ValueChanged = key => _filter.Value = int.Parse(key, CultureInfo.InvariantCulture),
                    Size = AwA.Arc.ControlSize.Small,
                    Options =
                    [
                        new AwA.Arc.SegmentedOption("0", Loc.T("全部")),
                        new AwA.Arc.SegmentedOption("1", Loc.T("运行中")),
                        new AwA.Arc.SegmentedOption("2", Loc.T("已停止")),
                    ],
                },
                Ui.Button("services-refresh", Loc.T("刷新"), _ => Refresh(), "btn sm", loading: loading),
            ],
        };

        Node body;
        if (loading && services.Length == 0)
        {
            body = Empty(OperatingSystem.IsMacOS() ? Loc.T("正在读取当前会话服务…") : Loc.T("正在读取 Windows 服务…"), OperatingSystem.IsMacOS() ? Loc.T("仅列出当前会话的 launchd 服务。未运行的服务可能会按需启动。") : Loc.T("通过 Service Control Manager 枚举 Win32 服务、当前状态与启动类型。"));
        }
        else if (!string.IsNullOrEmpty(error) && services.Length == 0)
        {
            body = Empty(Loc.T("无法读取服务列表"), error!);
        }
        else if (filtered.Count == 0)
        {
            body = Empty(Loc.T("没有匹配的服务"), Loc.T("调整搜索关键字或筛选条件后再试。"));
        }
        else
        {
            var columns = new DataTableColumn[]
            {
                new("name", Loc.T("服务名称"), 190, 120, 620, Flexible: true),
                new("display", Loc.T("显示名称"), 240, 130, 900),
                new("state", Loc.T("状态"), 88, 68, 200),
                new("start", Loc.T("启动类型"), 104, 76, 240),
                new("pid", "PID", 64, 48, 160, AlignRight: true),
                new("actions", Loc.T("操作"), 150, 128, 320, AlignRight: true),
            };
            var tableState = store.GetDataTable("services", () => DataTableLayout.Create(columns));
            var rows = new List<DataTableRow>(filtered.Count);
            foreach (var svc in filtered)
            {
                var cells = new Dictionary<string, Node?>
                {
                    ["name"] = new Div { Class = (ClassValue)"tcell strong", Children = [new Text(svc.Name)] },
                    ["display"] = new Div { Class = (ClassValue)"tcell", Children = [new Text(svc.DisplayName)] },
                    ["state"] = new Div
                    {
                        Class = (ClassValue)"tcell vcenter",
                        Children =
                        [
                            new Text(svc.StateLabel)
                            {
                                Class = (ClassValue)("state-pill " + (svc.IsRunning ? "ok" : svc.State == ServiceState.Stopped ? "off" : "warn")),
                            },
                        ],
                    },
                    ["start"] = new Div { Class = (ClassValue)"tcell", Children = [new Text(svc.StartTypeLabel)] },
                    ["pid"] = new Div { Class = (ClassValue)"tcell num mono", Children = [new Text(svc.ProcessId > 0 ? svc.ProcessId.ToString(CultureInfo.InvariantCulture) : "—")] },
                    ["actions"] = new Div
                    {
                        Class = (ClassValue)"tcell actions",
                        Children = OperatingSystem.IsMacOS() ? [new Text(Loc.T("只读")) { Class = (ClassValue)"card-sub" }] :
                        [
                            Ui.Button("svc-start-" + svc.Name, Loc.T("启动"), _ => RequestAction(svc, true), "btn sm", disabled: !svc.CanStart),
                            Ui.Button("svc-stop-" + svc.Name, Loc.T("停止"), _ => RequestAction(svc, false), "btn sm danger", disabled: !svc.CanStop),
                        ],
                    },
                };
                rows.Add(new DataTableRow(svc.Name, cells));
            }
            body = DataTableWidget.Build(store, tableState, columns, rows);
        }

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
                        body,
                        new Text(OperatingSystem.IsMacOS() ? Loc.T("仅列出当前会话的 launchd 服务。未运行的服务可能会按需启动。") : Loc.T("启动或停止服务会立即请求服务控制管理器执行，可能需要管理员权限；系统关键服务的操作请谨慎确认。")) { Class = (ClassValue)"history-hint" },
                    ],
                },
            ],
        };
    }

    static Div Empty(string title, string text) => new()
    {
        Class = (ClassValue)"empty-state",
        Children =
        [
            new Text(title) { Class = (ClassValue)"empty-title" },
            new Text(text) { Class = (ClassValue)"empty-text" },
        ],
    };

    void RequestAction(ServiceInfo svc, bool start)
    {
        if (_store is not { } store) return;
        store.RequestConfirm(
            start ? Loc.T("启动服务") : Loc.T("停止服务"),
            start
                ? Loc.F("将请求启动服务「{0}」({1})。启动其依赖链可能影响系统行为。", svc.DisplayName, svc.Name)
                : Loc.F("将请求停止服务「{0}」({1})。依赖此服务的功能可能会暂时不可用。", svc.DisplayName, svc.Name),
            start ? Loc.T("启动") : Loc.T("停止"),
            destructive: !start,
            async () =>
            {
                string? error = await Task.Run(() => start ? ServiceCatalog.Start(svc.Name) : ServiceCatalog.Stop(svc.Name)).ConfigureAwait(false);
                if (error is null)
                {
                    store.Notify(Loc.F("已向服务 {0} 发送{1}请求。", svc.DisplayName, start ? Loc.T("启动") : Loc.T("停止")), NoticeKind.Success);
                    await Task.Delay(800).ConfigureAwait(false);
                    await LoadAsync().ConfigureAwait(false);
                }
                else
                {
                    store.Notify(error, NoticeKind.Error);
                }
            });
    }
}
