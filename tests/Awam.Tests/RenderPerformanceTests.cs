using System;
using System.Globalization;
using System.Linq;
using Awam.App;
using Awam.Core;
using AwAUI;
using AwAUI.UI;

namespace Awam.Tests;

/// <summary>Guards for the AwAUI high-performance guide: windowed long tables, cached chart geometry, idle tickers.</summary>
public class RenderPerformanceTests
{
    static MonitorSnapshot LargeSnapshot(int count)
    {
        var meta = ProcessCatalog.Get("worker");
        var processes = new ProcessInfo[count];
        for (int i = 0; i < count; i++)
        {
            int pid = 1000 + i;
            // Strictly decreasing CPU so the default list sort is deterministic: row i == pid 1000 + i.
            processes[i] = new ProcessInfo(pid, 0, 1, "worker", meta, ProcessCategory.Application, 90 - i * 0.25,
                64L << 20, 60L << 20, 0, 0, 4, 10, 0x20, i, 0, 48L << 20);
        }
        return new MonitorSnapshot
        {
            IsEmpty = false,
            Timestamp = DateTimeOffset.UtcNow,
            Processes = processes,
            TotalProcesses = count,
            MemoryTotalBytes = 32L << 30,
        };
    }

    static Element[] RenderedRows(HeadlessSession session) =>
        session.Descendants().Where(e => e.GetAttribute("data-process-id") is not null).ToArray();

    [Fact]
    public void ProcessTable_Over100Rows_RendersOnlyTheScrollWindow_WithExactScrollHeight()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 4);
        store.SetViewMode(ProcessViewMode.List);
        store.SetSort(ProcessSortColumn.Cpu);
        if (!store.SortDescending.Peek()) store.SetSort(ProcessSortColumn.Cpu);
        store.Snapshot.Value = LargeSnapshot(300);
        session.Settle(6);

        var body = session.Descendants().First(e => e.GetAttribute("data-row-count") == "300");
        Assert.NotNull(body.GetAttribute("data-window"));
        var rows = RenderedRows(session);
        Assert.InRange(rows.Length, 10, 120); // only the viewport + overscan, not 300

        // Fixed row pitch keeps the spacer math exact (CSS .table-card .trow must stay at RowPitch).
        Assert.Equal(ProcessPage.RowPitch, rows[1].BoundingRect.Top - rows[0].BoundingRect.Top, 0.5f);
        var scroll = body.ScrollController!;
        Assert.Equal(300 * ProcessPage.RowPitch, scroll.ContentSize.Height, 1.0);

        // Scrolling to the middle rebuilds the window around the new offset.
        scroll.JumpTo(0, 150 * ProcessPage.RowPitch);
        session.Settle(6);
        var scrolled = RenderedRows(session);
        Assert.Contains(scrolled, e => e.GetAttribute("data-process-id") == "1150");
        Assert.DoesNotContain(scrolled, e => e.GetAttribute("data-process-id") == "1000");
        Assert.Equal(300 * ProcessPage.RowPitch, scroll.ContentSize.Height, 1.0);
        var row150 = scrolled.First(e => e.GetAttribute("data-process-id") == "1150");
        var rect = row150.GetBoundingClientRect();
        var viewport = body.GetBoundingClientRect();
        Assert.InRange(rect.Top, viewport.Top - 1, viewport.Top + ProcessPage.RowPitch + 1);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void ProcessTable_AtOrBelowThreshold_RendersEveryRow()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 4);
        store.SetViewMode(ProcessViewMode.List);
        store.Snapshot.Value = LargeSnapshot(ProcessPage.VirtualizeThreshold);
        session.Settle(6);
        Assert.Equal(ProcessPage.VirtualizeThreshold, RenderedRows(session).Length);
        Assert.DoesNotContain(session.Descendants(), e => e.GetAttribute("data-window") is not null);
    }

    [Fact]
    public void ChartGeometry_IsReusedAcrossFrames_AndRebuiltOnlyWhenDataChanges()
    {
        var cache = new ChartPaintCache();
        var plot = new Rect(0, 0, 200, 60);
        float[] values = [10, 20, 30, 25, 40, 35];
        var geometry = cache.Series(0);
        Assert.True(geometry.Ensure(values, plot, 100f, true, true, extend: true));
        var line = geometry.Line;
        var area = geometry.Area;
        Assert.NotNull(line);
        Assert.NotNull(area);

        // Same inputs (every animation frame): identical path instances, no rebuild.
        Assert.True(geometry.Ensure(values, plot, 100f, true, true, extend: true));
        Assert.Same(line, geometry.Line);
        Assert.Same(area, geometry.Area);
        var paint = geometry.AreaPaint(plot, Color.Parse("#338ced"), 0.3f, 0f);
        Assert.Equal(paint, geometry.AreaPaint(plot, Color.Parse("#338ced"), 0.3f, 0f));

        // New sample array (1 Hz) or a resize rebuilds.
        float[] next = [20, 30, 25, 40, 35, 50];
        Assert.True(geometry.Ensure(next, plot, 100f, true, true, extend: true));
        Assert.NotSame(line, geometry.Line);
        var resized = geometry.Line;
        Assert.True(geometry.Ensure(next, new Rect(0, 0, 320, 60), 100f, true, true, extend: true));
        Assert.NotSame(resized, geometry.Line);

        // The scroll extension overscans one plot width so a 100% translate still reaches the right edge.
        Assert.True(geometry.Line!.Bounds.Right >= 320 + 318);

        // All-NaN data reports no geometry.
        Assert.False(cache.Series(1).Ensure([float.NaN, float.NaN], plot, 100f, true, true, extend: false));

        // The grid display list is recorded once per size/palette.
        var grid = cache.Grid(plot, ChartPalette.Dark);
        Assert.Same(grid, cache.Grid(plot, ChartPalette.Dark));
        Assert.NotSame(grid, cache.Grid(plot, ChartPalette.Light));
    }

    [Fact]
    public void ChartTicker_ReleasesItsTimer_WhenNothingShouldAnimate()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Performance, light: true, frames: 4);
        bool visible = true;
        using var ticker = new ChartMotionTicker(() => visible);
        ticker.Begin(session.Host.Root);
        session.Settle(4);
        Assert.False(ticker.IsAnimating); // nothing tracked: the first tick releases the timer

        ticker.Begin(session.Host.Root); // components call Begin, then Track while building
        ticker.Track();
        Assert.True(ticker.IsAnimating);
        session.Settle(2);
        Assert.True(ticker.IsAnimating);

        visible = false; // window hidden / minimized
        session.Settle(4);
        Assert.False(ticker.IsAnimating);
        session.Settle(10);
        Assert.False(ticker.IsAnimating); // no idle polling

        visible = true;
        ChartMotionTicker.WakeAll(); // window shown / restored
        Assert.True(ticker.IsAnimating);
        Assert.Equal(0, session.ErrorCount);
        _ = CultureInfo.InvariantCulture;
    }
}

