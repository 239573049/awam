using System;
using System.IO;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI.Platform;
using AwAUI.UI;

namespace Awam.Tests;

public class FeatureParityTests
{
    [Fact]
    public void ProcessRules_NormalizeSerializeParseAndMatch()
    {
        Assert.Equal("chrome.exe", ProcessRule.NormalizeImage(@"C:\Program Files\Chrome\Chrome.EXE"));
        Assert.Equal("node.exe", ProcessRule.NormalizeImage("node"));
        var rule = new ProcessRule("chrome.exe", 0x40, true);
        Assert.Equal("chrome.exe|64|1", rule.Serialize());
        Assert.True(ProcessRule.TryParse("chrome.exe|64|1", out var parsed));
        Assert.Equal(rule, parsed);
        Assert.False(ProcessRule.TryParse("broken", out _));
        Assert.False(ProcessRule.TryParse("chrome.exe||", out _));
        Assert.Equal("chrome.exe", ProcessRule.NormalizeImage("  \"chrome.exe\"  "));

        var info = new ProcessInfo(9999, 0, 1, "node.exe", new ProcessMetadata("node.exe", "Node.js", "", 0),
            ProcessCategory.Background, 0, 0, 0, 0, 0, 1, 0, 0, 0);
        Assert.True(new ProcessRule("node.exe", 0x20, null).Matches(info));
        Assert.False(new ProcessRule("chrome.exe", 0x20, null).Matches(info));
    }

