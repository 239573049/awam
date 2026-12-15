using System;
using System.Linq;
using System.Threading;
using Awam.App;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.Tests;

/// <summary>
/// Real pointer and keyboard event tests driven through AwAUI's HeadlessWindow. Unlike the render smoke tests these
/// click actual element bounds, type into the focused input, open/cancel/confirm the Portal modal and send shortcuts
/// through the raw key pipeline.
/// </summary>
public class UiInteractionTests
{    // ---- Real headless pointer/keyboard interaction tests (beyond render smoke) ----
    [Fact]
    public void PointerClick_SortHeader_TogglesSort_AndGroupRow_CollapsesAndExpands()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);

        var sortCpu = session.FindById("sort-cpu");
        Assert.NotNull(sortCpu);
        session.Click(sortCpu!);
        Assert.Equal(ProcessSortColumn.Cpu, store.SortColumn.Peek());
        Assert.True(store.SortDescending.Peek());
        session.Click(session.FindById("sort-cpu")!);
        Assert.Equal(ProcessSortColumn.Cpu, store.SortColumn.Peek());
        Assert.False(store.SortDescending.Peek());

        var appGroup = session.FindByAttribute("data-group", "group:app");
        Assert.NotNull(appGroup);
        session.Click(appGroup!);
        Assert.True(store.IsCollapsed("group:app"));
        Assert.Equal("true", session.FindByAttribute("data-group", "group:app")!.GetAttribute("data-collapsed"));
        session.Click(session.FindByAttribute("data-group", "group:app")!);
        Assert.False(store.IsCollapsed("group:app"));

        session.Click(session.FindById("view-list")!);
        Assert.Equal(ProcessViewMode.List, store.ViewMode.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void PointerClick_SearchInput_AcceptsTypedText_FiltersRows_AndClearButtonRestoresRows()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);
        int rowsBefore = session.Descendants().Count(e => e.GetAttribute("data-process-id") is not null);

        var search = session.FindById("global-search");
        Assert.NotNull(search);
        session.Click(search!);
        session.SendText("edge");
        Assert.Equal("edge", store.Query.Peek());
        var rows = session.Descendants().Where(e => e.GetAttribute("data-process-id") is not null).ToList();
        Assert.NotEmpty(rows);
        Assert.True(rows.Count < rowsBefore, $"expected filtered rows ({rows.Count}) < unfiltered rows ({rowsBefore})");
        Assert.Contains(rows, r => (r.GetAttribute("data-process-name") ?? "").Contains("msedge", StringComparison.OrdinalIgnoreCase));

        var clear = session.FindById("clear-search");
        Assert.NotNull(clear);
        session.Click(clear!);
        Assert.Equal(string.Empty, store.Query.Peek());
        Assert.Equal(rowsBefore, session.Descendants().Count(e => e.GetAttribute("data-process-id") is not null));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void PointerClick_ProcessRow_ShowsDetailPanel_ThenKillButtonOpensCancelableModal()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);

        var firstRow = session.Descendants().First(e => e.GetAttribute("data-process-id") is not null);
        int pid = int.Parse(firstRow.GetAttribute("data-process-id")!, System.Globalization.CultureInfo.InvariantCulture);
        session.Click(firstRow);
        Assert.Equal(pid, store.SelectedPid.Peek());
        var kill = session.FindById("detail-kill");
        Assert.NotNull(kill);
        Assert.Null(store.Pending.Peek());

        session.Click(kill!);
        Assert.NotNull(store.Pending.Peek());
        var cancel = session.FindById("modal-cancel");
        Assert.NotNull(cancel);
        session.Click(cancel!);
        Assert.Null(store.Pending.Peek());
        Assert.Null(session.FindById("modal-confirm"));

        bool executed = false;
        store.RequestConfirm("测试确认", "验证 Portal 模态框的真实指针确认流程。", "确认", false, () => { executed = true; return System.Threading.Tasks.Task.CompletedTask; });
        session.Settle(2);
        var confirm = session.FindById("modal-confirm");
        Assert.NotNull(confirm);
        session.Click(confirm!);
        Assert.True(executed);
        Assert.Null(store.Pending.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void KeyboardShortcuts_FromFocusedRoot_NavigatePages_FocusSearch_AndToggleTheme()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);

        session.PressKey(PhysicalKey.Digit2, KeyModifiers.Control);
        Assert.Equal(AwamPage.Performance, store.Page.Peek());
        session.PressKey(PhysicalKey.Tab, KeyModifiers.Control);
        Assert.Equal(AwamPage.Services, store.Page.Peek());
        session.PressKey(PhysicalKey.Tab, KeyModifiers.Control | KeyModifiers.Shift);
        Assert.Equal(AwamPage.Performance, store.Page.Peek());

        session.PressKey(PhysicalKey.KeyF, KeyModifiers.Control);
        session.SendText("edge");
        Assert.Equal("edge", store.Query.Peek());

        session.PressKey(PhysicalKey.KeyL, KeyModifiers.Control);
        Assert.True(store.IsLight.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void PointerClick_Navigation_And_HistoryRangeChips_ChangeState()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: false, frames: 5);
        session.Click(session.FindById("nav-history")!);
        Assert.Equal(AwamPage.History, store.Page.Peek());
        Assert.NotNull(session.FindById("history-export"));

        var oneMinute = session.FindById("history-window-60");
        Assert.NotNull(oneMinute);
        session.Click(oneMinute!);
        session.Click(session.FindById("history-metric-memory")!);
        Assert.NotNull(session.FindById("history-window-60"));
        Assert.Equal(0, session.ErrorCount);
    }

}
