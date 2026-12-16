using System;
using System.IO;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Awam.App;

internal static class LoginStartup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Label = "app.awam.login";
    static string AgentPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "LaunchAgents", Label + ".plist");
    static string AutostartPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".config", "autostart", Label + ".desktop");

    public static bool IsEnabled()
    {
        if (OperatingSystem.IsWindows())
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Awam") is string;
        }
        if (OperatingSystem.IsMacOS()) return File.Exists(AgentPath);
        return OperatingSystem.IsLinux() && File.Exists(AutostartPath);
    }

    public static void SetEnabled(bool enabled)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException();
        if (enabled && Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException();
        if (OperatingSystem.IsWindows())
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) key.SetValue("Awam", $"\"{exe}\"");
            else key.DeleteValue("Awam", false);
            return;
        }
        if (OperatingSystem.IsLinux())
        {
            string desktop = AutostartPath;
            if (!enabled)
            {
                if (File.Exists(desktop)) File.Delete(desktop);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(desktop)!);
            string escaped = exe.Replace("\\", "\\\\").Replace("\"", "\\\"");
            File.WriteAllText(desktop,
                "[Desktop Entry]\nType=Application\nName=Awam\nComment=Awa Task Manager\n" +
                $"Exec=\"{escaped}\"\nTerminal=false\nX-GNOME-Autostart-enabled=true\n");
            return;
        }
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        var path = AgentPath;
        if (!enabled)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var plist = new XElement("plist", new XAttribute("version", "1.0"),
            new XElement("dict", new XElement("key", "Label"), new XElement("string", Label),
                new XElement("key", "ProgramArguments"), new XElement("array", new XElement("string", exe)),
                new XElement("key", "RunAtLoad"), new XElement("true")));
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            plist.Save(temp);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }
}
