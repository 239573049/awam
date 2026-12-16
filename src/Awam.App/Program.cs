using System;
using System.Collections.Generic;
using Awam.Core;
using AwAUI;
using AwAUI.Desktop;
using AwAUI.Platform;
using AwAUI.Themes.Fluent;
using AwAUI.UI;

namespace Awam.App;

public static class Program
{
    public static int Main(string[] args)
    {
        // Software rendering is the default: it enables Windows ClearType LCD glyphs on the main window and uses
        // substantially less resident memory than the D3D11 path for this mostly-text UI. --gpu opts into D3D11.
        bool preferGpu = Array.IndexOf(args, "--gpu") >= 0 && Array.IndexOf(args, "--software") < 0;
        bool demo = Array.IndexOf(args, "--demo") >= 0;
        bool noHistory = Array.IndexOf(args, "--no-history") >= 0;
        using var singleInstance = new SingleInstanceGuard("Awam.SingleInstance.v1");
        if (!singleInstance.IsOwner) return 0;
        var preferences = UserPreferences.Load();
        if (OptionValue(args, "--lang") is { } langText && Localizer.TryParseLanguage(langText, out var language))
        {
            preferences.Language = language;
            Loc.Set(language);
        }
        else
        {
            Loc.Set(preferences.Language);
        }
        var store = AwamStore.CreateDefault(demo, primeDemoSnapshot: demo, enablePersistence: !noHistory);
        store.AttachPreferences(preferences);
        singleInstance.StartListening(() => store.ShowMainWindow());

        var builder = AwAppBuilder.Create().UsePlatformDetect();
        if (preferGpu) builder.UseGpuRenderer(true); else builder.UseSoftwareRenderer();
        var hosts = new List<UIHost>(2);
        builder
            // Bounded render caches for a long-running, mostly-text monitor (AwAUI perf guide §8): the GPU budget
            // only applies with --gpu; glyph/raster limits keep CJK + process-icon caches from growing unbounded.
            .UseRenderCacheOptions(static cache =>
            {
                cache.MaxGpuResourceBytes = 32L << 20;
                cache.MaxRasterImageCacheBytes = 16L << 20;
                cache.MaxGlyphCacheBytes = 6L << 20;
            })
            .UseDefaultTextEngine().ConfigureHost((host, ctx) =>
            {
                host.UseFluentTheme();
                ArcDesign.Attach(host.Root, store);
                store.AttachPlatform(ctx.Platform);
                if (store.StartHidden.Peek()) ctx.Platform.Dispatcher.Post(store.ApplyStartupVisibility);
                hosts.Add(host);
            });
        store.TrimRenderMemory = aggressive =>
        {
            for (int i = 0; i < hosts.Count; i++)
            {
                try { hosts[i].TrimMemory(aggressive); } catch { /* host may be closing */ }
            }
        };

        return builder.RunApplication(new AwamDesktopApplication(store), args);
    }

    static string? OptionValue(string[] args, string flag)
    {
        int index = Array.IndexOf(args, flag);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}

public sealed class AwamDesktopApplication : Application
{
    readonly AwamStore _store;
    readonly bool _autoStart;
    TrayCardHost? _cardHost;

    public AwamDesktopApplication(AwamStore store, bool autoStart = true)
    {
        _store = store;
        _autoStart = autoStart;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        switch (Lifetime)
        {
            case DesktopApplicationLifetime desktop:
                // Manual without Position lets AwAUI center the window on the monitor using its actual DPI-aware
                // working area (its CenterScreen path double-applies DPI scaling and can go off-screen at 125%).
                // Taller default workspace (1280x840 logical): shows the overview strip and more process rows,
                // while remaining comfortable on 1440p/1080p displays at 125%/150% scaling.
                var window = new Window(new WindowOptions
                {
                    Title = Loc.T("Awam · Awa Task Manager — Argus 复刻验证（AwAUI）"),
                    Size = new Size(1280, 840),
                    MinWidth = 920,
                    MinHeight = 640,
                    Icon = AppIcon.WindowBitmap,
                    Decorations = WindowDecorations.None,
                    StartupLocation = WindowStartupLocation.Manual,
                    TextAntialiasing = TextAntialiasingMode.Auto,
                });
                _store.HostWindow = window;
                window.Topmost = _store.IsTopmost.Peek();
                _cardHost = new TrayCardHost(_store);
                _store.AttachTrayCardHost(_cardHost);
                _store.IsMaximized.Value = window.WindowState == WindowState.Maximized;
                window.StateChanged += w =>
                {
                    _store.IsMaximized.Value = w.WindowState == WindowState.Maximized;
                    _store.SetMainWindowBackground(!w.IsVisible || w.WindowState == WindowState.Minimized);
                    // Minimized: charts stop and render caches are released; restored: chart tickers resume.
                    if (w.WindowState == WindowState.Minimized) _store.TrimRenderMemory?.Invoke(true);
                    else ChartMotionTicker.WakeAll();
                };
                window.Activated += _ =>
                {
                    if (window.IsVisible) MacDock.SetMenuBarOnly(false);
                    _store.SetMainWindowBackground(false);
                    ChartMotionTicker.WakeAll();
                };
                window.ClosingRequested += e =>
                {
                    if (e.Reason == WindowCloseReason.UserClosing && _store.TryBackgroundOnClose())
                    {
                        e.Cancel = true;
                        return;
                    }
                    _store.HideTrayCard();
                    _cardHost?.CloseWindow();
                };
                window.Closed += _ =>
                {
                    if (Lifetime is DesktopApplicationLifetime desktopLifetime)
                        desktopLifetime.Shutdown(0);
                };
                window.Content = new AwamApp(_store, autoStart: _autoStart);
                desktop.MainWindow = window;
                break;
            case SingleViewApplicationLifetime singleView:
                singleView.MainView = new AwamApp(_store, autoStart: _autoStart);
                break;
        }
    }

    public override void OnExit(int exitCode)
    {
        if (_cardHost is not null)
        {
            _store.DetachTrayCardHost(_cardHost);
            _cardHost.CloseWindow();
        }
        _store.Dispose();
        base.OnExit(exitCode);
    }
}
