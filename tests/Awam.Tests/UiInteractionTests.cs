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
        Assert.True(store.IsLight.Peek()); // session started dark; Ctrl+L toggles to the now-default light theme
        session.PressKey(PhysicalKey.KeyL, KeyModifiers.Control);
        Assert.False(store.IsLight.Peek());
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

    [Fact]
    public void DefaultTheme_IsLight_AndCustomTitleBar_ExposesCaptionButtons()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        Assert.True(store.IsLight.Peek());
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        Assert.NotNull(session.FindById("titlebar"));
        Assert.NotNull(session.FindById("title-drag"));
        Assert.NotNull(session.FindById("title-minimize"));
        Assert.NotNull(session.FindById("title-maximize"));
        Assert.NotNull(session.FindById("title-close"));
        Assert.NotNull(session.FindById("refresh-now"));
        Assert.NotNull(session.FindById("toggle-theme"));
        Assert.Null(session.FindById("title-minimize")!.GetAttribute("data-noop"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ApplicationsView_ParentRow_CarriesAggregatedMemory_AndRightClickMenuWorks()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);

        var edgeParent = session.Descendants().First(e =>
            e.GetAttribute("data-app-parent") == "true" && e.GetAttribute("data-process-id") == "11020");
        Assert.Equal("4", edgeParent.GetAttribute("data-member-count"));
        long shownMemory = long.Parse(edgeParent.GetAttribute("data-memory-bytes")!, System.Globalization.CultureInfo.InvariantCulture);
        var snap = store.Snapshot.Peek();
        long expected = snap.Processes.Where(p => p.Pid is 11020 or 12040 or 13480 or 15120)
            .Sum(p => p.EffectivePrivateWorkingSetBytes);
        Assert.Equal(expected, shownMemory);
        var memoryCell = session.Descendants().First(e => e.GetAttribute("data-memory") == expected.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains("提交内存", memoryCell.GetAttribute("title"));

        // Demo data exposes an explicit simulated leak badge on Teams.
        Assert.Contains(session.Descendants(), e => e.GetAttribute("data-leak") == "memory" && e.GetAttribute("data-process-id") == "15420");

        session.RightClick(edgeParent);
        Assert.NotNull(store.ContextMenu.Peek());
        Assert.NotNull(session.FindById("context-menu"));
        Assert.NotNull(session.FindById("ctx-kill-all"));
        Assert.NotNull(session.FindById("ctx-eco"));
        Assert.NotNull(session.FindById("ctx-copy-name"));

        // Priority submenu expands inline, then choosing a level opens the confirmation modal.
        session.Click(session.FindById("ctx-priority")!);
        Assert.True(store.ContextPriorityOpen.Peek());
        Assert.NotNull(session.FindById("ctx-priority-normal"));
        session.Click(session.FindById("ctx-priority-normal")!);
        Assert.Null(store.ContextMenu.Peek());
        Assert.NotNull(store.Pending.Peek());
        store.DismissPending();
        session.Settle(2);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ContextMenu_CollapseAppParent_AndOutsideClickCloses()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        var parent = session.Descendants().First(e =>
            e.GetAttribute("data-app-parent") == "true" && e.GetAttribute("data-process-id") == "11020");

        session.RightClick(parent);
        Assert.NotNull(session.FindById("ctx-collapse"));
        session.Click(session.FindById("ctx-collapse")!);
        Assert.Null(store.ContextMenu.Peek());
        Assert.True(store.IsCollapsed("app:11020"));
        // Collapsed parent stays visible with aggregate memory; child rows disappear.
        var collapsed = session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020" && e.GetAttribute("data-app-parent") == "true");
        Assert.Equal("true", collapsed.GetAttribute("data-collapsed"));
        Assert.DoesNotContain(session.Descendants(), e => e.GetAttribute("data-process-id") == "12040");

        // Right click again opens menu; clicking outside closes it without triggering a row action.
        session.RightClick(collapsed);
        Assert.NotNull(session.FindById("context-menu"));
        session.ClickAt(6, 6);
        Assert.Null(store.ContextMenu.Peek());
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ContextMenu_OnCategoryGroup_OffersCollapseButNoKill()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
        var bgGroup = session.FindByAttribute("data-group", "group:bg");
        Assert.NotNull(bgGroup);
        session.RightClick(bgGroup!);
        Assert.NotNull(session.FindById("context-menu"));
        Assert.NotNull(session.FindById("ctx-collapse"));
        Assert.Null(session.FindById("ctx-kill-all"));
        Assert.Null(session.FindById("ctx-kill"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void LanguageSwitch_FromSettings_UpdatesUiImmediately_AndPersistsUntilChanged()
    {
        try
        {
            Loc.Set(AppLanguage.ZhHans);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            using var session = HeadlessSession.Start(store, AwamPage.Settings, light: true, frames: 6);
            Assert.Equal(AppLanguage.ZhHans, store.Language);
            Assert.Equal("设置", Loc.T("设置"));

            session.Click(session.FindById("settings-language-en")!);
            Assert.Equal(AppLanguage.English, store.Language);
            Assert.Equal("Settings", Loc.T("设置"));
            Assert.Equal("Language & Region", Loc.T("语言与区域"));
            Assert.Equal("English", Localizer.LanguageName(AppLanguage.English));

            session.Click(session.FindById("settings-language-ko")!);
            Assert.Equal(AppLanguage.Korean, store.Language);
            Assert.Equal("설정", Loc.T("设置"));
            Assert.Equal("언어 및 지역", Loc.T("语言与区域"));
            Assert.Equal("한국어", Localizer.LanguageName(AppLanguage.Korean));

            // Reset UI defaults returns the UI language to Simplified Chinese.
            store.ResetUiDefaults();
            session.Settle(3);
            Assert.Equal(AppLanguage.ZhHans, store.Language);
            Assert.Equal("设置", Loc.T("设置"));
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            Loc.Set(AppLanguage.ZhHans);
        }
    }
}
