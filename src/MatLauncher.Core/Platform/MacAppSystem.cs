using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Core.Platform;

/// <summary>
/// macOS: a Thix app is an app bundle (ThixClip.app) in /Applications or ~/Applications; the launcher finds it there and
/// reads its version from Info.plist. Installing unpacks the package (a zip of the bundle with ditto, or a disk image with
/// hdiutil), ends a running copy, swaps the bundles (the old one comes back if that fails) and removes the quarantine flag;
/// a first install of an app that knows the install options (SETUP-08) then calls the app with "--configure" and the choices.
/// Removing ends the app and deletes the bundle and its LaunchAgent (autostart); the user data stays.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed class MacAppSystem : IAppSystem
{
    private static readonly string SystemApplications = "/Applications";

    private static string UserApplications => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications");

    public bool IsSupported => true;

    public InstalledApp? Detect(ThixApp app)
    {
        if (app.MacBundleName.Length == 0)
        {
            return null;
        }

        foreach (var folder in new[] { SystemApplications, UserApplications })
        {
            var bundle = Path.Combine(folder, app.MacBundleName);
            if (!Directory.Exists(bundle))
            {
                continue;
            }

            var info = ReadInfo(Path.Combine(bundle, "Contents", "Info.plist"));
            // A personal app is only the bundle whose identifier is its own: a bundle of the same name of another app is not taken.
            if (!InstallInfo.IsOwnBundle(app, info))
            {
                continue;
            }

            var version = InstallInfo.BundleVersion(app, info);
            return new InstalledApp(version, bundle, bundle);
        }

        return null;
    }

    public async Task InstallAsync(ThixApp app, string packageFile, InstalledApp? installed, AppSetupCommand setup, IProgress<string> progress, CancellationToken cancellationToken)
    {
        var work = Path.Combine(Path.GetDirectoryName(packageFile)!, "unpacked");
        DeleteFolder(work);
        Directory.CreateDirectory(work);

        progress.Report(T("Paket entpacken", "Unpacking the package"));
        await Task.Run(() => Unpack(packageFile, work), cancellationToken);
        var newBundle = Directory.GetDirectories(work, "*.app").OrderByDescending(path => Path.GetFileName(path) == app.MacBundleName).FirstOrDefault()
                        ?? throw new AppSystemException(F("Das Paket enthält keine {0}.", "The package holds no {0}.", app.MacBundleName));

        var target = installed?.Location is { Length: > 0 } location ? location : Path.Combine(TargetFolder(), app.MacBundleName);

        // never another app: the new bundle must be the app's own, and a first install never replaces a bundle that is not (personal apps)
        try
        {
            await Task.Run(() => InstallInfo.CheckBundles(app, ReadInfo(Path.Combine(newBundle, "Contents", "Info.plist")),
                installed is null && Directory.Exists(target) ? ReadInfo(Path.Combine(target, "Contents", "Info.plist")) : null), cancellationToken);
        }
        catch (AppSystemException)
        {
            DeleteFolder(work);
            throw;
        }

        await QuitAsync(app, target, progress);

        progress.Report(installed is null
            ? F("{0} nach {1} kopieren", "Copying {0} to {1}", app.Name, Path.GetDirectoryName(target))
            : F("{0} ersetzen", "Replacing {0}", app.Name));
        await Task.Run(() => Replace(target, newBundle), cancellationToken);
        DeleteFolder(work);

        if (setup.MacConfigureArguments is { } configure)
        {
            progress.Report(F("{0} einrichten", "Setting up {0}", app.Name));
            await ConfigureAsync(app, target, configure, cancellationToken);
        }
    }

    public async Task UninstallAsync(ThixApp app, InstalledApp installed, IProgress<string> progress, CancellationToken cancellationToken)
    {
        await QuitAsync(app, installed.Location, progress);
        progress.Report(F("{0} löschen", "Deleting {0}", app.MacBundleName));
        await Task.Run(() => Directory.Delete(installed.Location, recursive: true), cancellationToken);

        if (app.MacBundleId is { Length: > 0 } bundleId)
        {
            var launchAgent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents", bundleId + ".plist");
            if (File.Exists(launchAgent))
            {
                File.Delete(launchAgent);
                progress.Report(T("Autostart entfernt", "Autostart removed"));
            }
        }
    }

    /// <summary>In the menu bar: the app is not in the Dock. Every Thix app is there exactly while it has a window (TrayBehavior.ApplyDock).</summary>
    public AppActivity ActivityOf(ThixApp app, InstalledApp installed)
    {
        if (!TryRun("/usr/bin/pgrep", "-f", ExecutablesOf(installed.Location)))
        {
            return AppActivity.NotRunning;
        }

        try
        {
            return app.MacBundleId is { } bundleId && InstallInfo.IsMenuBarApp(Run("/usr/bin/lsappinfo", "list"), bundleId) ? AppActivity.InTray : AppActivity.InUse;
        }
        catch (Exception exception) when (exception is AppSystemException or System.ComponentModel.Win32Exception)
        {
            Log.Warning($"macOS does not say whether {app.Id} has a window: {exception.Message}");
            return AppActivity.InUse;
        }
    }

    public void Launch(ThixApp app, InstalledApp installed, bool inTray = false)
    {
        if (inTray)
        {
            Run("/usr/bin/open", "-g", installed.Location, "--args", app.TrayArgument);
        }
        else
        {
            Run("/usr/bin/open", installed.Location);
        }
    }

    /// <summary>
    /// The install options of SETUP-08: the copied app applies them itself – <c>&lt;bundle&gt;/Contents/MacOS/&lt;executable&gt;
    /// --configure …</c> – and ends; this waits for it (at most 2 minutes). Exit code 2: it refused the options, with the reason on stderr.
    /// </summary>
    private static async Task ConfigureAsync(ThixApp app, string bundle, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var info = ReadInfo(Path.Combine(bundle, "Contents", "Info.plist"));
        var name = info.TryGetValue("CFBundleExecutable", out var executableName) && executableName.Length > 0
            ? executableName
            : Path.GetFileNameWithoutExtension(app.MacBundleName);
        var executable = Path.Combine(bundle, "Contents", "MacOS", name);
        var startInfo = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Log.Info($"{executable} {string.Join(' ', arguments)}");
        Process? started;
        try
        {
            started = Process.Start(startInfo);
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new AppSystemException(F("{0} ist installiert, konnte aber nicht eingerichtet werden: {1}", "{0} is installed but could not be set up: {1}",
                app.Name, exception.Message), exception);
        }

        using var process = started ?? throw new AppSystemException(F("{0} ist installiert, konnte aber nicht eingerichtet werden.", "{0} is installed but could not be set up.", app.Name));
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errors = process.StandardError.ReadToEndAsync(cancellationToken);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            throw new AppSystemException(F("{0} ist installiert, reagierte beim Einrichten aber nicht mehr.", "{0} is installed but stopped responding while it was set up.", app.Name));
        }

        await Task.WhenAny(Task.WhenAll(output, errors), Task.Delay(TimeSpan.FromSeconds(1), CancellationToken.None));
        var reason = errors.IsCompletedSuccessfully ? errors.Result.Trim() : "";
        Log.Info($"{name} --configure ended with {process.ExitCode}{(reason.Length > 0 ? ": " + reason : "")}");
        if (process.ExitCode != 0)
        {
            throw new AppSystemException(reason.Length > 0
                ? F("{0} ist installiert, hat die Optionen aber abgelehnt: {1}", "{0} is installed but refused the options: {1}", app.Name, reason)
                : F("{0} ist installiert, das Einrichten endete aber mit dem Fehler {1}.", "{0} is installed but setting it up ended with error {1}.",
                    app.Name, process.ExitCode));
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // already gone
        }
    }

    /// <summary>/Applications when this user may write there (an administrator), otherwise ~/Applications.</summary>
    private static string TargetFolder()
    {
        try
        {
            var probe = Path.Combine(SystemApplications, $".matlauncher-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return SystemApplications;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Directory.CreateDirectory(UserApplications);
            return UserApplications;
        }
    }

    private static void Unpack(string packageFile, string work)
    {
        if (packageFile.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            Run("/usr/bin/ditto", "-x", "-k", packageFile, work);
            return;
        }

        var mountPoint = Path.Combine(work, ".mount");
        Directory.CreateDirectory(mountPoint);
        Run("/usr/bin/hdiutil", "attach", "-nobrowse", "-readonly", "-noautoopen", "-mountpoint", mountPoint, packageFile);
        try
        {
            foreach (var bundle in Directory.GetDirectories(mountPoint, "*.app"))
            {
                Run("/usr/bin/ditto", bundle, Path.Combine(work, Path.GetFileName(bundle)));
            }
        }
        finally
        {
            Run("/usr/bin/hdiutil", "detach", mountPoint, "-force");
        }
    }

    /// <summary>The old bundle goes aside, the new one takes its place; when that fails, the old one comes back.</summary>
    private static void Replace(string target, string newBundle)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var old = target + ".old";
        DeleteFolder(old);
        var hadOld = Directory.Exists(target);
        if (hadOld)
        {
            Directory.Move(target, old);
        }

        try
        {
            Run("/usr/bin/ditto", newBundle, target);
        }
        catch
        {
            DeleteFolder(target);
            if (hadOld)
            {
                Directory.Move(old, target);
            }

            throw;
        }

        DeleteFolder(old);
        TryRun("/usr/bin/xattr", "-dr", "com.apple.quarantine", target);
    }

    /// <summary>How the command lines of everything that runs from the bundle begin (pgrep, pkill).</summary>
    private static string ExecutablesOf(string bundle) => Path.Combine(bundle, "Contents", "MacOS") + "/";

    /// <summary>Asks a running app to quit (like ⌘Q), waits up to 15 s, then ends it.</summary>
    private static async Task QuitAsync(ThixApp app, string bundle, IProgress<string> progress)
    {
        var executables = ExecutablesOf(bundle);
        if (!TryRun("/usr/bin/pgrep", "-f", executables))
        {
            return;
        }

        progress.Report(F("{0} beenden", "Quitting {0}", app.Name));
        if (app.MacBundleId is { Length: > 0 } bundleId)
        {
            TryRun("/usr/bin/osascript", "-e", $"if application id \"{bundleId}\" is running then tell application id \"{bundleId}\" to quit");
        }

        for (var waited = 0; waited < 30 && TryRun("/usr/bin/pgrep", "-f", executables); waited++)
        {
            await Task.Delay(500);
        }

        TryRun("/usr/bin/pkill", "-f", executables);
    }

    /// <summary>The keys of Info.plist (a binary plist too: plutil turns it into JSON).</summary>
    private static Dictionary<string, string> ReadInfo(string plist)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(plist))
        {
            return values;
        }

        try
        {
            var json = Run("/usr/bin/plutil", "-convert", "json", "-o", "-", plist);
            using var document = JsonDocument.Parse(json);
            foreach (var property in document.RootElement.EnumerateObject().Where(property => property.Value.ValueKind == JsonValueKind.String))
            {
                values[property.Name] = property.Value.GetString() ?? "";
            }
        }
        catch (Exception exception) when (exception is AppSystemException or JsonException)
        {
            Log.Warning($"Could not read {plist}: {exception.Message}");
        }

        return values;
    }

    private static string Run(string program, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo) ?? throw new AppSystemException(F("{0} konnte nicht gestartet werden.", "{0} could not be started.", program));
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new AppSystemException(F("{0} meldet: {1}", "{0} reports: {1}", Path.GetFileName(program), errors.Trim()));
        }

        return output.Result;
    }

    private static bool TryRun(string program, params string[] arguments)
    {
        try
        {
            Run(program, arguments);
            return true;
        }
        catch (Exception exception) when (exception is AppSystemException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static void DeleteFolder(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
