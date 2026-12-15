using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Core.Business;

/// <summary>
/// MatLauncher was called ThixLauncher until build 0.1.212 (exe, setup, bundle info.schmoldt.thixlauncher, folders, manifest
/// thixlauncher-update.json). An installed ThixLauncher still asks release-channel/thixlauncher-update.json: the desktop workflow writes
/// that manifest too, pointing at MatLauncherSetup.exe / MatLauncher-macOS-*.zip, so the old updater installs MatLauncher (Windows: it
/// starts the setup with "--update"; macOS: it swaps the content of ThixLauncher.app for MatLauncher.app – the bundle keeps its old name).
/// Here MatLauncher takes over what the old one leaves:
///  - <see cref="AdoptData"/> (setup and every start, once): the data folder ThixLauncher → MatLauncher (settings with channel, window,
///    favourites and the cloud, the personal apps' cache, the store's pictures; not downloads, updates, logs), the device token protected
///    again under MatLauncher's names (DPAPI entropy, Keychain service). Only when MatLauncher has no settings of its own yet.
///  - <see cref="ChoicesOfOldInstallation"/>: the first install of MatLauncher keeps the old autostart and desktop shortcut.
///  - <see cref="RemoveOldInstallation"/> (start of the installed MatLauncher): ends a running ThixLauncher, carries its autostart and
///    desktop shortcut over, removes its autostart, shortcuts, uninstall entry, program folder (macOS: its bundle, LaunchAgent and Keychain
///    entry) and – once adopted – its data folder.
///  - <see cref="OldBundleToRename"/> (macOS): MatLauncher runs from …/ThixLauncher.app – it moves itself to MatLauncher.app and opens again.
/// The apps installed with ThixLauncher are their own installations: nothing to move, MatLauncher finds them as before.
/// </summary>
public static class LegacyLauncher
{
    public const string OldProductName = "ThixLauncher";
    internal const string OldExecutableName = "ThixLauncher.exe";
    internal const string OldExitSignalName = "ThixLauncher.Exit";
    internal const string OldRunValueName = "ThixLauncher";
    internal const string OldBundleName = "ThixLauncher.app";
    internal const string OldBundleId = "info.schmoldt.thixlauncher";
    internal const string OldKeychainService = "info.schmoldt.thixlauncher.cloud";
    internal static readonly byte[] OldTokenEntropy = "ThixLauncher.MatCloud.DeviceToken"u8.ToArray();

    /// <summary>Written into MatLauncher's data folder once the old data was looked at (adopted or not needed).</summary>
    internal const string AdoptedMarker = "adopted-from-thixlauncher";

    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string DefaultUninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ThixLauncher";

    /// <summary>What is not copied from the old data folder: packages in passing and the old logs.</summary>
    private static readonly HashSet<string> SkippedFolders = new(["downloads", "updates", "logs"], StringComparer.OrdinalIgnoreCase);

    private static Locations? _testLocations;

    /// <summary>ThixLauncher's data folder (%LocalAppData%\ThixLauncher, ~/Library/Application Support/ThixLauncher).</summary>
    public static string OldDataDirectory => _testLocations?.DataDirectory ?? Path.Combine(UserFolder(), OldProductName);

    /// <summary>Windows: %LocalAppData%\Programs\ThixLauncher.</summary>
    public static string OldProgramFolder => _testLocations?.ProgramFolder ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", OldProductName);