    [Fact]
    public void UserPreferences_RoundTripsProcessRules()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-rules-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "preferences.txt");
        try
        {
            var prefs = UserPreferences.Load(path);
            prefs.Rules.Add(new ProcessRule("chrome.exe", 0x40, null));
            prefs.Rules.Add(new ProcessRule("msedge.exe", null, true));
            prefs.Rules.Add(new ProcessRule("code.exe", 0x80, true));
            prefs.Save();
            var loaded = UserPreferences.Load(path);
            Assert.Equal(3, loaded.Rules.Count);
            Assert.Equal(new ProcessRule("chrome.exe", 0x40, null), loaded.Rules.Single(r => r.ImageName == "chrome.exe"));
            Assert.Equal(new ProcessRule("msedge.exe", null, true), loaded.Rules.Single(r => r.ImageName == "msedge.exe"));
            Assert.Equal(new ProcessRule("code.exe", 0x80, true), loaded.Rules.Single(r => r.ImageName == "code.exe"));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void Store_MultiSelection_TogglesRangesClearsAndPrunes()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var snapshot = store.Snapshot.Peek();
        var pids = snapshot.Processes.Where(p => p.Pid > 4).Select(p => p.Pid).Take(4).ToArray();
        Assert.True(pids.Length >= 4);
        store.SelectProcess(pids[0]);
        Assert.Equal(pids[0], store.SelectedPid.Peek());
        Assert.Equal(1, store.SelectedCount);
        store.ToggleMultiSelection(pids[1]);
        store.ToggleMultiSelection(pids[2]);
        Assert.Equal(3, store.SelectedCount);
        Assert.True(store.IsProcessSelected(pids[0]) && store.IsProcessSelected(pids[1]) && store.IsProcessSelected(pids[2]));
        store.ToggleMultiSelection(pids[2]);
        Assert.Equal(2, store.SelectedCount);
        Assert.NotEqual(pids[2], store.SelectedPid.Peek());
        Assert.True(store.IsProcessSelected(store.SelectedPid.Peek()));
        store.ClearSelection();
        Assert.Equal(0, store.SelectedCount);
        Assert.Equal(0, store.SelectedPid.Peek());

        // Plain click toggles single selection; second click clears it (legacy behavior preserved).
        store.SelectProcess(pids[0]);
        store.SelectProcess(pids[0]);
        Assert.Equal(0, store.SelectedPid.Peek());
        Assert.Equal(0, store.SelectedCount);
    }

    [Fact]
    public void Store_ProcessRules_MergePreserveAndRemoveFields()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var process = store.Snapshot.Peek().Processes.First(p => p.Pid > 4);
        string image = ProcessRule.ImageKey(process);
        Assert.NotEmpty(image);
        store.SetRulePriority(process, 0x40);
        Assert.Single(store.Rules);
        Assert.Equal(0x40u, store.FindRule(process)!.PriorityClass);
        Assert.Null(store.FindRule(process)!.EfficiencyMode);
        store.SetRuleEfficiency(process, true);
        Assert.Single(store.Rules);
        Assert.Equal(0x40u, store.FindRule(process)!.PriorityClass);
        Assert.True(store.FindRule(process)!.EfficiencyMode);
        store.SetRuleEfficiency(process, false);
        Assert.Single(store.Rules);
        Assert.Equal(0x40u, store.FindRule(process)!.PriorityClass);
        Assert.Null(store.FindRule(process)!.EfficiencyMode);
        store.RemoveRule(image);
        Assert.Empty(store.Rules);
        Assert.Null(store.FindRule(process));
    }

    [Fact]
    public void Ui_MultiSelectBatchBar_AndContextRuleMenu_Work()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
        var rows = session.Descendants().Where(e => e.GetAttribute("data-process-id") is not null).Take(3).ToArray();
        Assert.True(rows.Length >= 3);
        int pid0 = int.Parse(rows[0].GetAttribute("data-process-id")!, System.Globalization.CultureInfo.InvariantCulture);
        int pid1 = int.Parse(rows[1].GetAttribute("data-process-id")!, System.Globalization.CultureInfo.InvariantCulture);
        int pid2 = int.Parse(rows[2].GetAttribute("data-process-id")!, System.Globalization.CultureInfo.InvariantCulture);

        session.Click(FindRow(session, pid0));
        Assert.Equal(1, store.SelectedCount);
        modifiedClick(session, FindRow(session, pid1), KeyModifiers.Control);
        Assert.Equal(2, store.SelectedCount);
        Assert.NotNull(session.FindById("selection-bar"));
        Assert.NotNull(session.FindById("kill-selected"));
        Assert.NotNull(session.FindById("batch-priority-normal"));
        Assert.NotNull(session.FindById("batch-eco-on"));
        session.Click(session.FindById("batch-priority-normal")!);
        Assert.NotNull(store.Pending.Peek());
        store.DismissPending();
        session.Settle(2);
        session.Click(session.FindById("batch-clear")!);
        Assert.Equal(0, store.SelectedCount);
        Assert.Null(session.FindById("selection-bar"));

        // Shift range selection from row 0 to row 2.
        session.Click(FindRow(session, pid0));
        modifiedClick(session, FindRow(session, pid2), KeyModifiers.Shift);
        Assert.True(store.SelectedCount >= 2);
        Assert.True(store.IsProcessSelected(pid0) && store.IsProcessSelected(pid2));
        store.ClearSelection();
        session.Settle(2);

        if (OperatingSystem.IsWindows())
        {
            session.RightClick(FindRow(session, pid0));
            Assert.NotNull(session.FindById("ctx-rule-priority"));
            session.Click(session.FindById("ctx-rule-priority")!);
            Assert.NotNull(session.FindById("ctx-rule-priority-high"));
            session.Click(session.FindById("ctx-rule-priority-high")!);
            var process = store.Snapshot.Peek().FindProcess(pid0)!.Value;
            Assert.Equal(0x80u, store.FindRule(process)!.PriorityClass);
            Assert.Null(session.FindById("context-menu"));

            session.RightClick(FindRow(session, pid0));
            Assert.NotNull(session.FindById("ctx-rule-eco"));
            session.Click(session.FindById("ctx-rule-eco")!);
            Assert.True(store.FindRule(process)!.EfficiencyMode);

            session.RightClick(FindRow(session, pid0));
            session.Click(session.FindById("ctx-rule-remove")!);
            Assert.Null(store.FindRule(process));

            store.SetRulePriority(process, 0x40);
            store.Page.Value = AwamPage.Settings;
            session.Settle(4);
            string image = ProcessRule.ImageKey(process);
            Assert.NotNull(session.FindById("rule-remove-" + image));
            session.Click(session.FindById("rule-remove-" + image)!);
            Assert.Empty(store.Rules);
        }
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void Ui_GlobalHotkeySurface_TogglesStoreShowRequest()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        var surface = new FakeHotkeySurface();
        store.AttachTraySurface(surface);
        int before = store.ShowWindowRequests;
        surface.RaiseHotkey();
        Assert.True(store.ShowWindowRequests > before);
        Assert.True(surface.HotkeyRegistered);
        store.Dispose();
        Assert.True(surface.Disposed);
    }

    static Element FindRow(HeadlessSession session, int pid) =>
        session.Descendants().First(e => e.GetAttribute("data-process-id") == pid.ToString(System.Globalization.CultureInfo.InvariantCulture));

    static void modifiedClick(HeadlessSession session, Element element, KeyModifiers modifiers)
    {
        var p = element.BoundingRect.Center;
        session.Window.SendPointer(new RawPointerEvent(RawPointerEventType.Move, PointerType.Mouse, 1, p, PointerButtons.None, PointerButtons.None, modifiers, TimeSpan.Zero, 0.5f, 0, 0));
        session.Window.SendPointer(new RawPointerEvent(RawPointerEventType.Down, PointerType.Mouse, 1, p, PointerButtons.Left, PointerButtons.Left, modifiers, TimeSpan.Zero, 0.5f, 0, 0));
        session.Window.SendPointer(new RawPointerEvent(RawPointerEventType.Up, PointerType.Mouse, 1, p, PointerButtons.Left, PointerButtons.None, modifiers, TimeSpan.Zero, 0.5f, 0, 0));
        session.Settle(4);
    }

    sealed class FakeHotkeySurface : ITraySurface, IGlobalHotkeySurface
    {
        public bool Disposed { get; private set; }
        public bool HotkeyRegistered => true;
        public event Action? HotkeyPressed;
        public event Action? Clicked;
        public event Action? DoubleClicked;
        public event Action<TrayAnchor>? HoverOpen;
        public event Action? HoverClose;
        public void RaiseHotkey() => HotkeyPressed?.Invoke();
        public void SetIcon(AwAUI.Graphics.Bitmap? icon) { }
        public void SetToolTip(string? toolTip) { }
        public void SetMenu(System.Collections.Generic.IReadOnlyList<TrayMenuItemModel> items) { }
        public void Dispose() => Disposed = true;
        void Touch()
        {
            _ = Clicked; _ = DoubleClicked; _ = HoverOpen; _ = HoverClose;
        }
    }
}
