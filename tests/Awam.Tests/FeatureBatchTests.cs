using System;
using System.IO;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI.Platform;

namespace Awam.Tests;

public class FeatureBatchTests
{
    [Fact]
    public void ProcessRules_NormalizeSerializeRoundTrip_AndMatchByExeName()
    {
        Assert.Equal("chrome.exe", ProcessRule.NormalizeImage(@"C:\Program Files\Google\Chrome\chrome.exe"));
        Assert.Equal("notepad.exe", ProcessRule.NormalizeImage("Notepad"));
        var rule = new ProcessRule("chrome.exe", 0x40, true);
        string text = rule.Serialize();
        Assert.Equal("chrome.exe|64|1", text);
        Assert.True(ProcessRule.TryParse(text, out var parsed));
        Assert.NotNull(parsed);
        Assert.Equal(rule, parsed);
        Assert.True(ProcessRule.TryParse("chrome.exe||1", out var ecoOnly));
        Assert.Null(ecoOnly!.PriorityClass);
        Assert.True(ecoOnly.EfficiencyMode);
        Assert.False(ProcessRule.TryParse("bad", out _));
        Assert.False(ProcessRule.TryParse("chrome.exe||", out _));

        var meta = new ProcessMetadata("chrome.exe", "Google Chrome", "", 0);
        var process = new ProcessInfo(4242, 0, 1, "chrome.exe", meta, ProcessCategory.Application, 0, 0, 0, 0, 0, 1, 0, 0x20, 123);
        Assert.True(rule.Matches(process));
        Assert.False(new ProcessRule("msedge.exe", null, true).Matches(process));
    }

    [Fact]
    public void Store_RulesPersistToPreferences_AndUiCreatesAndRemovesThem()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-rules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "preferences.txt");
            var prefs = UserPreferences.Load(path);
            using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
            store.AttachPreferences(prefs);
            using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);

            var edgeParent = session.Descendants().First(e => e.GetAttribute("data-app-parent") == "true" && e.GetAttribute("data-process-id") == "11020");
            session.RightClick(edgeParent);
            Assert.NotNull(session.FindById("ctx-rule-priority"));
            session.Click(session.FindById("ctx-rule-priority")!);
            Assert.NotNull(session.FindById("ctx-rule-priority-low"));
            session.Click(session.FindById("ctx-rule-priority-low")!);
            Assert.Single(store.Rules);
            var rule = store.Rules[0];
            Assert.EndsWith(".exe", rule.NormalizedImage);
            Assert.Equal(0x40u, rule.PriorityClass);
            Assert.True(File.Exists(path));
            var reloaded = UserPreferences.Load(path);
            Assert.Single(reloaded.Rules);
            Assert.Equal(rule, reloaded.Rules[0]);

            session.RightClick(session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020" && e.GetAttribute("data-app-parent") == "true"));
            session.Click(session.FindById("ctx-rule-eco")!);
            Assert.True(store.Rules[0].EfficiencyMode);
            Assert.Equal(0x40u, store.Rules[0].PriorityClass);

            store.SetRuleEfficiency(store.Snapshot.Peek().FindProcess(11020)!.Value, false);
            Assert.Null(store.Rules[0].EfficiencyMode);
            store.RemoveRule(store.Rules[0].ImageName);
            Assert.Empty(store.Rules);
            Assert.Empty(UserPreferences.Load(path).Rules);
            Assert.Equal(0, session.ErrorCount);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void MultiSelection_RealModifiedClicks_ShowSelectionBar_AndBatchConfirmOpens()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 5);
        var edge = session.Descendants().First(e => e.GetAttribute("data-process-id") == "11020");
        var chrome = session.Descendants().First(e => e.GetAttribute("data-process-id") == "12120");

        session.Click(edge);
        Assert.Equal(11020, store.SelectedPid.Peek());
        session.ClickWithModifiers(chrome, KeyModifiers.Control);
        Assert.Equal(2, store.SelectedCount);
        Assert.True(store.IsProcessSelected(11020));
        Assert.True(store.IsProcessSelected(12120));
        Assert.NotNull(session.FindById("selection-bar"));
        Assert.NotNull(session.FindById("batch-priority-high"));
        Assert.NotNull(session.FindById("batch-eco-on"));
        Assert.NotNull(session.FindById("batch-clear"));

        session.Click(session.FindById("kill-selected")!);
        Assert.NotNull(store.Pending.Peek());
        store.DismissPending();
        session.Settle(2);

        session.Click(session.FindById("batch-priority-high")!);
        Assert.NotNull(store.Pending.Peek());
        store.DismissPending();
        session.Settle(2);

        session.Click(session.FindById("batch-clear")!);
        Assert.Equal(0, store.SelectedCount);
        Assert.Null(session.FindById("selection-bar"));
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void GlobalHotkeyToggle_UsesShowPathWithoutHostWindow()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        int before = store.ShowWindowRequests;
        store.ToggleMainWindowVisibility();
        Assert.Equal(before + 1, store.ShowWindowRequests);
    }
}
