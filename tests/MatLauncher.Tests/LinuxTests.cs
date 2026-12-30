using System.Diagnostics;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Tests;

/// <summary>The packages of Linux (docs/LINUX.md): what the program writes for the desktop and the shell, and – on Linux – a package that is made, unpacked, installed and removed.</summary>
public sealed class LinuxTests
{
    [Fact]
    public void Paths_are_quoted_for_the_desktop_and_the_shell()
    {
        Assert.Equal("\"/home/anna/My Apps/100%%\"", LinuxApp.QuoteExec("/home/anna/My Apps/100%"));
        var entry = LinuxApp.AutostartEntry("ThixClip", "/home/anna/.local/opt/ThixClip/ThixClip", "--tray");
        Assert.StartsWith("[Desktop Entry]\n", entry);
        Assert.Contains("\nExec=\"/home/anna/.local/opt/ThixClip/ThixClip\" --tray\nIcon=thixclip\n", entry);

        var script = LinuxApp.ReplacementScript(42, "/tmp/it's/ThixClip", "/opt/a b/ThixClip", "/var/log/x.log", "--tray");
        Assert.StartsWith("#!/bin/sh\n", script);
        Assert.Contains("kill -0 42", script);
        Assert.Contains("'/tmp/it'\\''s/ThixClip/install.sh'", script);
        Assert.Contains("exec '/opt/a b/ThixClip' --tray", script);
        Assert.DoesNotContain("exec '/opt", LinuxApp.ReplacementScript(42, "/tmp/p", "/opt/a", "/l", null));
    }

    [Fact]
    public void A_folder_without_its_file_is_no_app()
    {
        var folder = Directory.CreateTempSubdirectory("matlauncher-linux").FullName;
        Assert.Null(LinuxApp.ReadInfo(folder));
        File.WriteAllText(Path.Combine(folder, LinuxApp.InfoFile), "not json");
        Assert.Null(LinuxApp.ReadInfo(folder));
        File.WriteAllText(Path.Combine(folder, LinuxApp.InfoFile), """{ "id": "thixclip", "version": "0.1.2-20261229", "executable": "ThixClip" }""");
        Assert.Equal(("thixclip", "0.1.2-20261229", "ThixClip"), LinuxApp.ReadInfo(folder));
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public void Every_app_of_the_store_with_a_Linux_package_names_its_program()
    {
        var apps = AppCatalog.Bundled.Apps.Where(app => app.LinuxExecutable is not null).ToList();
        Assert.NotEmpty(apps);
        Assert.All(apps, app => Assert.Matches("^[A-Za-z]+$", app.LinuxExecutable!));
        Assert.Equal(apps.Count, apps.Select(app => app.LinuxExecutable).Distinct().Count());
    }

    /// <summary>The check of the file name knew no tar.gz: every app of the store was "not available for this system" (29 December 2026).</summary>
    [Fact]
    public async Task The_feed_offers_the_package_for_Linux_of_every_app_that_has_one()
    {
        using var data = new TestData();
        var apps = AppCatalog.Bundled.Apps.Where(app => app.LinuxExecutable is not null).ToList();
        var github = new SampleGitHub(apps);
        ReleaseFeed.HandlerForTests = github;
        foreach (var app in apps)
        {
            github.Versions[(app.Id, AppVersion.Release)] = "0.1.4-20261229";
            var release = await ReleaseFeed.LatestAsync(app, AppVersion.Release, "linux-x64", CancellationToken.None);
            Assert.True(release is not null, $"{app.Name} has no package for Linux");
            Assert.EndsWith("-linux-x64.tar.gz", release.PackageFile);
            Assert.EndsWith(".zip", (await ReleaseFeed.LatestAsync(app, AppVersion.Release, "osx-arm64", CancellationToken.None))!.PackageFile);
        }
    }

    [Fact]
    public void A_package_installs_replaces_and_removes_itself()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // its scripts need a Linux
        }

        var kit = Path.Combine(Root(), "tools", "linux");
        var home = Directory.CreateTempSubdirectory("matlauncher home ").FullName;
        var (repo, publish) = (Path.Combine(home, "repo"), Path.Combine(home, "publish"));
        Directory.CreateDirectory(Path.Combine(repo, "scripts"));
        Directory.CreateDirectory(publish);
        File.WriteAllText(Path.Combine(publish, "Probe"), "#!/bin/sh\necho probe\n");
        File.WriteAllText(Path.Combine(repo, "icon.png"), "picture");
        File.Copy(Path.Combine(kit, "install.sh"), Path.Combine(repo, "scripts", "linux-install.sh"));
        File.Copy(Path.Combine(kit, "package-linux.sh"), Path.Combine(repo, "scripts", "package-linux.sh"));
        File.WriteAllText(Path.Combine(repo, "scripts", "linux-app.conf"), "ID='probe'\nEXE='Probe'\nNAME='Probe'\nCOMMENT='It’s a \"probe\" & more'\nCATEGORIES='Utility;'\nICON='icon.png'\nMIME=''\nGLOBS=''\n");

