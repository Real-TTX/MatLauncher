using MatCloud.Contract;
using MatLauncher.Core.Business;
using MatLauncher.Core.Models;
using MatLauncher.Core.Platform;

namespace MatLauncher.Tests;

/// <summary>The version rules of the family and the small parsers of the platforms.</summary>
public sealed class VersionAndPlatformTests
{
    [Theory]
    [InlineData("0.1.42-20261116", "release", 42, "0.1.42-20261116")]
    [InlineData("v1.0.2-20261116", "release", 2, "1.0.2-20261116")]
    [InlineData("1.0.2", "release", 2, "1.0.2")]
    [InlineData("0.1.9.0", "release", 9, "0.1.9.0")]
    [InlineData("nightly-43-20261116", "nightly", 43, "nightly-43-20261116")]
    [InlineData("local-20261116", "local", 0, "local-20261116")]
    public void Versions_of_the_family_are_read(string text, string channel, int build, string shown)
    {
        var version = AppVersion.Parse(text);
        Assert.NotNull(version);
        Assert.Equal(channel, version.Channel);
        Assert.Equal(build, version.BuildNumber);
        Assert.Equal(shown, version.Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("release-channel")]
    [InlineData("1.0")]
    [InlineData("nightly-x-20261116")]
    public void Anything_else_is_no_version(string? text) => Assert.Null(AppVersion.Parse(text));

    [Theory]
    [InlineData("0.1.12-20261115", "0.1.9-20261110", true)]
    [InlineData("0.1.9-20261115", "0.1.9-20261110", false)]
    [InlineData("0.1.8-20261115", "0.1.9-20261110", false)]
    [InlineData("nightly-14-20261116", "nightly-10-20261115", true)]
    [InlineData("nightly-14-20261116", "0.1.9-20261110", false)]
    [InlineData("0.1.12-20261115", "nightly-10-20261115", false)]
    [InlineData("local-20261116", "local-20261115", false)]
    [InlineData("1.1.1-20261116", "1.0.5-20261114", true)] // MatNote: a new workflow started its build numbers over
    [InlineData("1.0.5-20261114", "1.1.1-20261116", false)]
    [InlineData("1.1.2-20261117", "1.1.1-20261116", true)]
    public void Only_a_higher_build_of_the_same_channel_is_newer(string latest, string installed, bool newer) =>
        Assert.Equal(newer, AppVersion.Parse(latest)!.IsNewerThan(AppVersion.Parse(installed)!));

    [Fact]
    public void Uninstall_commands_are_split_into_program_and_arguments()
    {
        var quiet = CommandLine.Split("\"C:\\Users\\Anna\\AppData\\Local\\Programs\\ThixClip\\ThixClip.exe\" --uninstall --quiet");
        Assert.Equal(@"C:\Users\Anna\AppData\Local\Programs\ThixClip\ThixClip.exe", quiet!.Value.Program);
        Assert.Equal(["--uninstall", "--quiet"], quiet.Value.Arguments);

        var plain = CommandLine.Split(@"C:\Tools\Uninstall.exe /uninstall");
        Assert.Equal(@"C:\Tools\Uninstall.exe", plain!.Value.Program);
        Assert.Equal(["/uninstall"], plain.Value.Arguments);

        Assert.Null(CommandLine.Split("   "));
        Assert.Equal(["--update"], CommandLine.Arguments("--update"));
        Assert.Empty(CommandLine.Arguments(null));
    }

    [Theory]
    [InlineData(@"C:\Programs\ThixClip\ThixClip.exe,0", @"C:\Programs\ThixClip\ThixClip.exe")]
    [InlineData("\"C:\\Programs\\MatNote\\MatNote.exe\"", @"C:\Programs\MatNote\MatNote.exe")]
    [InlineData(@"C:\Programs\Mat, Note\MatNote.exe", @"C:\Programs\Mat, Note\MatNote.exe")]
    [InlineData("", null)]
    public void The_display_icon_names_the_program_file(string icon, string? path) =>
        Assert.Equal(path, InstallInfo.DisplayIconPath(icon));

    [Fact]
    public void A_mac_bundle_shows_its_full_version_when_it_has_one()
    {
        var clip = AppCatalog.Find("thixclip")!;
        var note = AppCatalog.Find("matnote")!;
        Assert.Equal("0.1.9-20261115", InstallInfo.BundleVersion(clip, new Dictionary<string, string>
        {
            ["CFBundleGetInfoString"] = "ThixClip 0.1.9-20261115",
            ["CFBundleShortVersionString"] = "0.1.9",
        }));
        Assert.Equal("1.0.2", InstallInfo.BundleVersion(note, new Dictionary<string, string> { ["CFBundleShortVersionString"] = "1.0.2" }));
        Assert.Null(InstallInfo.BundleVersion(note, new Dictionary<string, string>()));
    }

    [Fact]
    public void The_launch_agent_starts_the_launcher_hidden()
    {
        var plist = AutostartService.LaunchAgent("/Applications/MatLauncher.app/Contents/MacOS/MatLauncher");
        Assert.Contains("<string>info.schmoldt.matlauncher</string>", plist);
        Assert.Contains($"<string>{AutostartService.StartupArgument}</string>", plist);
        Assert.Contains("<key>RunAtLoad</key>", plist);
    }

    [Fact]
    public void Windows_knows_a_running_app_by_its_program_file()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var app = AppCatalog.Find("thixrescue")!;
        var own = Environment.ProcessPath!;
        var system = new WindowsAppSystem();
        Assert.NotEqual(AppActivity.NotRunning, system.ActivityOf(app, new InstalledApp("0.1.1-20261219", Path.GetDirectoryName(own)!, own)));
        Assert.Equal(AppActivity.NotRunning, system.ActivityOf(app, new InstalledApp("0.1.1-20261219", Path.GetTempPath(), Path.Combine(Path.GetTempPath(), Path.GetFileName(own)))));
        Assert.Equal(AppActivity.NotRunning, system.ActivityOf(app, new InstalledApp("0.1.1-20261219", "", null)));
    }

