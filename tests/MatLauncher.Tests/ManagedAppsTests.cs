using MatLauncher.AppSide;
using MatLauncher.Core.Business;

using Xunit;

namespace MatLauncher.Tests;

/// <summary>The files of ManagedApps as an app reads them: tools/app-side/LauncherLink.cs, the copy every app carries (docs/MANAGED-APPS.md).</summary>

public sealed class ManagedAppsTests
{
    [Fact]
    public async Task An_app_the_launcher_installed_finds_its_file_and_only_its_own()
    {
        using var data = new TestData();
        Directory.CreateDirectory(Path.GetDirectoryName(ManagedApps.LauncherForTests)!);
        File.WriteAllText(ManagedApps.LauncherForTests!, "");
        LauncherLink.Folder = ManagedApps.Folder;
        try
        {
            data.System.Add(AppCatalog.Find("thixclip")!, "0.1.9-20261110");
            data.System.Add(AppCatalog.Find("matnote")!, "1.0.1-20261115");
            await AppService.DetectInstalledAsync();
            var clip = AppService.Get("thixclip").Installed!.Executable!;
            var note = AppService.Get("matnote").Installed!.Executable!;

            // ThixClip's program: managed, as thixclip; MatNote's: as matnote
            Assert.True(Managed(clip, out var id));
            Assert.Equal("thixclip", id);
            Assert.True(Managed(note, out id));
            Assert.Equal("matnote", id);

            // another program (downloaded directly, another folder): not managed
            Assert.False(Managed(Path.Combine(data.Folder, "Downloads", "ThixClip.exe"), out _));

            // the launcher gone: every app updates itself again
            File.Delete(ManagedApps.LauncherForTests!);
            Assert.False(Managed(clip, out _));
            File.WriteAllText(ManagedApps.LauncherForTests!, "");

            // removed by the launcher: its file goes
            await AppService.RefreshAsync();
            await AppService.UninstallAsync("matnote");
            Assert.False(Managed(note, out _));
            Assert.True(Managed(clip, out _));

            // a file of another format is no file
            var file = ManagedApps.PathOf("thixclip");
            File.WriteAllText(file, File.ReadAllText(file).Replace("\"format\": 1", "\"format\": 2"));
            Assert.False(Managed(clip, out _));
        }
        finally
        {
            LauncherLink.Folder = LauncherLink.DefaultFolder();
            LauncherLink.ProcessPathForTests = null;
            LauncherLink.Forget();
        }
    }

    [Fact]
    public void On_macOS_an_app_runs_from_inside_the_bundle_the_launcher_names()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return; // the rule of the bundle: Windows compares the exe itself (the test above)
        }

        using var data = new TestData();
        var launcher = ManagedApps.LauncherForTests!;
        Directory.CreateDirectory(Path.GetDirectoryName(launcher)!);
        File.WriteAllText(launcher, "");
        Directory.CreateDirectory(ManagedApps.Folder);
        File.WriteAllText(ManagedApps.PathOf("thixclip"), $$"""{"format":1,"app":"thixclip","launcher":"{{launcher}}","executable":"/Applications/ThixClip.app"}""");
        LauncherLink.Folder = ManagedApps.Folder;
        try
        {
            Assert.True(Managed("/Applications/ThixClip.app/Contents/MacOS/ThixClip", out _));
            Assert.False(Managed("/Applications/ThixClipOld.app/Contents/MacOS/ThixClip", out _));
        }
        finally
        {
            LauncherLink.Folder = LauncherLink.DefaultFolder();
            LauncherLink.ProcessPathForTests = null;
            LauncherLink.Forget();
        }
    }

    private static bool Managed(string processPath, out string? appId)
    {
        LauncherLink.ProcessPathForTests = processPath;
        LauncherLink.Forget();
        appId = LauncherLink.AppId;
        return LauncherLink.IsManaged;
    }
}
