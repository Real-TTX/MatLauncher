using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Core.Platform;

/// <summary>
/// A computer in memory, for the tests, the self test and the snapshots (<see cref="AppSystem.UseForTests"/>): installing
/// reads the sample package (<see cref="SampleGitHub"/>) and notes the app with its version, removing forgets it, starting
/// is counted. Nothing on the real computer is touched. Never used by the real app.
/// </summary>
internal sealed class SampleAppSystem : IAppSystem
{
    /// <summary>The folder the sample apps "live" in (only a name: nothing is written there).</summary>
    public string ProgramsFolder { get; init; } = OperatingSystem.IsMacOS() ? "/Applications" : @"C:\Users\Anna\AppData\Local\Programs";

    public Dictionary<string, InstalledApp> Installed { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The apps started, in order.</summary>
    public List<string> Launched { get; } = [];

    /// <summary>The apps started again in the tray, in order.</summary>
    public List<string> LaunchedInTray { get; } = [];

    /// <summary>The apps that are running with a window (tests).</summary>
    public HashSet<string> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The apps that are running in the tray, without a window (tests).</summary>
    public HashSet<string> InTray { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Simulates a setup that ends the app and then fails with this reason.</summary>
    public string? FailSetups { get; set; }

    /// <summary>Simulates a setup the user closed without installing (the setups that ask).</summary>
    public bool CancelSetups { get; set; }

    /// <summary>Holds every installation until it is released (tests of the busy state).</summary>
    public TaskCompletionSource? Hold { get; set; }

    /// <summary>How every package was run, in order: the app and the command the business layer chose (install options).</summary>
    public List<(string AppId, AppSetupCommand Setup)> Setups { get; } = [];

    /// <summary>Simulates a setup that refuses its options (exit code 2) with this reason.</summary>
    public string? RefuseOptions { get; set; }

    public bool IsSupported => true;

    /// <summary>Notes an app as installed (the sample state).</summary>
    public void Add(ThixApp app, string version)
    {
        var location = Path.Combine(ProgramsFolder, OperatingSystem.IsMacOS() ? app.MacBundleName : app.Name);
        var executable = OperatingSystem.IsMacOS() ? location : Path.Combine(location, app.WindowsExecutable);
        Installed[app.Id] = new InstalledApp(version, location, executable, $"\"{executable}\" --uninstall", $"\"{executable}\" --uninstall --quiet");
    }

    /// <summary>Apps whose installation is machine-wide (Windows: HKLM): a personal app is never found there.</summary>
    public HashSet<string> MachineWide { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The CFBundleIdentifier of an installed bundle (macOS), when it is not the app's own: a personal app is not found then.</summary>
    public Dictionary<string, string> BundleIdentifiers { get; } = new(StringComparer.OrdinalIgnoreCase);

    public InstalledApp? Detect(ThixApp app)
    {
        lock (Installed)
        {
            // the rules of the real systems (InstallInfo): a personal app only under HKCU and only with its own bundle identifier
            var hive = MachineWide.Contains(app.Id) ? UninstallHive.LocalMachine : UninstallHive.CurrentUser;
            if (!InstallInfo.UninstallHives(app).Contains(hive) || !InstallInfo.IsOwnBundle(app, BundleInfoOf(app)))
            {
                return null;
            }

            return Installed.GetValueOrDefault(app.Id);
        }
    }

    /// <summary>The Info.plist of the bundle that is there for <paramref name="app"/>: its own identifier unless <see cref="BundleIdentifiers"/> says otherwise.</summary>
    private Dictionary<string, string> BundleInfoOf(ThixApp app) =>
        BundleIdentifiers.TryGetValue(app.Id, out var identifier) ? new() { ["CFBundleIdentifier"] = identifier } : OwnBundleInfo(app);

    private static Dictionary<string, string> OwnBundleInfo(ThixApp app) =>
        app.MacBundleId is { } bundleId ? new() { ["CFBundleIdentifier"] = bundleId } : [];

    public async Task InstallAsync(ThixApp app, string packageFile, InstalledApp? installed, AppSetupCommand setup, IProgress<string> progress, CancellationToken cancellationToken)
    {
        progress.Report(installed is null ? F("{0} wird installiert", "Installing {0}", app.Name) : F("{0} wird aktualisiert", "Updating {0}", app.Name));

        // like macOS: a first install never replaces a bundle of the same name that is another app (the sample package is the app's own)
        lock (Installed)
        {
            InstallInfo.CheckBundles(app, OwnBundleInfo(app), installed is null && BundleIdentifiers.ContainsKey(app.Id) ? BundleInfoOf(app) : null);
        }

        lock (Setups)
        {
            Setups.Add((app.Id, setup));
        }

        if (RefuseOptions is { } reason && setup.WindowsArguments.Any(argument => argument.Contains('=', StringComparison.Ordinal)))
        {
            throw new AppSystemException(F("Das Setup von {0} lehnt die Optionen ab: {1}", "The setup of {0} refuses the options: {1}", app.Name, reason));
        }

        if (Hold is { } hold)
        {
            await hold.Task.WaitAsync(cancellationToken);
        }

        if (CancelSetups && !app.InstallsQuietly)
        {
            return;
        }

        // every setup ends the running app first
        Running.Remove(app.Id);
        InTray.Remove(app.Id);
        if (FailSetups is { } failure)
        {
            throw new AppSystemException(failure);
        }

        var package = SampleGitHub.ReadPackage(packageFile) ?? throw new AppSystemException("Das Paket ist kein Beispielpaket.");
        if (package.AppId != app.Id)
        {
            throw new AppSystemException($"Das Paket gehört zu {package.AppId}.");
        }

        lock (Installed)
        {
            Add(app, package.Version);
        }
    }

    public Task UninstallAsync(ThixApp app, InstalledApp installed, IProgress<string> progress, CancellationToken cancellationToken)
    {
        progress.Report(F("{0} wird entfernt", "Removing {0}", app.Name));
        lock (Installed)
        {
            Installed.Remove(app.Id);
        }

        return Task.CompletedTask;
    }

    public AppActivity ActivityOf(ThixApp app, InstalledApp installed) =>
        Running.Contains(app.Id) ? AppActivity.InUse : InTray.Contains(app.Id) ? AppActivity.InTray : AppActivity.NotRunning;

    public void Launch(ThixApp app, InstalledApp installed, bool inTray = false)
    {
        lock (Launched)
        {
            if (inTray)
            {
                InTray.Add(app.Id);
                LaunchedInTray.Add(app.Id);
            }
            else
            {
                Launched.Add(app.Id);
            }
        }
    }
}
