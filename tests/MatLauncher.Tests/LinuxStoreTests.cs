using System.Diagnostics;
using System.Globalization;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Platform;
using Xunit.Abstractions;

namespace MatLauncher.Tests;

/// <summary>
/// The store under Linux with the real thing: every app with a part "linux" is downloaded from its release channel, installed by the launcher's own code, found again and
/// removed. It takes about 3 GB of downloads, so it runs only on request – the input verify_linux of the workflow – and only on a computer of GitHub that is thrown away after.
/// </summary>
public sealed class LinuxStoreTests(ITestOutputHelper output)
{
    [LiveLinuxFact]
    public async Task The_launcher_installs_finds_and_removes_every_app_of_the_store()
    {
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        Assert.True(OperatingSystem.IsLinux());

        var data = Directory.CreateTempSubdirectory("matlauncher-live").FullName;
        AppPaths.UseDirectoryForTests(data);
        AppSystem.UseForTests(null);
        ReleaseFeed.HandlerForTests = null;
        UpdateService.PlatformKey = "linux-x64";
        var problems = new List<string>();
        try
        {
            var (part, parts) = LiveLinuxFactAttribute.Part;
            var apps = AppCatalog.Apps.Where(app => app.LinuxExecutable is not null).Where((_, index) => index % parts == part).ToList();
            Assert.NotEmpty(apps);
            await AppService.DetectInstalledAsync();
            foreach (var app in apps)
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                var watch = Stopwatch.StartNew();
                try
                {
                    Assert.False(AppService.Get(app.Id).IsInstalled, "was there already");
                    await AppService.InstallAsync(app.Id, cancellationToken: limit.Token);
                    var status = AppService.Get(app.Id);
                    Assert.Equal(status.Latest!.Version.Text, status.Installed!.VersionText);
                    Assert.True(status.CanLaunch, "cannot be started");
                    Assert.True(OperatingSystem.IsLinux() && File.GetUnixFileMode(status.Installed.Executable!).HasFlag(UnixFileMode.UserExecute), "is not executable");
                    var (folder, version, package) = (status.Installed.Location, status.Installed.VersionText, status.Latest.PackageFile);

                    await AppService.UninstallAsync(app.Id, limit.Token);
                    Assert.False(AppService.Get(app.Id).IsInstalled, "is still installed");
                    Assert.False(Directory.Exists(folder), $"left {folder} behind");
                    output.WriteLine($"{app.Name} {version} ({package}) in {watch.Elapsed.TotalSeconds:0} s");
                }
                catch (Exception exception)
                {
                    problems.Add($"{app.Name}: {exception.Message}");
                    output.WriteLine($"{app.Name} FAILED: {exception.Message}");
                }
            }
        }
        finally
        {
            TestRun.Isolate();
            Directory.Delete(data, recursive: true);
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }
}

/// <summary>MATLAUNCHER_LIVE_LINUX = "part/parts", for example "0/4": the apps are split among computers that work at the same time.</summary>
internal sealed class LiveLinuxFactAttribute : FactAttribute
{
    private static readonly string[]? Setting = Environment.GetEnvironmentVariable("MATLAUNCHER_LIVE_LINUX")?.Split('/');

    public LiveLinuxFactAttribute()
    {
        if (Setting is not { Length: 2 })
        {
            Skip = "Opt in with the verify_linux workflow input on fresh GitHub-hosted Linux runners.";
        }
    }

    public static (int Part, int Parts) Part => (int.Parse(Setting![0], CultureInfo.InvariantCulture), int.Parse(Setting[1], CultureInfo.InvariantCulture));
}
