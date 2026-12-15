using System;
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
        bool preferGpu = Array.IndexOf(args, "--software") < 0;
        bool demo = Array.IndexOf(args, "--demo") >= 0;
        bool noHistory = Array.IndexOf(args, "--no-history") >= 0;
        var store = AwamStore.CreateDefault(demo, primeDemoSnapshot: demo, enablePersistence: !noHistory);

        var builder = AwAppBuilder.Create()
            .UsePlatformDetect()
            .UseGpuRenderer(preferGpu)
            .UseDefaultTextEngine()
            .ConfigureHost(host => host.UseFluentTheme());

        return builder.RunApplication(new AwamDesktopApplication(store), args);
    }
}

public sealed class AwamDesktopApplication : Application
{
    readonly AwamStore _store;
    readonly bool _autoStart;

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
                // 1260x700 logical also fits a 1366x768 work area while remaining comfortable at 125%/150%.
                var window = new Window(new WindowOptions
                {
                    Title = "Awam · Awa Task Manager — Argus 复刻验证（AwAUI）",
                    Size = new Size(1260, 700),
                    MinWidth = 920,
                    MinHeight = 600,
                    Decorations = WindowDecorations.None,
                    StartupLocation = WindowStartupLocation.Manual,
                });
                _store.HostWindow = window;
                _store.IsMaximized.Value = window.WindowState == WindowState.Maximized;
                window.StateChanged += w => _store.IsMaximized.Value = w.WindowState == WindowState.Maximized;
                window.Content = new AwamApp(_store, autoStart: _autoStart);
                desktop.MainWindow = window;
                break;
            case SingleViewApplicationLifetime singleView:
                singleView.MainView = new AwamApp(_store, autoStart: _autoStart);
                break;
        }
    }
}