    [Fact]
    public void Every_app_of_the_catalog_is_complete()
    {
        foreach (var app in AppCatalog.Apps)
        {
            Assert.Matches("^Real-TTX/", app.Repository);   // the owner's repositories (ThixClip …, KommasKorrektus)
            Assert.EndsWith(".exe", app.WindowsExecutable);
            Assert.EndsWith(".app", app.MacBundleName);
            Assert.True(app.Feed == FeedKind.ChannelManifest ? app.ManifestFileName is not null : app.PackagePatterns.Count == 3, app.Id);
        }

        // Apps of one repository (ThixOffice) are told apart by their manifest: single releases ("v…") would mix their versions.
        foreach (var shared in AppCatalog.Apps.GroupBy(app => app.Repository, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            Assert.All(shared, app => Assert.Equal(FeedKind.ChannelManifest, app.Feed));
            Assert.Equal(shared.Count(), shared.Select(app => app.ManifestFileName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }

        foreach (var key in new Func<ThixApp, string?>[] { app => app.Id, app => app.WindowsUninstallKey, app => app.WindowsExecutable, app => app.MacBundleName, app => app.MacBundleId })
        {
            Assert.Equal(AppCatalog.Apps.Count, AppCatalog.Apps.Select(key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }

    [Fact]
    public void An_app_has_the_feature_Cloud_exactly_when_it_signs_in_at_MatCloud()
    {
        foreach (var app in AppCatalog.Apps)
        {
            Assert.True(app.Features.Contains(AppFeature.Cloud) == (app.CloudApp is not null), $"{app.Id}: the feature Cloud and CloudApp go together");
            Assert.True(app.CloudApp is null || CloudApps.IsKnown(app.CloudApp), $"{app.Id}: MatCloud does not know the app {app.CloudApp} (an app newer than the contract here signs in by itself: copy the contract)");

            // every feature once, in the order of the store
            Assert.Equal(AppFeatures.All.Where(app.Features.Contains), app.Features);
        }

        // no app speaks MCP yet
        Assert.DoesNotContain(AppCatalog.Apps, app => app.Features.Contains(AppFeature.Mcp));
    }

    [Fact]
    public void Every_feature_has_its_key_its_word_its_explanation_and_an_icon_of_the_sprite()
    {
        Assert.Equal([AppFeature.Cloud, AppFeature.Mcp], AppFeatures.All);
        Assert.Equal(("cloud", "Cloud", "Synchronisiert über MatCloud auf allen Geräten"),
            (AppFeatures.Key(AppFeature.Cloud), AppFeatures.Name(AppFeature.Cloud), AppFeatures.Description(AppFeature.Cloud)));
        Assert.Equal(("mcp", "MCP", "KI-Assistenten können die App über das Model Context Protocol nutzen"),
            (AppFeatures.Key(AppFeature.Mcp), AppFeatures.Name(AppFeature.Mcp), AppFeatures.Description(AppFeature.Mcp)));

        var sprite = File.ReadAllText(Path.Combine(Repository.Root, "src", "MatLauncher", "MatDesktop", "Themes", "MatIcons.axaml"));
        foreach (var feature in AppFeatures.All)
        {
            Assert.Matches("^[a-z]+$", AppFeatures.Key(feature));
            Assert.Contains($"x:Key=\"MatIcon.{AppFeatures.Icon(feature)}\"", sprite);
        }

        Assert.Equal(AppFeatures.All.Count, AppFeatures.All.Select(AppFeatures.Key).Distinct().Count());
    }

    [Fact]
    public void Lsappinfo_says_whether_an_app_is_only_in_the_menu_bar()
    {
        const string list = """
             1) "ThixClip" ASN:0x0-0x1f01f:
                bundleID="info.schmoldt.thixclip"
                bundle path="/Applications/ThixClip.app"
                pid = 760 token=[sess=100035 pid=760] !signalled type="UIElement" flavor=3 Version="0.1.78" fileType="APPL" Arch=ARM64
             2) "ThixCleaner" ASN:0x0-0x20020:
                bundleID="info.schmoldt.thixcleaner"
                pid = 761 token=[sess=100035 pid=761] !signalled type="Foreground" flavor=3 Version="0.1.85" fileType="APPL" Arch=ARM64
             3) "ThixCalendar" ASN:0x0-0x21021:
                bundleID="info.schmoldt.thixcalendar"
            """;
        Assert.True(InstallInfo.IsMenuBarApp(list, "info.schmoldt.thixclip"));
        Assert.False(InstallInfo.IsMenuBarApp(list, "info.schmoldt.thixcleaner")); // in the Dock: it has a window
        Assert.False(InstallInfo.IsMenuBarApp(list, "info.schmoldt.thixcalendar")); // no type: nobody knows
        Assert.False(InstallInfo.IsMenuBarApp(list, "info.schmoldt.thixc")); // not listed
    }

    [Theory]
    [InlineData(0x00000100, false, true)] // an ordinary window
    [InlineData(0x08000080, false, false)] // ThixBar's widgets in the taskbar
    [InlineData(0x00000080, true, true)] // a small window somebody works with
    public void A_window_that_only_lies_on_the_desktop_does_not_make_an_app_open(int extendedStyle, bool isForeground, bool counts)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(counts, MatLauncher.Core.Platform.Windows.AppWindows.Counts(extendedStyle, isForeground));
        }
    }

    [Fact]
    public void Every_app_starts_in_the_tray_with_its_own_argument()
    {
        Assert.Equal("--tray", AppCatalog.Find("thixclip")!.TrayArgument);
        Assert.Equal("--autostart", AppCatalog.Find("thixmail")!.TrayArgument);
        Assert.Equal("--background", AppCatalog.Find("matbu")!.TrayArgument);
    }
}
