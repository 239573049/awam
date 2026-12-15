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
                desktop.MainWindow = new Window(new WindowOptions
                {
                    Title = "Awam · Awa Task Manager — Argus 复刻验证（AwAUI）",
                    Size = new Size(1340, 800),
                })
                {
                    Content = new AwamApp(_store, autoStart: _autoStart),
                };
                break;
            case SingleViewApplicationLifetime singleView:
                singleView.MainView = new AwamApp(_store, autoStart: _autoStart);
                break;
        }
    }
}
