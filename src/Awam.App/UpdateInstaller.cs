using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Awam.Core;
using AwAUI.UI;

namespace Awam.App;

/// <summary>Applies a downloaded single-file NativeAOT update after the current process exits via a hidden PowerShell helper.</summary>
public static class UpdateInstaller
{
    public static string? ApplyAndRestart(string downloadedExe)
    {
        string current = Environment.ProcessPath ?? string.Empty;
        if (string.IsNullOrEmpty(downloadedExe) || !File.Exists(downloadedExe))
            return Loc.T("下载的更新文件不存在。");
        if (string.IsNullOrEmpty(current) || !File.Exists(current))
            return Loc.T("无法确定当前可执行文件路径。");
        try
        {
            string dir = Path.GetDirectoryName(current)!;
            string probe = Path.Combine(dir, ".awam-write-test-" + Guid.NewGuid().ToString("N"));
            using (File.Create(probe)) { }
            File.Delete(probe);
        }
        catch
        {
            return Loc.T("当前程序目录不可写，请打开发布页面手动下载替换。");
        }

        try
        {
            string lang = Loc.Current == AppLanguage.English ? "en" : Loc.Current == AppLanguage.Korean ? "ko" : "zh";
            string src = downloadedExe.Replace("'", "''");
            string dst = current.Replace("'", "''");
            string script =
                "Start-Sleep -Seconds 2; " +
                "$p = Get-Process -Id " + Environment.ProcessId + " -ErrorAction SilentlyContinue; " +
                "if ($p) { $p.WaitForExit(8000) | Out-Null }; " +
                "Copy-Item -LiteralPath '" + src + "' -Destination '" + dst + "' -Force; " +
                "Start-Process -FilePath '" + dst + "' -ArgumentList '--lang " + lang + "'";
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -WindowStyle Hidden -EncodedCommand " + encoded)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            });
            Application.Current?.Lifetime?.Shutdown(0);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}
