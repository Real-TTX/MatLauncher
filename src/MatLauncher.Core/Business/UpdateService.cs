using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Core.Business;

/// <summary>What a check found. <paramref name="CanInstall"/>: MatLauncher can install the update itself; false: the person downloads it from the release page.
/// <paramref name="HasFailed"/>: it was tried before, and the build that runs is still the older one.</summary>
public sealed record UpdateCheckResult(bool IsUpdateAvailable, string Message, UpdateManifest? Manifest = null, bool CanInstall = true, bool HasFailed = false);

/// <summary>
/// Over-the-air updates of MatLauncher itself from GitHub releases. Each channel has one rolling release whose files every
/// build replaces: "release-channel" (branch main) and "nightly-channel" (branch dev), with the manifest
/// matlauncher-update.json. A build only looks at its own channel; local builds never update themselves.
///
/// Windows: the package is the new MatLauncher.exe itself, started with "--update" (InstallService): it ends the running
/// MatLauncher, replaces the program file and starts it again in the tray.
/// macOS: the package is the zipped MatLauncher.app; a small script replaces the bundle once MatLauncher has ended and
/// opens it again (<see cref="MacAppBundle"/>). The user data stays as it is on both.
/// </summary>
public static class UpdateService
{
    public const string ManifestFileName = "matlauncher-update.json";

    /// <summary>The Windows program started by an update installs itself silently (InstallService).</summary>
    public const string WindowsUpdateArgument = "--update";

    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    private static Func<string, CancellationToken, Task> _startInstaller = StartInstallerAsync;
    private static Func<bool> _canReplaceProgram = CanReplaceProgram;

    public static DateTimeOffset? LastCheck { get; private set; }

    public static UpdateCheckResult? LastResult { get; private set; }

