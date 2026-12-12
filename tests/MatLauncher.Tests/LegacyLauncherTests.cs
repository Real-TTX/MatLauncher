using System.Text.Json;
using Microsoft.Win32;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Tests;

/// <summary>
/// An installed ThixLauncher (before the rename) comes over to MatLauncher: the bridge manifest of the workflow, the data, the token,
/// the install options and the removal of the old installation (LegacyLauncher) – all in folders of the test, the autostart and the token
/// in memory.
/// </summary>
public sealed class LegacyLauncherTests
{
    private static string Legacy(TestData data) => Path.Combine(data.Folder, "legacy");

    /// <summary>ThixLauncher's data folder as 0.1.212 left it: signed in, nightly apps, a favourite, the store's cache, logs and an update.</summary>
    private static void WriteOldData()
    {
        var old = LegacyLauncher.OldDataDirectory;
        Directory.CreateDirectory(Path.Combine(old, "personal-apps"));
        Directory.CreateDirectory(Path.Combine(old, "store", "thixclip"));
        Directory.CreateDirectory(Path.Combine(old, "logs"));
        Directory.CreateDirectory(Path.Combine(old, "updates"));
        File.WriteAllText(Path.Combine(old, "settings.json"), """
            {
              "Theme": "Dark",
              "AppChannel": "Nightly",
              "InstallUpdatesAutomatically": false,
              "WindowMode": "Maximized",
              "FavoriteApps": [ "thixclip" ],
              "Cloud": { "ServerUrl": "https://cloud.example", "UserName": "anna", "DeviceId": 16, "ProtectedToken": "old-protected", "IsConnected": true },
              "ConnectInstalledApps": true
            }
            """);
        File.WriteAllText(Path.Combine(old, "personal-apps.json"), "{}");
        File.WriteAllText(Path.Combine(old, "public-rules.json"), "{}");
        File.WriteAllText(Path.Combine(old, "personal-apps", "thixlab.png"), "png");
        File.WriteAllText(Path.Combine(old, "store", "thixclip", "1.png"), "png");
        File.WriteAllText(Path.Combine(old, "logs", "thixlauncher-20261212.log"), "old log");
        File.WriteAllText(Path.Combine(old, "updates", "MatLauncherSetup.exe"), "setup");
    }

    [Fact]
    public void The_old_settings_with_channel_favourites_and_the_cloud_come_over_once_and_the_token_is_protected_again()
    {
        using var data = new TestData();
        TokenStore.UseMemoryForTests(true, legacyToken: "device-token-16");
        WriteOldData();

        Assert.True(LegacyLauncher.AdoptData());

        var settings = SettingsService.Get();
        Assert.Equal(AppChannel.Nightly, settings.AppChannel);
        Assert.Equal(ThemeChoice.Dark, settings.Theme);
        Assert.False(settings.InstallUpdatesAutomatically);
        Assert.Equal(["thixclip"], settings.FavoriteApps);
        Assert.True(settings.Cloud.IsConnected);
        Assert.Equal("anna", settings.Cloud.UserName);
        Assert.Equal("test", settings.Cloud.ProtectedToken); // protected again under MatLauncher's names
        Assert.Equal("device-token-16", TokenStore.TokenForTests);
        Assert.Null(TokenStore.ReadLegacy("anna@https://cloud.example", "")); // the old entry is gone

        Assert.True(File.Exists(Path.Combine(AppPaths.DataDirectory, "personal-apps.json")));
        Assert.True(File.Exists(Path.Combine(AppPaths.DataDirectory, "public-rules.json")));
        Assert.True(File.Exists(Path.Combine(AppPaths.DataDirectory, "personal-apps", "thixlab.png")));
        Assert.True(File.Exists(Path.Combine(AppPaths.DataDirectory, "store", "thixclip", "1.png")));
        Assert.False(File.Exists(Path.Combine(AppPaths.DataDirectory, "logs", "thixlauncher-20261212.log")));
        Assert.False(Directory.Exists(Path.Combine(AppPaths.DataDirectory, "updates")));
        Assert.True(File.Exists(Path.Combine(AppPaths.DataDirectory, LegacyLauncher.AdoptedMarker)));

        // once: a change made in MatLauncher afterwards is never overwritten by the old file
        SettingsService.Update(current => current with { AppChannel = AppChannel.Release });
        Assert.False(LegacyLauncher.AdoptData());
        SettingsStore.Reset();
        Assert.Equal(AppChannel.Release, SettingsService.Get().AppChannel);
    }

    [Fact]
    public void A_token_that_cannot_be_read_leaves_the_rest_adopted()
    {
        using var data = new TestData();
        TokenStore.UseMemoryForTests(true, legacyToken: null);
        WriteOldData();

        Assert.True(LegacyLauncher.AdoptData());
        Assert.Equal(AppChannel.Nightly, SettingsService.Get().AppChannel);
        Assert.Null(TokenStore.TokenForTests);
    }

