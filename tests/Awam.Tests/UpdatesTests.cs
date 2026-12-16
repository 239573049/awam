using System;
using System.IO;
using System.Threading.Tasks;
using Awam.Core;

namespace Awam.Tests;

public class UpdatesTests
{
    const string ReleasesJson = """
    [
      {
        "tag_name": "v0.6.0",
        "name": "Awam 0.6.0",
        "body": "Stable notes",
        "html_url": "https://github.com/mrsealhh/awam/releases/tag/v0.6.0",
        "published_at": "2026-12-16T00:00:00Z",
        "prerelease": false,
        "draft": false,
        "assets": [
          { "name": "Awam.exe", "browser_download_url": "https://example.test/Awam.exe", "size": 1234 }
        ]
      },
      {
        "tag_name": "v0.7.0-beta.1",
        "name": "Awam 0.7 beta",
        "body": "Beta notes",
        "html_url": "https://github.com/mrsealhh/awam/releases/tag/v0.7.0-beta.1",
        "published_at": "2026-12-17T00:00:00Z",
        "prerelease": true,
        "draft": false,
        "assets": []
      }
    ]
    """;

    [Fact]
    public void CompareVersions_HandlesSemverAndPrerelease()
    {
        Assert.True(UpdateService.CompareVersions("v0.6.0", "0.5.0") > 0);
        Assert.True(UpdateService.CompareVersions("0.6.0", "v0.6.0") == 0);
        Assert.True(UpdateService.CompareVersions("0.7.0-beta.1", "0.6.0") > 0);
        Assert.True(UpdateService.CompareVersions("0.6.0", "0.7.0-beta.1") < 0);
        Assert.True(UpdateService.CompareVersions("0.7.0", "0.7.0-beta.1") > 0);
    }

    [Fact]
    public void ParseLatestRelease_RespectsPrereleasePreference_AndFindsAsset()
    {
        var stable = UpdateService.ParseLatestRelease(ReleasesJson, allowPrerelease: false);
        Assert.NotNull(stable);
        Assert.Equal("v0.6.0", stable!.Tag);
        Assert.Equal("Awam.exe", stable.AssetName);
        Assert.Equal("https://example.test/Awam.exe", stable.AssetUrl);
        Assert.Equal(1234, stable.AssetSize);

        var newest = UpdateService.ParseLatestRelease(ReleasesJson, allowPrerelease: true);
        Assert.NotNull(newest);
        Assert.Equal("v0.7.0-beta.1", newest!.Tag);
        Assert.Null(newest.AssetUrl);
    }

    [Fact]
    public async Task CheckAsync_UsesHttpResponse_AndReportsNewerRelease()
    {
        Task<string> Fetch(string url, System.Threading.CancellationToken ct) => Task.FromResult(ReleasesJson);
        var result = await UpdateService.CheckAsync("0.5.0", allowPrerelease: false, apiUrl: "https://example.test/releases", fetchText: Fetch);
        Assert.True(result.Success);
        Assert.False(result.UpToDate);
        Assert.Equal("v0.6.0", result.Release!.Tag);

        var upToDate = await UpdateService.CheckAsync("0.6.0", allowPrerelease: false, apiUrl: "https://example.test/releases", fetchText: Fetch);
        Assert.True(upToDate.Success);
        Assert.True(upToDate.UpToDate);
        Assert.Null(upToDate.Release);
    }

    [Fact]
    public void UserPreferences_RoundTrip_AllFields()
    {
        string dir = Path.Combine(Path.GetTempPath(), "awam-prefs-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "preferences.txt");
        try
        {
            var prefs = UserPreferences.Load(path);
            Assert.Equal(AppLanguage.ZhHans, prefs.Language);
            Assert.True(prefs.AutoUpdate);
            Assert.True(prefs.AllowPrerelease);
            Assert.True(prefs.CloseToTray);
            prefs.Language = AppLanguage.Korean;
            prefs.IsLight = false;
            prefs.AutoUpdate = false;
            prefs.AllowPrerelease = false;
            prefs.CloseToTray = false;
            prefs.Save();

            var loaded = UserPreferences.Load(path);
            Assert.Equal(AppLanguage.Korean, loaded.Language);
            Assert.False(loaded.IsLight);
            Assert.False(loaded.AutoUpdate);
            Assert.False(loaded.AllowPrerelease);
            Assert.False(loaded.CloseToTray);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
        }
    }

}