    /// <summary>The package name of this platform: win-x64, osx-arm64, osx-x64 or linux-x64 (the apps use the same keys).</summary>
    public static string PlatformKey { get; internal set; } =
        (OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux") + "-" +
        (RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64");

    public static string ReleasePageUrl(string channel) => $"https://github.com/{AppInfo.Repository}/releases/tag/{channel}-channel";

    /// <summary>A Mac app only updates itself as an app bundle (not when started with "dotnet run").</summary>
    public static bool CanUpdate => !AppInfo.IsLocalBuild && !AccessPolicy.AreUpdatesDisabled &&
                                    (OperatingSystem.IsWindows() || (OperatingSystem.IsMacOS() && MacAppBundle.Current is not null) ||
                                     (OperatingSystem.IsLinux() && LinuxApp.Current is not null));

    /// <summary>
    /// Whether an update may be installed without asking: MatLauncher can replace itself, and this build was not tried before. Nobody asks between the check and the
    /// restart: a MatLauncher that comes back as the old build would else download the same package again, end itself again, and so on.
    /// </summary>
    public static bool MayInstallAutomatically(UpdateManifest manifest) => _canReplaceProgram() && !WasAttempted(manifest);

    /// <summary>The installation of this build was started and the build that runs is still older: it failed.</summary>
    private static bool WasAttempted(UpdateManifest manifest)
    {
        try
        {
            return File.Exists(AttemptMarker) && File.ReadAllText(AttemptMarker).Trim() == Attempt(manifest);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Before the installation starts: whatever stops it leaves the old build, which finds this line again.</summary>
    private static void RememberAttempt(UpdateManifest manifest)
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        File.WriteAllText(AttemptMarker, Attempt(manifest));
    }

    private static string Attempt(UpdateManifest manifest) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{manifest.Channel} {manifest.BuildNumber}");

    /// <summary>Beside the settings and not in the update folder, which may be emptied at a start.</summary>
    private static string AttemptMarker => Path.Combine(AppPaths.DataDirectory, "update-attempt");

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        AccessPolicy.EnsureUpdatesAllowed();
        if (AppInfo.IsLocalBuild)
        {
            return Remember(new UpdateCheckResult(false, T("Lokaler Build – keine automatischen Updates.", "Local build – no automatic updates.")));
        }

        try
        {
            var manifest = await ReleaseFeed.ReadManifestAsync(AppInfo.Repository, AppInfo.Channel, ManifestFileName, cancellationToken);
            if (manifest is null)
            {
                return Remember(new UpdateCheckResult(false, T("Im Kanal gibt es noch keine Version.", "There is no version in the channel yet.")));
            }

            if (!IsNewer(manifest, AppInfo.Channel, AppInfo.BuildNumber))
            {
                return Remember(new UpdateCheckResult(false, T("MatLauncher ist aktuell.", "MatLauncher is up to date.")));
            }

            return Remember(manifest.PackageFor(PlatformKey) is null
                ? new UpdateCheckResult(false, F("Version {0} gibt es noch nicht für dieses System ({1}).", "Version {0} is not available for this system yet ({1}).", manifest.Version, PlatformKey))
                : Available(manifest));
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            Log.Warning($"Update check failed: {exception.Message}");
            return Remember(new UpdateCheckResult(false, T("Update-Prüfung fehlgeschlagen – keine Verbindung zu GitHub?", "Update check failed – no connection to GitHub?")));
        }
    }

    private static UpdateCheckResult Available(UpdateManifest manifest)
    {
        if (!_canReplaceProgram())
        {
            return new UpdateCheckResult(true, DownloadText(manifest), manifest, CanInstall: false);
        }

        var hasFailed = WasAttempted(manifest);
        return new UpdateCheckResult(true, hasFailed
            ? F("Version {0} ließ sich nicht installieren. Neuer Versuch oder Download von GitHub.", "Version {0} couldn’t be installed. Try again or download it from GitHub.", manifest.Version)
            : F("Version {0} ist verfügbar.", "Version {0} is available.", manifest.Version), manifest, HasFailed: hasFailed);
    }

    /// <summary>MatLauncher.app lies where this person may not write: they replace it by hand.</summary>
    private static string DownloadText(UpdateManifest manifest) =>
        F("Version {0} ist da: von GitHub laden und MatLauncher in „Programme“ ziehen.", "Version {0} is out: download it from GitHub and drag MatLauncher to Applications.", manifest.Version);

    private static bool CanReplaceProgram() => !OperatingSystem.IsMacOS() || MacAppBundle.CanReplace(MacAppBundle.Current, MacAppBundle.IsWritable);

    /// <summary>Same channel and a higher build number (build numbers only grow).</summary>
    public static bool IsNewer(UpdateManifest manifest, string channel, int buildNumber) =>
        string.Equals(manifest.Channel, channel, StringComparison.OrdinalIgnoreCase) && manifest.BuildNumber > buildNumber;

    /// <summary>
    /// Downloads the new version, checks its SHA-256 and starts its installation. The caller ends the application right
    /// afterwards (Windows: the update would end it anyway; macOS: the bundle is replaced once it has ended). <paramref name="beforeStart"/>
    /// runs between the download and the start: there the launcher waits until no app is being installed (UpdateCoordinator, AppService.TryPauseActions).
    /// </summary>
    public static async Task DownloadAndStartInstallerAsync(UpdateManifest manifest, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default, bool showWindowAfter = false, Func<Task>? beforeStart = null)
    {
        AccessPolicy.EnsureUpdatesAllowed();
        if (!_canReplaceProgram())
        {
            throw new BusinessException(DownloadText(manifest)); // before anything is downloaded
        }

        try
        {
            await DownloadAndStartAsync(manifest, progress, cancellationToken, showWindowAfter, beforeStart);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            Log.Error($"Update to {manifest.Version} failed", exception);
            throw new BusinessException(T("GitHub antwortet nicht.", "GitHub doesn’t answer."));
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            Log.Error($"Update to {manifest.Version} failed", exception);
            throw new BusinessException(exception.Message);
        }
    }

    private static async Task DownloadAndStartAsync(UpdateManifest manifest, IProgress<double>? progress, CancellationToken cancellationToken, bool showWindowAfter, Func<Task>? beforeStart)
    {
        var (version, packagePath) = await DownloadUpdateAsync(manifest, progress, cancellationToken);
        if (beforeStart is not null)
        {
            await beforeStart();
        }

        Log.Info($"Starting update to {version}");
        // Before the new program starts: on Windows it ends this one at once.
        if (showWindowAfter)
        {
            ShowWindowAfterUpdate();
        }

        RememberAttempt(manifest);
        await _startInstaller(packagePath, cancellationToken);
    }

    /// <summary>Hands a checked package to the system: the setup on Windows, the script that swaps the bundle on macOS.</summary>
    private static async Task StartInstallerAsync(string packagePath, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsLinux())
        {
            await Task.Run(() =>
            {
                if (OperatingSystem.IsLinux())
                {
                    LinuxApp.StartReplacement(packagePath, AppPaths.UpdateDirectory, Path.Combine(AppPaths.LogDirectory, "update.log"), "--tray");
                }
            }, cancellationToken);
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            // unpacking takes a moment: not on the UI thread
            await Task.Run(() =>
            {
                if (OperatingSystem.IsMacOS())
                {
                    MacAppBundle.StartReplacement(packagePath);
                }
            }, cancellationToken);
            return;
        }

        // Windows checks a freshly downloaded program inside CreateProcess, which can take seconds: off the UI thread.
        await Task.Run(() => Process.Start(new ProcessStartInfo(packagePath, WindowsUpdateArgument)
        {
            UseShellExecute = false,
            WorkingDirectory = AppPaths.UpdateDirectory,
        })?.Dispose(), cancellationToken);
    }

    /// <summary>
    /// Downloads the update into the update folder and checks its SHA-256; returns the version it holds and its path. The check that found
    /// <paramref name="manifest"/> may be hours old and a newer build may have replaced the package of the rolling channel since: then once
    /// more with the manifest of now. A package that does not match its own manifest is damaged (BusinessException).
    /// </summary>
    internal static async Task<(string Version, string PackagePath)> DownloadUpdateAsync(UpdateManifest manifest, IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        try
        {
            try
            {
                return (manifest.Version, await DownloadPackageAsync(manifest, progress, cancellationToken));
            }
            catch (ChecksumMismatchException)
            {
                var fresh = await ReadFreshManifestAsync(cancellationToken);
                if (fresh is null || !IsNewer(fresh, AppInfo.Channel, AppInfo.BuildNumber) ||
                    string.Equals(fresh.PackageFor(PlatformKey)?.Sha256, manifest.PackageFor(PlatformKey)?.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw; // the same build: the download is damaged
                }

                Log.Warning($"Update {manifest.Version} was replaced by {fresh.Version} since the check: downloading that one");
                return (fresh.Version, await DownloadPackageAsync(fresh, progress, cancellationToken));
            }
        }
        catch (FeedException exception)
        {
            throw new BusinessException(exception.Message);
        }
    }

    /// <summary>Downloads the package of <paramref name="manifest"/> for this system into the update folder and checks it; returns its path.</summary>
    private static async Task<string> DownloadPackageAsync(UpdateManifest manifest, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var package = manifest.PackageFor(PlatformKey);
        if (package is null || !ReleaseFeed.IsSafeFileName(package.File) || package.Sha256.Length != 64)
        {
            throw new BusinessException(T("Die Update-Information ist ungültig.", "The update information is invalid."));
        }

        var packagePath = Path.Combine(AppPaths.UpdateDirectory, package.File);
        var url = $"https://github.com/{AppInfo.Repository}/releases/download/{manifest.Channel}-channel/{package.File}";
        // on a worker thread: creating and closing a freshly written program can wait for the virus scanner
        await Task.Run(() => ReleaseFeed.DownloadAsync(url, packagePath, package.Sha256, progress, cancellationToken), CancellationToken.None);
        return packagePath;
    }

    /// <summary>The manifest of the channel as it is now; null when it cannot be read (the first error then stands).</summary>
    private static async Task<UpdateManifest?> ReadFreshManifestAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await ReleaseFeed.ReadManifestAsync(AppInfo.Repository, AppInfo.Channel, ManifestFileName, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or System.Text.Json.JsonException ||
                                          exception is TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            Log.Warning($"The update manifest could not be read again: {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// The update was asked for in the window (or the window was open): the MatLauncher the update starts again shows its window instead
    /// of waiting in the tray. A marker in the update folder carries this over the restart (the restart itself always says "--tray").
    /// Only MatLauncher's own update: how it starts the apps it installs is not touched.
    /// </summary>
    public static void ShowWindowAfterUpdate()
    {
        Directory.CreateDirectory(AppPaths.UpdateDirectory);
        File.WriteAllText(ShowMarker, DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>True once after an update that should show the window (a marker older than 15 minutes is stale); the marker goes.</summary>
    public static bool TakeShowWindowAfterUpdate()
    {
        if (!File.Exists(ShowMarker))
        {
            return false;
        }

        try
        {
            var written = File.GetLastWriteTimeUtc(ShowMarker);
            File.Delete(ShowMarker);
            return DateTime.UtcNow - written < TimeSpan.FromMinutes(15);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string ShowMarker => Path.Combine(AppPaths.UpdateDirectory, "show-window-after-update");

    private static UpdateCheckResult Remember(UpdateCheckResult result)
    {
        LastCheck = AppClock.Now;
        LastResult = result;
        return result;
    }

    /// <summary>Tests see which package would start instead of starting it, and say whether MatLauncher may replace itself; disposing restores both.</summary>
    internal static IDisposable UseInstallerForTests(Action<string> start, bool canReplaceProgram = true)
    {
        _startInstaller = (packagePath, _) =>
        {
            start(packagePath);
            return Task.CompletedTask;
        };
        _canReplaceProgram = () => canReplaceProgram;
        return new InstallerRestore();
    }

    private sealed class InstallerRestore : IDisposable
    {
        public void Dispose() => (_startInstaller, _canReplaceProgram) = (StartInstallerAsync, CanReplaceProgram);
    }
}