public class NavIndicatorTests
{
    [Fact]
    public void TabSwitch_SlidesIndicator_WithoutRebuilds_AndStopsWhenSettled()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
        Element Indicator() => session.FindById("nav-indicator")!;
        Element Tab(string id) => session.FindById(id)!;

        // Placed under the active tab on first layout, without animating.
        var start = Indicator().GetBoundingClientRect();
        var processes = Tab("nav-processes").BoundingRect;
        Assert.Equal(processes.Left, start.Left, 1.0);
        Assert.Equal(processes.Width, start.Width, 1.0);

        session.Click(Tab("nav-history"));
        var target = Tab("nav-history").BoundingRect;
        var mid = Indicator().GetBoundingClientRect();
        Assert.True(mid.Left > processes.Left + 1 && mid.Left < target.Left - 1,
            $"expected the indicator mid-slide between {processes.Left} and {target.Left}, got {mid.Left}");

        session.Settle(40); // ~0.65 s
        var end = Indicator().GetBoundingClientRect();
        Assert.Equal(target.Left, end.Left, 1.0);
        Assert.Equal(target.Width, end.Width, 1.0);
        Assert.Equal(0, session.ErrorCount);
    }

    [Fact]
    public void TabSwitch_WithReducedMotion_JumpsImmediately()
    {
        using var store = AwamStore.CreateDefault(demo: true, primeDemoSnapshot: true);
        store.SetReduceMotion(true);
        using var session = HeadlessSession.Start(store, AwamPage.Processes, light: true, frames: 6);
        session.Click(session.FindById("nav-history")!);
        var end = session.FindById("nav-indicator")!.GetBoundingClientRect();
        Assert.Equal(session.FindById("nav-history")!.BoundingRect.Left, end.Left, 1.0);
    }
}
