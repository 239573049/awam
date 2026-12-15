using System;
using System.Globalization;
using System.IO;
using System.Threading;
using Awam.App;
using Awam.Core;
using AwAUI;
using AwAUI.Headless;
using AwAUI.Imaging;
using AwAUI.Platform;
using AwAUI.Render;
using AwAUI.Text;
using AwAUI.Themes.Fluent;
using AwAUI.UI;

namespace Awam.Preview;

/// <summary>Deterministic headless renderer for Awam screens (used for visual checks and documentation screenshots).</summary>
public static class Program
{
    public static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

        string output = Option("--out") ?? @"artifacts\awam.png";
        string pageText = Option("--page") ?? "processes";
        bool live = Has("--live");
        bool light = Has("--light") || Option("--theme") == "light";
        int width = Dimension("--width", 1600);
        int height = Dimension("--height", 1000);
        double scale = 1.0;
        int frames = Dimension("--frames", 6);

        var page = Enum.TryParse<AwamPage>(pageText, ignoreCase: true, out var parsed) ? parsed : AwamPage.Processes;
        var store = AwamStore.CreateDefault(demo: !live, primeDemoSnapshot: !live);
        store.Page.Value = page;
        store.IsLight.Value = light;
        if (Option("--select") is { } selectText && int.TryParse(selectText, out int pid)) store.SelectedPid.Value = pid;
        if (Option("--perf") is { } perfText && int.TryParse(perfText, out int device)) store.PerformanceDevice.Value = device;

        var application = new AwamDesktopApplication(store, autoStart: false);
        var platform = new HeadlessPlatform { DefaultScale = scale };
        var window = (HeadlessWindow)platform.CreateWindow(new WindowOptions
        {
            Title = "Awam · Awa Task Manager",
            Size = new Size(width, height),
        });
        using var renderer = new SoftwareRenderBackend();
        var clock = new ManualUIClock();
        int errorCount = 0;
        int warningCount = 0;

        var lifetime = new SingleViewApplicationLifetime(window, platform, renderer, CreateTextEngine())
        {
            HostConfiguring = host =>
            {
                host.Root.Clock = clock;
                host.Root.Diagnostic += d =>
                {
                    Console.Error.WriteLine(d.ToString());
                    if (d.Severity == DiagnosticSeverity.Error) errorCount++;
                    else if (d.Severity == DiagnosticSeverity.Warning) warningCount++;
                };
                host.UseFluentTheme();
            },
        };

        using var session = lifetime.Attach(application, args);
        for (int i = 0; i < frames; i++)
        {
            // Pages backed by async system catalogs (services, startup, connections) need a short wall-clock slice
            // so their background Task.Run completes and posts results back before the final frame is captured.
            if (page is AwamPage.Services or AwamPage.Startup or AwamPage.Connections) Thread.Sleep(45);
            clock.Advance(platform.FrameInterval);
            platform.RunFrame();
        }

        var framebuffer = window.Framebuffer ?? throw new InvalidOperationException("No frame was rendered.");
        string fullOutput = Path.GetFullPath(output);
        Directory.CreateDirectory(Path.GetDirectoryName(fullOutput)!);
        PngCodec.Save(framebuffer, fullOutput);
        Console.WriteLine($"Wrote {fullOutput} ({framebuffer.Width}x{framebuffer.Height}, page={page}, live={live}, light={light}, warnings={warningCount}, errors={errorCount})");
        return errorCount == 0 ? 0 : 1;

        bool Has(string flag) => Array.IndexOf(args, flag) >= 0;
        string? Option(string flag)
        {
            int i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
        }
        int Dimension(string flag, int fallback) =>
            Option(flag) is { } text && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int v) && v is >= 1 and <= 4096 ? v : fallback;
    }

    static TextEngine CreateTextEngine()
    {
        var fonts = new FontCollection { SystemFonts = SystemFonts.Default };
        string? fontFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "msyh.ttc");
        if (File.Exists(fontFile))
        {
            try { fonts.RegisterFile(fontFile); } catch { }
        }
        foreach (string generic in new[] { "sans-serif", "system-ui", "ui-sans-serif", "serif" })
            fonts.SetGenericFamily(generic, "Microsoft YaHei UI");
        foreach (string generic in new[] { "monospace", "ui-monospace" })
            fonts.SetGenericFamily(generic, "Consolas");
        return new DefaultTextEngine(fonts);
    }
}
