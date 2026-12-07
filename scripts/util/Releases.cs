using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Godot;
using Octokit;
using Updatum;
using util;

public class Releases
{
    private static string versionSetting => (string)ProjectSettings.GetSetting("application/config/version") ?? "";

    // Prerelease builds carry a suffix like "1.1.0-rc1", which System.Version can't parse
    public static Version GetCurrentVersion => Version.TryParse(versionSetting.Split('-', '+')[0], out var version) ? version : new Version(0, 0, 0);

    public static bool IsPrerelease => versionSetting.Contains('-');

    public static readonly UpdatumManager MANAGER = new("AhPlace2", "RhythiaPlus", currentVersion: GetCurrentVersion)
    {
        AssetRegexPattern = assetRegexPattern,
        // GitHub's "latest release" never is a prerelease, so stable builds only get offered stable updates
        FetchOnlyLatestRelease = !IsPrerelease,
    };

    private static readonly TimeSpan update_check_timeout = TimeSpan.FromSeconds(6);

    // Must match the asset names uploaded by .github/workflows/export.yml
    private static string assetRegexPattern =>
        (OS.GetName(), Engine.GetArchitectureName()) switch
        {
            ("Windows", "x86_64") => @"^windows\.zip$",
            ("Linux", "x86_64") => @"^linux\.zip$",
            ("macOS", _) => @"^macos\.zip$", // universal build
            _ => "(?!)", // no build is published for this platform: match nothing, so no update is offered
        };

    // TODO: Add update request in menus when updates are found
    public static void Initialize()
    {
        MANAGER.AutoUpdateCheckTimer.Interval = TimeSpan.FromHours(1).TotalMilliseconds;
    }

    public static async Task<bool> CheckForUpdatesAsync()
    {
        try
        {
            // A blackholed network can hang the request for minutes, don't hold up startup for it
            return await MANAGER.CheckForUpdatesAsync().WaitAsync(update_check_timeout);
        }
        catch (TimeoutException)
        {
            Logger.Log("Update check timed out");
            return false;
        }
        catch (NotFoundException)
        {
            // No stable release has been published yet
            return false;
        }
    }

    /// <returns>False when the download or install failed, so the caller can carry on without updating</returns>
    public static async Task<bool> UpdateToLatest()
    {
        try
        {
            var asset = await DownloadReleaseAsync();

            if (asset == null || !asset.FileExists)
            {
                Logger.Log("Update download failed: no asset was downloaded", true);
                return false;
            }

            return await InstallUpdateAsync(asset);
        }
        catch (Exception exception)
        {
            Logger.Log($"Update failed: {exception.Message}", true);
            return false;
        }
    }

    public static async Task<UpdatumDownloadedAsset> DownloadReleaseAsync(Release release = null)
    {
        release ??= MANAGER.LatestRelease;

        if (release == null)
        {
            return null;
        }

        var asset = await MANAGER.DownloadUpdateAsync(release);
        return asset;
    }

    public static async Task<bool> InstallUpdateAsync(UpdatumDownloadedAsset asset)
    {
        if (OS.HasFeature("editor") || OS.HasFeature("debug"))
        {
            Logger.Error("Can not install update while in editor/debug");
            return false;
        }

        // Installing closes the game without the usual quit
        Rhythia.SaveProgress();

        if (OS.GetName() == "macOS")
        {
            return installMacUpdate(asset);
        }

        return await MANAGER.InstallUpdateAsync(asset);
    }

    // Updatum finds the .app through AppContext.BaseDirectory, which Godot points at Contents/Resources,
    // so it would sync the update inside the running bundle instead of replacing it
    private static bool installMacUpdate(UpdatumDownloadedAsset asset)
    {
        if (asset == null || !asset.FileExists)
        {
            return false;
        }

        // Gatekeeper runs quarantined apps from a read-only copy, so the bundle can't be replaced there
        if (Platform.MacAppBundlePath.Contains("/AppTranslocation/"))
        {
            Logger.Log("Can not update while the app is translocated, move it to Applications first", true);
            return false;
        }

        string app = Platform.ShellQuote(Platform.MacAppBundlePath);
        string zip = Platform.ShellQuote(asset.FilePath);

        string script =
            $"{Platform.WaitForExitScript}; "
            + $"tmp=$(mktemp -d) && ditto -x -k {zip} \"$tmp\" "
            + "&& new=$(find \"$tmp\" -maxdepth 1 -name '*.app' | head -n 1) && [ -n \"$new\" ] "
            + $"&& mv {app} \"$tmp/old.app\" && {{ ditto \"$new\" {app} || mv \"$tmp/old.app\" {app}; }}; "
            + $"xattr -dr com.apple.quarantine {app}; rm -rf \"$tmp\"; open {app}";

        OS.CreateProcess("/bin/sh", ["-c", script]);
        ((SceneTree)Engine.GetMainLoop()).Quit();

        return true;
    }
}