    [Fact]
    public void MatLauncher_with_settings_of_its_own_keeps_them()
    {
        using var data = new TestData();
        SettingsService.Update(current => current with { AppChannel = AppChannel.Release, Theme = ThemeChoice.Light });
        WriteOldData();

        Assert.False(LegacyLauncher.AdoptData());
        SettingsStore.Reset();
        Assert.Equal(ThemeChoice.Light, SettingsService.Get().Theme);
        Assert.True(File.Exists(Path.Combine(AppPaths.DataDirectory, LegacyLauncher.AdoptedMarker)));
    }

    [Fact]
    public void Without_an_old_launcher_nothing_happens()
    {
        using var data = new TestData();

        Assert.False(LegacyLauncher.AdoptData());
        Assert.False(File.Exists(AppPaths.SettingsFile));
        Assert.Null(LegacyLauncher.ChoicesOfOldInstallation());
        Assert.Empty(LegacyLauncher.RemoveOldInstallation(Path.Combine(data.Folder, "MatLauncher.exe")));
    }

    [Fact]
    public void The_first_install_over_an_old_launcher_keeps_its_autostart_shortcut_and_updates()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // the program folder and the desktop shortcut are Windows things
        }

        using var data = new TestData();
        LegacyLauncher.UseLocationsForTests(Legacy(data), oldAutostart: false);
        WriteOldData();
        LegacyLauncher.AdoptData();
        Directory.CreateDirectory(LegacyLauncher.OldProgramFolder);
        File.WriteAllText(Path.Combine(LegacyLauncher.OldProgramFolder, LegacyLauncher.OldExecutableName), "exe");
        Directory.CreateDirectory(Path.GetDirectoryName(LegacyLauncher.OldDesktopShortcut)!);
        File.WriteAllText(LegacyLauncher.OldDesktopShortcut, "lnk");

        var choices = LegacyLauncher.ChoicesOfOldInstallation()!.Over(InstallerOptions.Defaults);

        // installer.json would say autostart on, no desktop shortcut, automatic updates on: the old installation wins
        Assert.Equal(true, choices.DesktopShortcut);
        Assert.Equal(false, choices.Autostart);
        Assert.Equal(false, choices.AutomaticUpdates);
    }

    [Fact]
    public void The_old_installation_goes_and_its_autostart_and_desktop_shortcut_come_over()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var data = new TestData();
        LegacyLauncher.UseLocationsForTests(Legacy(data), oldAutostart: true);
        InstallService.UseLocationsForTests(Path.Combine(data.Folder, "program"), Path.Combine(data.Folder, "shortcuts"));
        var uninstallKey = @"Software\MatLauncherTests\LegacyUninstall\" +
                           Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Legacy(data))))[..16];
        try
        {
            WriteOldData();
            LegacyLauncher.AdoptData();
            Directory.CreateDirectory(LegacyLauncher.OldProgramFolder);
            File.WriteAllText(Path.Combine(LegacyLauncher.OldProgramFolder, LegacyLauncher.OldExecutableName), "exe");
            foreach (var shortcut in new[] { LegacyLauncher.OldDesktopShortcut, LegacyLauncher.OldStartMenuShortcut })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(shortcut)!);
                File.WriteAllText(shortcut, "lnk");
            }

            using (var key = Registry.CurrentUser.CreateSubKey(uninstallKey))
            {
                key.SetValue("DisplayName", "ThixLauncher");
            }

            var steps = LegacyLauncher.RemoveOldInstallation(Path.Combine(data.Folder, "program", "MatLauncher.exe"));

            Assert.True(AutostartService.IsEnabled());
            Assert.Equal(false, LegacyLauncher.OldAutostartForTests);
            Assert.True(File.Exists(InstallService.DesktopShortcut));
            Assert.False(File.Exists(LegacyLauncher.OldDesktopShortcut));
            Assert.False(File.Exists(LegacyLauncher.OldStartMenuShortcut));
            Assert.False(Directory.Exists(LegacyLauncher.OldProgramFolder));
            Assert.False(Directory.Exists(LegacyLauncher.OldDataDirectory));
            using (var key = Registry.CurrentUser.OpenSubKey(uninstallKey))
            {
                Assert.Null(key);
            }

            Assert.Contains("autostart carried over", steps);
            Assert.Contains("old uninstall entry removed", steps);

            // a second start finds nothing left
            Assert.Empty(LegacyLauncher.RemoveOldInstallation(Path.Combine(data.Folder, "program", "MatLauncher.exe")));
            Assert.Null(LegacyLauncher.ChoicesOfOldInstallation());
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(uninstallKey, throwOnMissingSubKey: false);
            InstallService.UseLocationsForTests(null);
        }
    }

    [Fact]
    public void The_old_data_folder_stays_until_it_was_adopted()
    {
        using var data = new TestData();
        WriteOldData();

        LegacyLauncher.RemoveOldInstallation(Path.Combine(data.Folder, "MatLauncher.exe"));

        Assert.True(File.Exists(Path.Combine(LegacyLauncher.OldDataDirectory, "settings.json")));
    }

    [Fact]
    public void An_autostart_of_MatLauncher_is_not_written_twice()
    {
        using var data = new TestData();
        LegacyLauncher.UseLocationsForTests(Legacy(data), oldAutostart: true);
        AutostartService.UseInMemoryEntry(true);

        var steps = LegacyLauncher.RemoveOldInstallation(Path.Combine(data.Folder, "MatLauncher.exe"));

        Assert.DoesNotContain("autostart carried over", steps);
        Assert.Contains("old autostart removed", steps);
        Assert.True(AutostartService.IsEnabled());
    }

    [Fact]
    public void On_macOS_MatLauncher_in_ThixLauncher_app_moves_to_MatLauncher_app()
    {
        Assert.Equal("/Applications/ThixLauncher.app",
            LegacyLauncher.OldBundleToRename("/Applications/ThixLauncher.app/Contents/MacOS/MatLauncher")?.Replace('\\', '/'));
        Assert.Null(LegacyLauncher.OldBundleToRename("/Applications/MatLauncher.app/Contents/MacOS/MatLauncher"));
        Assert.Null(LegacyLauncher.OldBundleToRename("/usr/local/bin/MatLauncher"));
        Assert.Equal("/Applications/MatLauncher.app", LegacyLauncher.RenamedBundle("/Applications/ThixLauncher.app").Replace('\\', '/'));

        var script = MacAppBundle.RenameScript(4711, "/Applications/ThixLauncher.app", "/Applications/MatLauncher.app", "/tmp/it's.log");
        Assert.Contains("OLD='/Applications/ThixLauncher.app'", script);
        Assert.Contains("NEW='/Applications/MatLauncher.app'", script);
        Assert.Contains("LOG='/tmp/it'\\''s.log'", script);
        Assert.Contains("while kill -0 4711", script);
        Assert.Contains("mv \"$OLD\" \"$NEW\"", script);
        Assert.Contains("open \"$NEW\" --args --tray", script);
    }

    [Fact]
    public void Only_a_ThixLauncher_app_that_is_still_the_old_app_counts_as_old()
    {
        using var data = new TestData();
        var applications = Path.Combine(Legacy(data), "Applications");
        var old = Path.Combine(applications, "ThixLauncher.app");
        Directory.CreateDirectory(Path.Combine(old, "Contents"));
        File.WriteAllText(Path.Combine(old, "Contents", "Info.plist"), "<key>CFBundleIdentifier</key>\n<string>info.schmoldt.thixlauncher</string>");
        Assert.True(LegacyLauncher.IsOldBundle(old));

        // what the old updater left: ThixLauncher.app with MatLauncher inside
        File.WriteAllText(Path.Combine(old, "Contents", "Info.plist"), "<key>CFBundleIdentifier</key>\n<string>info.schmoldt.matlauncher</string>");
        Assert.False(LegacyLauncher.IsOldBundle(old));
    }

    [Fact]
    public void The_workflow_also_writes_the_manifest_old_launchers_ask_for()
    {
        var workflow = File.ReadAllText(Path.Combine(Repository.Root, ".github", "workflows", "desktop.yml"));

        Assert.Contains("cp matlauncher-update.json thixlauncher-update.json", workflow);
        Assert.Contains("artifacts/thixlauncher-update.json", workflow);
        // the old updater downloads "file" of its platform from the same channel and checks its SHA-256: the new packages
        Assert.Contains("\"win-x64\": { \"file\": \"MatLauncherSetup.exe\"", workflow);
        Assert.Contains("\"osx-arm64\": { \"file\": \"MatLauncher-macOS-arm64.zip\"", workflow);
    }

    [Fact]
    public void The_bridge_manifest_is_what_an_old_launcher_takes_as_an_update()
    {
        // ThixLauncher 0.1.212 reads the same UpdateManifest: release channel, a higher build number, a package for its system
        var manifest = JsonSerializer.Deserialize<UpdateManifest>("""
            {
              "version": "0.1.214-20261213", "channel": "release", "buildNumber": 214,
              "setup": "MatLauncherSetup.exe", "sha256": "0000000000000000000000000000000000000000000000000000000000000000",
              "packages": {
                "win-x64": { "file": "MatLauncherSetup.exe", "sha256": "0000000000000000000000000000000000000000000000000000000000000000" },
                "osx-arm64": { "file": "MatLauncher-macOS-arm64.zip", "sha256": "0000000000000000000000000000000000000000000000000000000000000000" }
              }
            }
            """, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.True(UpdateService.IsNewer(manifest, "release", 212));
        Assert.Equal("MatLauncherSetup.exe", manifest.PackageFor("win-x64")?.File);
        Assert.True(ReleaseFeed.IsSafeFileName(manifest.PackageFor("win-x64")!.File));
        Assert.True(ReleaseFeed.IsSafeFileName(manifest.PackageFor("osx-arm64")!.File));
    }
}