        var installed = Path.Combine(home, ".local", "opt", "Probe");
        foreach (var version in new[] { "0.1.1-20261229", "0.1.2-20261229" })
        {
            Run(home, "/bin/sh", Path.Combine(repo, "scripts", "package-linux.sh"), publish, "linux-x64", version, Path.Combine(home, "out"));
            var package = LinuxApp.Unpack(Path.Combine(home, "out", "Probe-linux-x64.tar.gz"), Path.Combine(home, "work"));
            Assert.Equal(("probe", version, "Probe"), LinuxApp.ReadInfo(package));
            Run(home, "/bin/sh", Path.Combine(package, "install.sh"));
            Assert.Equal(version, LinuxApp.ReadInfo(installed)?.Version);
        }

        var entry = Path.Combine(home, ".local", "share", "applications", "Probe.desktop");
        Assert.Contains("Comment=It’s a \"probe\" & more", File.ReadAllText(entry));
        Assert.True(File.GetUnixFileMode(Path.Combine(installed, "Probe")).HasFlag(UnixFileMode.UserExecute));

        Run(home, "/bin/sh", Path.Combine(installed, "install.sh"), "--remove");
        Assert.False(Directory.Exists(installed));
        Assert.False(File.Exists(entry));
        Directory.Delete(home, recursive: true);
    }

    /// <summary>On every desktop with a keyring the first secret failed: the folder for the file that a computer without one gets was not there (29 December 2026). MATLAUNCHER_KEYRING=1 (CI): there is a keyring.</summary>
    [Fact]
    public void The_first_secret_of_a_computer_goes_into_its_keyring_or_into_a_file_of_the_user()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        const string Service = "MatLauncher test", Secret = "Käse & Brötchen";
        var (before, data) = (Environment.GetEnvironmentVariable("XDG_DATA_HOME"), Directory.CreateTempSubdirectory("matlauncher-secret").FullName);
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", data);
        try
        {
            LinuxApp.SaveSecret(Service, "anna", Secret);
            Assert.Equal(Secret, LinuxApp.ReadSecret(Service, "anna"));
            var files = Directory.GetFiles(data, "*", SearchOption.AllDirectories);
            foreach (var file in files)
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
            }

            if (Environment.GetEnvironmentVariable("MATLAUNCHER_KEYRING") == "1")
            {
                Assert.Empty(files);
            }

            LinuxApp.DeleteSecret(Service, "anna");
            Assert.Null(LinuxApp.ReadSecret(Service, "anna"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", before);
            Directory.Delete(data, recursive: true);
        }
    }

    /// <summary>
    /// A computer that signs in without a password has a closed keyring, and the apps took "not opened" for "gone": they signed out of the cloud (29 December 2026). Here is
    /// nobody who could be asked; with a real question: tools/desktops/keyring.sh.
    /// </summary>
    [Fact]
    public async Task A_closed_keyring_says_so_and_a_sync_waits_for_it()
    {
        if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("MATLAUNCHER_KEYRING") != "1")
        {
            return;
        }

        const string Service = "MatLauncher closed";
        const string Close = "gdbus call --session --dest org.freedesktop.secrets --object-path /org/freedesktop/secrets --method org.freedesktop.Secret.Service.Lock \"['/org/freedesktop/secrets/collection/login']\"";
        const string Open = "printf secret | gnome-keyring-daemon --replace --unlock --components=secrets"; // the password of .github/workflows/desktop.yml
        LinuxApp.SaveSecret(Service, "anna", "secret");
        Assert.False(LinuxApp.IsKeyringLocked());
        await Shell(Close);
        try
        {
            Assert.True(LinuxApp.IsKeyringLocked());
            Assert.Null(LinuxApp.ReadSecret(Service, "anna"));
            Assert.Null(LinuxApp.ReadSecret(Service, "nobody"));

            LinuxApp.SaveSecret(Service, "ben", "new"); // waits for nobody, and the app has it
            Assert.Equal("new", LinuxApp.ReadSecret(Service, "ben"));
            LinuxApp.DeleteSecret(Service, "ben");
            Assert.Null(LinuxApp.ReadSecret(Service, "ben"));

            var sync = LinuxApp.WaitForKeyringAsync(CancellationToken.None);
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.False(sync.IsCompleted);

            await Shell(Open);
            await sync.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.Equal("secret", LinuxApp.ReadSecret(Service, "anna"));
        }
        finally
        {
            await Shell(Open);
            LinuxApp.DeleteSecret(Service, "anna");
        }

        static async Task Shell(string command)
        {
            using var process = Process.Start(new ProcessStartInfo("/bin/sh", ["-c", command + " > /dev/null 2>&1"]))!;
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            Assert.Equal(0, process.ExitCode);
        }
    }

    private static void Run(string home, string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program, arguments) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        start.Environment["HOME"] = home;
        foreach (var name in new[] { "XDG_DATA_HOME", "XDG_CONFIG_HOME" })
        {
            start.Environment.Remove(name);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"{string.Join(' ', arguments)}: {output.Result}{error}");
    }

    private static string Root()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "tools", "catalog.mjs")))
        {
            folder = Path.GetDirectoryName(folder) ?? throw new InvalidOperationException("no repository");
        }

        return folder;
    }
}