    public static string OldStartMenuShortcut => _testLocations?.StartMenuShortcut ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), OldProductName + ".lnk");

    public static string OldDesktopShortcut => _testLocations?.DesktopShortcut ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), OldProductName + ".lnk");

    /// <summary>macOS: ~/Library/LaunchAgents/info.schmoldt.thixlauncher.plist.</summary>
    public static string OldLaunchAgentFile => _testLocations?.LaunchAgentFile ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents", OldBundleId + ".plist");

    /// <summary>macOS: where an old ThixLauncher.app may lie.</summary>
    public static IReadOnlyList<string> OldBundleCandidates => _testLocations?.BundleFolders.Select(folder => Path.Combine(folder, OldBundleName)).ToList() ??
    [
        Path.Combine("/Applications", OldBundleName),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications", OldBundleName),
    ];

    private static string UninstallKeyPath => _testLocations?.UninstallKeyPath ?? DefaultUninstallKeyPath;

    /// <summary>
    /// Only the installed MatLauncher takes over (never a development run, a run with its own data folder, the self test or a snapshot):
    /// Windows the program in %LocalAppData%\Programs\MatLauncher, macOS an app bundle.
    /// </summary>
    public static bool AppliesTo(string executablePath)
    {
        if (_testLocations is not null)
        {
            return true;
        }

        if (AppPaths.HasOverride || AppInfo.IsLocalBuild)
        {
            return false;
        }

        return OperatingSystem.IsWindows() ? InstallService.IsInstalledExecutable(executablePath) : OperatingSystem.IsMacOS() && MacAppBundle.BundleOf(executablePath) is not null;
    }

    /// <summary>
    /// Takes ThixLauncher's data over once (the marker <see cref="AdoptedMarker"/>): copied when the old folder has settings and MatLauncher
    /// none yet, the device token protected again for MatLauncher. Returns true when data was copied. Never throws: what cannot be copied
    /// is logged and MatLauncher starts with its defaults.
    /// </summary>
    public static bool AdoptData()
    {
        var marker = Path.Combine(AppPaths.DataDirectory, AdoptedMarker);
        try
        {
            if (File.Exists(marker))
            {
                return false;
            }

            var oldSettings = Path.Combine(OldDataDirectory, "settings.json");
            var adopt = File.Exists(oldSettings) && !File.Exists(AppPaths.SettingsFile);
            if (adopt)
            {
                CopyData(OldDataDirectory, AppPaths.DataDirectory);
                SettingsStore.Reset();
                CloudService.AdoptLegacyToken();
                Log.Info($"ThixLauncher's settings taken over from {OldDataDirectory}");
            }

            if (adopt || Directory.Exists(OldDataDirectory) || File.Exists(AppPaths.SettingsFile))
            {
                Directory.CreateDirectory(AppPaths.DataDirectory);
                File.WriteAllText(marker, DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            }

            return adopt;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"ThixLauncher's settings could not be taken over: {exception.Message}");
            return false;
        }
    }

    /// <summary>
    /// The install options of an old ThixLauncher on this computer – its autostart and desktop shortcut as they are – for the first install
    /// of MatLauncher, the automatic updates as the adopted settings say (<see cref="AdoptData"/> runs first); null when there is none.
    /// </summary>
    public static InstallChoices? ChoicesOfOldInstallation()
    {
        if (!IsOldInstallationPresent())
        {
            return null;
        }

        return new InstallChoices(
            DesktopShortcut: OperatingSystem.IsWindows() ? File.Exists(OldDesktopShortcut) : null,
            Autostart: HasOldAutostart(),
            AutomaticUpdates: SettingsService.Get().InstallUpdatesAutomatically);
    }

    /// <summary>
    /// Removes what is left of ThixLauncher (see the class). Its autostart and desktop shortcut are carried over to
    /// <paramref name="executablePath"/> (the installed MatLauncher) first. Returns the steps taken (for the log and the tests).
    /// </summary>
    public static IReadOnlyList<string> RemoveOldInstallation(string executablePath)
    {
        var steps = new List<string>();
        try
        {
            StopOldProcesses(steps);
            if (HasOldAutostart())
            {
                if (!AutostartService.IsEnabled())
                {
                    AutostartService.WriteEntry(executablePath);
                    steps.Add("autostart carried over");
                }

                RemoveOldAutostart();
                steps.Add("old autostart removed");
            }

            if (OperatingSystem.IsWindows())
            {
                RemoveWindowsInstallation(steps);
            }
            else if (OperatingSystem.IsMacOS())
            {
                RemoveMacBundles(executablePath, steps);
            }

            // the data only once it was adopted (or MatLauncher had its own): never lose settings that were not copied
            if (File.Exists(Path.Combine(AppPaths.DataDirectory, AdoptedMarker)) && Directory.Exists(OldDataDirectory) && DeleteFolder(OldDataDirectory))
            {
                steps.Add("old data folder removed");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Warning($"ThixLauncher could not be removed completely: {exception.Message}");
        }

        if (steps.Count > 0)
        {
            Log.Info($"Old ThixLauncher: {string.Join(", ", steps)}");
        }

        return steps;
    }

    /// <summary>
    /// macOS: the old updater put MatLauncher into ThixLauncher.app (it replaces the bundle it runs from). Returns that bundle – the caller
    /// moves it to MatLauncher.app beside it with <see cref="MacAppBundle.StartRename"/> and ends – or null.
    /// </summary>
    public static string? OldBundleToRename(string executablePath)
    {
        var bundle = MacAppBundle.BundleOf(executablePath);
        return bundle is not null && string.Equals(Path.GetFileName(bundle), OldBundleName, StringComparison.OrdinalIgnoreCase) ? bundle : null;
    }

    /// <summary>MatLauncher.app beside <paramref name="oldBundle"/>.</summary>
    public static string RenamedBundle(string oldBundle) => Path.Combine(Path.GetDirectoryName(oldBundle)!, "MatLauncher.app");

    /// <summary>Redirects every old place for tests (a folder of the test, the autostart in memory); null = the real places.</summary>
    internal static void UseLocationsForTests(string? folder, bool oldAutostart = false)
    {
        _testLocations = folder is null ? null : new Locations(
            Path.Combine(folder, "ThixLauncher-data"),
            Path.Combine(folder, "Programs", OldProductName),
            Path.Combine(folder, "StartMenu", OldProductName + ".lnk"),
            Path.Combine(folder, "Desktop", OldProductName + ".lnk"),
            Path.Combine(folder, "LaunchAgents", OldBundleId + ".plist"),
            [Path.Combine(folder, "Applications")],
            @"Software\MatLauncherTests\LegacyUninstall\" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folder)))[..16])
        {
            Autostart = oldAutostart,
        };
    }

    /// <summary>Tests: the old autostart entry (in memory) and the processes the migration stopped.</summary>
    internal static bool? OldAutostartForTests => _testLocations?.Autostart;

    internal static bool IsOldInstallationPresent() =>
        OperatingSystem.IsWindows()
            ? File.Exists(Path.Combine(OldProgramFolder, OldExecutableName)) || HasUninstallEntry()
            : OldBundleCandidates.Any(IsOldBundle);

    internal static bool HasOldAutostart()
    {
        if (_testLocations is not null)
        {
            return _testLocations.Autostart;
        }

        if (OperatingSystem.IsWindows())
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(OldRunValueName) is string command && command.Length > 0;
        }

        return OperatingSystem.IsMacOS() && File.Exists(OldLaunchAgentFile);
    }

    /// <summary>A ThixLauncher.app that is still the old app (its own bundle id), not one the old updater filled with MatLauncher.</summary>
    internal static bool IsOldBundle(string bundle)
    {
        var plist = Path.Combine(bundle, "Contents", "Info.plist");
        return File.Exists(plist) && File.ReadAllText(plist).Contains($"<string>{OldBundleId}</string>", StringComparison.Ordinal);
    }

    private static void RemoveOldAutostart()
    {
        if (_testLocations is not null)
        {
            _testLocations.Autostart = false;
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            key?.DeleteValue(OldRunValueName, throwOnMissingValue: false);
        }
        else if (File.Exists(OldLaunchAgentFile))
        {
            File.Delete(OldLaunchAgentFile);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void RemoveWindowsInstallation(List<string> steps)
    {
        if (File.Exists(OldDesktopShortcut))
        {
            if (!InstallService.HasDesktopShortcut)
            {
                InstallService.SetDesktopShortcut(true);
                steps.Add("desktop shortcut carried over");
            }

            DeleteFile(OldDesktopShortcut);
            steps.Add("old desktop shortcut removed");
        }

        if (File.Exists(OldStartMenuShortcut))
        {
            DeleteFile(OldStartMenuShortcut);
            steps.Add("old Start menu entry removed");
        }

        if (HasUninstallEntry())
        {
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);
            steps.Add("old uninstall entry removed");
        }

        if (Directory.Exists(OldProgramFolder) && DeleteFolder(OldProgramFolder))
        {
            steps.Add("old program folder removed");
        }
    }

    private static void RemoveMacBundles(string executablePath, List<string> steps)
    {
        var own = MacAppBundle.BundleOf(executablePath);
        foreach (var bundle in OldBundleCandidates)
        {
            if (!string.Equals(bundle, own, StringComparison.Ordinal) && IsOldBundle(bundle) && DeleteFolder(bundle))
            {
                steps.Add($"old bundle {bundle} removed");
            }
        }
    }

    private static bool HasUninstallEntry()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        using var key = Registry.CurrentUser.OpenSubKey(UninstallKeyPath);
        return key is not null;
    }

    /// <summary>A running ThixLauncher (tray / menu bar) is asked to end (Windows: its exit signal), then ended.</summary>
    private static void StopOldProcesses(List<string> steps)
    {
        if (_testLocations is not null)
        {
            return; // tests never touch processes
        }

        var running = Process.GetProcessesByName(OldProductName).Where(process => process.Id != Environment.ProcessId).ToList();
        if (running.Count == 0)
        {
            return;
        }

        if (OperatingSystem.IsWindows() && EventWaitHandle.TryOpenExisting(OldExitSignalName, out var exitSignal))
        {
            exitSignal.Set();
            exitSignal.Dispose();
        }

        foreach (var process in running)
        {
            try
            {
                if (!process.WaitForExit(TimeSpan.FromSeconds(10)))
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(TimeSpan.FromSeconds(10));
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // already gone
            }
            finally
            {
                process.Dispose();
            }
        }

        steps.Add("running ThixLauncher ended");
    }

    /// <summary>Copies the old data folder without downloads, updates and logs; settings.json last (it says "adopted").</summary>
    private static void CopyData(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var folder in Directory.GetDirectories(source))
        {
            if (!SkippedFolders.Contains(Path.GetFileName(folder)))
            {
                CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
            }
        }

        foreach (var file in Directory.GetFiles(source))
        {
            var name = Path.GetFileName(file);
            if (!name.Equals("settings.json", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(file, Path.Combine(target, name), overwrite: true);
            }
        }

        var settings = Path.Combine(target, "settings.json");
        File.Copy(Path.Combine(source, "settings.json"), settings + ".tmp", overwrite: true);
        File.Move(settings + ".tmp", settings, overwrite: true);
    }

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var folder in Directory.GetDirectories(source))
        {
            CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
        }
    }

    private static void DeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not delete {path}: {exception.Message}");
        }
    }

    /// <summary>True when the folder is gone; a file still in use (the setup that just ended) leaves it for the next start.</summary>
    private static bool DeleteFolder(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(path, recursive: true);
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (attempt >= 5)
                {
                    Log.Warning($"Could not delete {path} (next start again): {exception.Message}");
                    return false;
                }

                Thread.Sleep(1000);
            }
        }
    }

    private static string UserFolder() => OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support")
        : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    private sealed record Locations(
        string DataDirectory,
        string ProgramFolder,
        string StartMenuShortcut,
        string DesktopShortcut,
        string LaunchAgentFile,
        IReadOnlyList<string> BundleFolders,
        string UninstallKeyPath)
    {
        public bool Autostart { get; set; }
    }
}
