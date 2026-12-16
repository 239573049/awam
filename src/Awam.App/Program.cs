using System;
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
        builder.UseDefaultTextEngine().ConfigureHost((host, ctx) =>
            {
                host.UseFluentTheme();
                ArcDesign.Attach(host.Root, store);
                store.AttachPlatform(ctx.Platform);
            });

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
                window.StateChanged += w => _store.IsMaximized.Value = w.WindowState == WindowState.Maximized;
                window.ClosingRequested += e =>
                {
                    if (e.Reason == WindowCloseReason.UserClosing && _store.CloseToTray.Peek() && !_store.ExitRequestedByTray && _store.Tray is not null)
                    {
                        e.Cancel = true;
                        _store.HideTrayCard();
                        window.Hide();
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
