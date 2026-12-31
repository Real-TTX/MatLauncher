using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;
using MatLauncher.Core.Platform;

namespace MatLauncher.Core.Business;

/// <summary>
/// The apps on this computer – the built-in ones of <see cref="AppCatalog"/> and the personal ones of the signed-in account
/// (<see cref="CatalogService"/>): what is installed (asked from the system), what their channel offers (read from GitHub, for a
/// personal app from the store on thixapps.de), and the actions – install, update, remove, start. Every action checks here what may
/// happen (policy, platform, state, the access to a personal app, a checksum for every package and the release signature of a personal
/// one), whatever the UI shows or hides. One action per app at a time; the state of each app is kept in memory and <see cref="Changed"/>
/// tells the UI (from any thread), <see cref="AppsChanged"/> when the list itself changed.
/// Everything that asks the system (registry, Windows Installer, files, processes) runs on a worker thread, never on the
/// caller's: the UI thread only reads the state kept here, and <see cref="Gate"/> is never held across a call to the system.
/// </summary>
public static class AppService
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, Entry> Entries = new(StringComparer.OrdinalIgnoreCase);
    private static Task? _refresh;
    private static Task? _detection;
    private static bool _hasDetected;
    private static bool _isUpdatingAll;
    private static bool _actionsPaused;
    /// <summary>Apps whose update waits until they are closed (<see cref="UpdateWhenClosed"/>), in the order they were put aside.</summary>
    private static readonly List<string> WaitingForClose = [];
    private static IReadOnlyList<ThixApp> _lastApps = AppCatalog.Apps;

    /// <summary>
    /// <see cref="BusinessException.Field"/> of the refusal to update an app that is open (<see cref="InstallAsync"/> without closeIfOpen):
    /// the UI asks then – close it and update, update it when it is closed, or leave it.
    /// </summary>
    public const string AppIsOpen = "app-is-open";

    private static string PausedMessage => T("MatLauncher wird gerade aktualisiert und startet gleich neu – bitte danach noch einmal.", "MatLauncher is being updated and restarts in a moment – please try again after that.");

    /// <summary>Counts <see cref="ResetForTests"/>: a detection of an earlier test does not write into the next one.</summary>
    private static int _generation;

    static AppService() => CatalogService.Changed += (_, _) => OnCatalogChanged();

    /// <summary>Raised after every change of an app's state (any thread).</summary>
    public static event EventHandler? Changed;

    /// <summary>
    /// Raised when the set of <see cref="Apps"/> or an app in it changed (any thread): after a new catalog of personal apps, a sign-in or
    /// sign-out, or a detection that shows or hides a personal app. The pages reconcile their cards with it.
    /// </summary>
    public static event EventHandler? AppsChanged;

    /// <summary>
    /// The apps shown: the built-in apps the store does not hide here (or that are installed – docs/PERSONAL-APPS.md §12), then the visible
    /// personal ones (granted, or installed – <see cref="CatalogService.IsVisible"/>; those of the catalog first, then retained ones, each by id).
    /// </summary>
    public static IReadOnlyList<ThixApp> Apps
    {
        get
        {
            var known = CatalogService.KnownApps;
            if (known.Count == 0 && !CatalogService.HidesAny)
            {
                return AppCatalog.Apps;
            }

            HashSet<string> installed;
            lock (Gate)
            {
                installed = InstalledIdsUnderGate();
            }

            return [.. AppCatalog.Apps.Concat(known).Where(app => CatalogService.IsVisible(app, installed.Contains(app.Id)))];
        }
    }

    /// <summary>The app with this id: a built-in one or a personal one the launcher knows (also a hidden one: it can still be removed or started).</summary>
    public static ThixApp? Find(string appId) =>
        AppCatalog.Find(appId) ?? CatalogService.KnownApps.FirstOrDefault(app => string.Equals(app.Id, appId, StringComparison.OrdinalIgnoreCase));

    /// <summary>The launcher can install apps on this system (Windows, macOS).</summary>
    public static bool IsSupported => AppSystem.Current.IsSupported;

    /// <summary>When the feeds were read the last time (null: not yet).</summary>
    public static DateTimeOffset? LastRefresh { get; private set; }

    public static bool IsRefreshing
    {
        get
        {
            lock (Gate)
            {
                return _refresh is { IsCompleted: false };
            }
        }
    }

    /// <summary>
    /// The system was asked at least once what is installed. Before that every app looks not installed (the first look at the
    /// state starts the detection on a worker thread; the library says that it is searching).
    /// </summary>
    public static bool HasDetected
    {
        get
        {
            lock (Gate)
            {
                return _hasDetected;
            }
        }
    }

    /// <summary>"Alle aktualisieren" (or the automatic update) is running.</summary>
    public static bool IsUpdatingAll
    {
        get
        {
            lock (Gate)
            {
                return _isUpdatingAll;
            }
        }
    }

    /// <summary>
    /// MatLauncher's own update ends this process, so it pauses the actions on the apps first – and only while none runs (an install,
    /// update or removal, "Alle aktualisieren"): an app's install is never cut off without a word (else the launcher ends during the app's
    /// download, comes back with its window, and the app is simply not there – no message, nothing in the log). From then on a new action is
    /// refused with a sentence the user sees until <see cref="ResumeActions"/> (the update did not start). False while an action runs.
    /// </summary>
    public static bool TryPauseActions()
    {
        lock (Gate)
        {
            if (_isUpdatingAll || Entries.Values.Any(entry => entry.Busy is not null))
            {
                return false;
            }

            _actionsPaused = true;
            return true;
        }
    }

    /// <summary>Lets actions on the apps run again after <see cref="TryPauseActions"/> (the update of the launcher did not start).</summary>
    public static void ResumeActions()
    {
        lock (Gate)
        {
            _actionsPaused = false;
        }
    }

    /// <summary>Throws while MatLauncher's own update has paused the actions on the apps (<see cref="TryPauseActions"/>).</summary>
    public static void EnsureActionsAllowed()
    {
        lock (Gate)
        {
            if (_actionsPaused)
            {
                throw new BusinessException(PausedMessage);
            }
        }
    }

    /// <summary>
    /// "Alle aktualisieren" can be offered: an installed app has an update, none of them is being changed right now, the
    /// organisation allows changes and the system is supported.
    /// </summary>
    public static bool CanUpdateAll =>
        !AccessPolicy.AreAppChangesDisabled && IsSupported && !IsUpdatingAll && All().Any(status => status.HasUpdate && !status.IsBusy);

    /// <summary>"release" or "nightly": the channel of the apps (setting "Kanal").</summary>
    public static string Channel => SettingsService.Get().AppChannel == AppChannel.Nightly ? AppVersion.Nightly : AppVersion.Release;

    /// <summary>"Release" or "Nightly", for texts.</summary>
    public static string ChannelName => Channel == AppVersion.Nightly ? "Nightly" : "Release";

    /// <summary>The state of one app.</summary>
    public static AppStatus Get(string appId)
    {
        var app = Find(appId) ?? throw new BusinessException(T("Diese App gibt es nicht.", "This app does not exist."));
        return StatusOf(app);
    }

    /// <summary>Every app shown (<see cref="Apps"/>) with its state, in the order of the catalog, the personal ones after it.</summary>
    public static IReadOnlyList<AppStatus> All() => Apps.Select(StatusOf).ToList();

    /// <summary>
    /// The favourite apps that are installed, in the order they were starred (<see cref="SettingsService.Favorites"/>): what the
    /// title bar and the tray offer to start. A favourite that is not installed is skipped and comes back with its installation.
    /// </summary>
    public static IReadOnlyList<AppStatus> InstalledFavorites() =>
        SettingsService.Favorites().Select(Get).Where(status => status.IsInstalled).ToList();

    /// <summary>The list of the toolbar: the filter and the order; with a search what it finds, the best hit first (<see cref="StoreSearch"/>).</summary>
    public static IReadOnlyList<AppStatus> Query(AppQuery query)
    {
        var matches = All().Where(status => Fits(status, query.Filter)).ToList();
        if (query.Search.Trim().Length > 0)
        {
            return StoreSearch.Find(query.Search, matches).Hits.Select(hit => hit.Status).ToList();
        }

        return (query.Sort == AppSort.State
                ? matches.OrderBy(Rank).ThenBy(status => status.App.Name, StringComparer.CurrentCultureIgnoreCase)
                : matches.OrderBy(status => status.App.Name, StringComparer.CurrentCultureIgnoreCase))
            .ToList();
    }

    /// <summary>How many apps a filter shows (the counts of the menu and the filter).</summary>
    public static int Count(AppFilter filter) => All().Count(status => Fits(status, filter));

    /// <summary>
    /// Asks the system again what is installed (no network; on a worker thread – Windows Installer can wait while another
    /// installation runs): at the start and when the user may have installed or removed an app by hand. A detection that is
    /// running already is joined. Never throws.
    /// </summary>
    public static Task DetectInstalledAsync()
    {
        lock (Gate)
        {
            if (_detection is { IsCompleted: false } running)
            {
                return running;
            }

            var generation = _generation;
            var system = AppSystem.Current;
            _detection = Task.Run(() => DetectAll(system, generation));
            return _detection;
        }
    }

    /// <summary>
    /// What MatLauncher is doing with the apps right now, in a few German lines (the hang report names it). Waits at most a
    /// moment for the state: a lock held longer than that is itself worth reporting.
    /// </summary>
    public static IReadOnlyList<string> DescribeActivity()
    {
        if (!Monitor.TryEnter(Gate, TimeSpan.FromMilliseconds(500)))
        {
            return ["Der Zustand der Apps ist gesperrt (ein Thread hält die Sperre länger als 0,5 Sekunden)."];
        }

        try
        {
            var lines = new List<string>();
            if (_refresh is { IsCompleted: false })
            {
                lines.Add("Die Apps werden gerade geprüft (Feeds und installierte Versionen).");
            }

            if (_detection is { IsCompleted: false })
            {
                lines.Add("Die installierten Apps werden gerade gesucht.");
            }

            if (_isUpdatingAll)
            {
                lines.Add("„Alle aktualisieren“ läuft.");
            }

            foreach (var (id, entry) in Entries.Where(pair => pair.Value.Busy is not null).OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                var step = entry.Progress is { } progress
                    ? $" – {progress.Step}{(progress.Fraction is { } fraction ? $" ({fraction * 100:0} %)" : "")}"
                    : "";
                lines.Add($"{id}: {entry.Busy}{step}");
            }

            if (lines.Count == 0)
            {
                lines.Add("Keine Aktion an den Apps.");
            }

            return lines;
        }
        finally
        {
            Monitor.Exit(Gate);
        }
    }

    /// <summary>
    /// Asks the system what is installed and GitHub what each channel offers (all apps at once). A refresh that is running
    /// already is joined, not started twice. A feed that cannot be read keeps its last answer and names the problem.
    /// </summary>
    public static Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        lock (Gate)
        {
            if (_refresh is { IsCompleted: false } running)
            {
                return running;
            }

            _refresh = Task.Run(() => RefreshAllAsync(cancellationToken), cancellationToken);
            return _refresh;
        }
    }

    /// <summary>
    /// What to ask before <see cref="InstallAsync"/> (SETUP-08): the install options of the newest build – the block
    /// "installer" of its manifest – that apply on this system, with their defaults. Null when there is nothing to ask: the app
    /// is installed (an update keeps its choices), its build has no such block (older builds, single GitHub releases), or
    /// nothing it offers applies here.
    /// </summary>
    public static InstallerConfig? InstallOptionsOf(string appId)
    {
        var status = Get(appId);
        return status is { IsInstalled: false, Latest.Installer: { } installer } ? AppInstallOptions.ForThisSystem(installer) : null;
    }

    /// <summary>
    /// Installs the newest build of the channel, or updates to it. Downloads the package, checks its SHA-256 and runs it.
    /// Apps whose setup asks open it, and this waits until the user closed it. A fresh install of an app that knows MatCloud takes the sign-in of
    /// the launcher along (<see cref="CloudService.HandOffAsync"/>; never in the way: without the cloud the app signs in by itself). Returns the
    /// account of MatCloud the app signs in with at its first start, or null.
    /// <paramref name="choices"/> are the answers to the install options of the app (<see cref="InstallOptionsOf"/>, SETUP-08): a
    /// first install passes them to the setup of the app, what is left open takes the default of the app; an update ignores
    /// them (the app keeps what it has), and so does an app without install options.
    /// Runs on a worker thread from the start (detection, download, the package check and the setup ask the system). Every refusal
    /// and failure is in the log with the sentence the user is shown – also the checks before the download.
    /// An update never goes into an app that is open (its setup would end it): without <paramref name="closeIfOpen"/> it is refused with
    /// <see cref="AppIsOpen"/> as the field – before the download and once more right before the setup. With it the setup ends the app
    /// (what "Beenden und aktualisieren" asked for); an app with jobs of hours (<see cref="ThixApp.IsLeftAloneWhileRunning"/>) is never ended.
    /// An app that only waits in the tray is not open. After the update the app is as it was: closed, in the tray or with its window.
    /// </summary>
    public static Task<string?> InstallAsync(string appId, InstallChoices? choices = null, CancellationToken cancellationToken = default, bool closeIfOpen = false) =>
        Task.Run(async () =>
        {
            try
            {
                return await InstallOnWorkerAsync(appId, choices, closeIfOpen, cancellationToken);
            }
            catch (BusinessException exception)
            {
                Log.Warning($"{appId} was not installed or updated: {exception.Message}");
                throw;
            }
        }, CancellationToken.None);

    /// <summary>An update would disturb the app right now (<see cref="IsOpenNow"/>; asks the system: on a worker thread). False when it is not installed.</summary>
    public static Task<bool> IsOpenAsync(string appId) =>
        Task.Run(() => Find(appId) is { } app && IsOpenNow(app, Detect(app)));

    /// <summary>The app runs right now, with a window or in the tray (asks the system: on a worker thread).</summary>
    public static Task<bool> IsRunningAsync(string appId) =>
        Task.Run(() => Find(appId) is { } app && ActivityOf(app, Detect(app)) != AppActivity.NotRunning);

    /// <summary>An explicit request from an already installed app. No handoff before the user approves this account.</summary>
    internal static async Task<string?> ConnectInstalledAsync(string[] args, Func<ThixApp, CloudSettings, Task<bool>> confirm)
    {
        var app = ManagedApps.ConnectTarget(args) ?? throw new BusinessException(T("Unbekannte App.", "Unknown app."));
        AccessPolicy.EnsureCloudAllowed();
        var settings = SettingsService.Get();
        if (!settings.Cloud.IsConnected)
        {
            throw new BusinessException(T("Bitte zuerst im MatLauncher bei MatCloud anmelden.", "Sign in to MatCloud in MatLauncher first."));
        }

        if (!settings.ConnectInstalledApps)
        {
            throw new BusinessException(T("Bitte in den Einstellungen „Neue Apps gleich verbinden“ aktivieren.",
                "Enable “Connect new apps right away” in Settings."));
        }

        Task<InstalledApp> CheckInstallationAsync() => Task.Run(() =>
            Detect(app) is { } installed && ManagedApps.Manages(app, installed)
                ? installed
                : throw new BusinessException(T("MatLauncher verwaltet diese Installation nicht.", "MatLauncher does not manage this installation.")));

        await CheckInstallationAsync();
        if (!await confirm(app, settings.Cloud))
        {
            return null;
        }

        var current = await CheckInstallationAsync();
        return await CloudService.HandOffAsync(app, current.VersionText ?? "", approvedAccount: settings.Cloud)
            ?? throw new BusinessException(T("Anmeldung fehlgeschlagen. Bitte die MatCloud-Verbindung prüfen und es erneut versuchen.",
                "Sign-in failed. Check your MatCloud connection and try again."));
    }

    /// <summary>
    /// "Nach dem Schließen aktualisieren": the update of the app waits until it is closed or only in the tray (<see cref="UpdateClosedAppsAsync"/> looks again and again).
    /// Also the automatic update puts an open app aside this way. An app without an update is not put aside.
    /// </summary>
    public static void UpdateWhenClosed(string appId)
    {
        var app = Find(appId) ?? throw new BusinessException(T("Diese App gibt es nicht.", "This app does not exist."));
        AccessPolicy.EnsureAppChangesAllowed();
        lock (Gate)
        {
            if (!WaitingForClose.Contains(app.Id, StringComparer.OrdinalIgnoreCase))
            {
                WaitingForClose.Add(app.Id);
            }
        }

        Log.Info($"{app.Id} is open: its update waits until it is closed");
        RaiseChanged();
    }

    /// <summary>The apps whose update waits until they are closed.</summary>
    public static IReadOnlyList<string> WaitingUntilClosed()
    {
        lock (Gate)
        {
            return WaitingForClose.ToList();
        }
    }

    /// <summary>
    /// Updates every app put aside by <see cref="UpdateWhenClosed"/> that is closed now; one that is still open keeps waiting, one without an
    /// update any more (updated meanwhile, removed) is let go, a failure too (it is in the report). Never while another action of all apps runs.
    /// </summary>
    public static async Task<AppUpdateReport> UpdateClosedAppsAsync(CancellationToken cancellationToken = default)
    {
        var report = new AppUpdateReport();
        foreach (var appId in WaitingUntilClosed())
        {
            var status = Find(appId) is { } app ? StatusOf(app) : null;
            if (status is null || !status.HasUpdate || AccessPolicy.AreAppChangesDisabled)
            {
                LetGo(appId);
                continue;
            }

            if (status.IsBusy || IsActionsPaused || await Task.Run(() => IsOpenNow(status.App, status.Installed), cancellationToken))
            {
                continue;
            }

            try
            {
                await InstallAsync(appId, cancellationToken: cancellationToken);
                report.Updated.Add(status.App.Name);
                LetGo(appId);
            }
            catch (BusinessException exception) when (exception.Field == AppIsOpen)
            {
                // opened again in the meantime: it keeps waiting
            }
            catch (BusinessException exception)
            {
                report.Failed.Add((status.App.Name, exception.Message));
                LetGo(appId);
            }
        }

        return report;
    }

    private static bool IsActionsPaused
    {
        get
        {
            lock (Gate)
            {
                return _actionsPaused;
            }
        }
    }

    private static void LetGo(string appId)
    {
        bool removed;
        lock (Gate)
        {
            removed = WaitingForClose.RemoveAll(id => string.Equals(id, appId, StringComparison.OrdinalIgnoreCase)) > 0;
        }

        if (removed)
        {
            RaiseChanged();
        }
    }

    /// <summary>Removes the app with its own uninstaller (the quiet one when it has one). Its user data stays. Runs on a worker thread.</summary>
    public static Task UninstallAsync(string appId, CancellationToken cancellationToken = default) =>
        Task.Run(() => UninstallOnWorkerAsync(appId, cancellationToken), CancellationToken.None);

    private static async Task<string?> InstallOnWorkerAsync(string appId, InstallChoices? choices, bool closeIfOpen, CancellationToken cancellationToken)
    {
        var app = Find(appId) ?? throw new BusinessException(T("Diese App gibt es nicht.", "This app does not exist."));
        AccessPolicy.EnsureAppChangesAllowed();
        EnsureSupported();

        var installed = Detect(app);
        if (installed is null && CatalogService.IsHidden(app))
        {
            // a built-in app the store does not offer here (§12): one that is installed keeps its updates
            throw new BusinessException(F("{0} wird auf diesem System gerade nicht angeboten.", "{0} is not offered on this system right now.", app.Name));
        }

        EnsureNotLeftAlone(app, installed);
        EnsureClosed(app, installed, closeIfOpen);

        // A personal app: only while it is granted, and always a fresh answer of the store with the short-lived address (never the one of a refresh).
        var latest = app.IsPersonal
            ? await FreshPersonalReleaseAsync(app, installed, cancellationToken)
            : await ReleaseToInstallAsync(app, cancellationToken);
        if (latest is null)
        {
            throw new BusinessException(F("Für {0} gibt es im Kanal {1} noch keinen Build für dieses System.", "There is no build of {0} for this system in the {1} channel yet.", app.Name, ChannelName));
        }
        if (installed?.Version is { } current && current.Channel == latest.Version.Channel && !latest.Version.IsNewerThan(current))
        {
            throw new BusinessException(F("{0} ist schon aktuell ({1}).", "{0} is already up to date ({1}).", app.Name, current.Text));
        }

        if (latest.Sha256 is not { Length: 64 })
        {
            throw new BusinessException(F("Das Paket von {0} hat keine Prüfsumme – es wird aus Sicherheitsgründen nicht installiert.", "The package of {0} has no checksum – for security reasons it is not installed.", app.Name));
        }

        var isUpdate = installed is not null;
        var setup = AppInstallOptions.SetupFor(app, latest.Installer, choices, isUpdate);
        Begin(app, isUpdate ? AppState.Updating : AppState.Installing, new AppProgress(T("Herunterladen", "Downloading"), 0));
        var folder = Path.Combine(AppPaths.DownloadDirectory, app.Id);
        string? cloudAccount = null;
        try
        {
            Log.Info($"{(isUpdate ? "Updating" : "Installing")} {app.Id} {latest.Version.Text} ({latest.PackageFile})");
            var packageFile = Path.Combine(folder, latest.PackageFile);
            var downloadProgress = new Reporter<double>(fraction => Report(app, new AppProgress(T("Herunterladen", "Downloading"), fraction)));
            if (app.IsPersonal)
            {
                try
                {
                    await StoreApi.DownloadAsync(latest.DownloadUrl, packageFile, latest.Sha256, latest.Size ?? 0, app.Name, downloadProgress, cancellationToken);
                }
                catch (DownloadException exception) when (exception.IsExpiredUrl)
                {
                    // the signed address ran out: once more with a fresh one from the store
                    Log.Warning($"The download address of {app.Id} answered {exception.StatusCode}: asking the store once more");
                    var again = await PersonalLatestAsync(app, Channel, forDownload: true, cancellationToken)
                                ?? throw new FeedException(F("Für {0} gibt es im Kanal {1} noch keinen Build für dieses System.", "There is no build of {0} for this system in the {1} channel yet.", app.Name, ChannelName));
                    if (again.Version.Text != latest.Version.Text || again.Sha256 != latest.Sha256 || again.PackageFile != latest.PackageFile)
                    {
                        throw new FeedException(StoreApi.NotMatching(app.Name));
                    }

                    await StoreApi.DownloadAsync(again.DownloadUrl, packageFile, again.Sha256!, again.Size ?? 0, app.Name, downloadProgress, cancellationToken);
                }
            }
            else
            {
                try
                {
                    await ReleaseFeed.DownloadAsync(latest.DownloadUrl, packageFile, latest.Sha256, downloadProgress, cancellationToken);
                }
                catch (ChecksumMismatchException) when (app.Feed == FeedKind.ChannelManifest)
                {
                    // A newer build replaced the package between its manifest and the download: once more with the manifest of that build.
                    var again = await ReadLatestAsync(app, cancellationToken);
                    if (again is not { Sha256.Length: 64 } || string.Equals(again.Sha256, latest.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        throw; // the same build: the download is damaged
                    }

                    Log.Warning($"{app.Id} {latest.Version.Text} was replaced by {again.Version.Text} during the download: installing that one");
                    latest = again;
                    setup = AppInstallOptions.SetupFor(app, latest.Installer, choices, isUpdate);
                    packageFile = Path.Combine(folder, latest.PackageFile);
                    await ReleaseFeed.DownloadAsync(latest.DownloadUrl, packageFile, latest.Sha256!, downloadProgress, cancellationToken);
                }
            }

            if (!isUpdate && app.CloudApp is not null && CloudService.IsConnected)
            {
                Report(app, new AppProgress(T("Anmeldung bei der MatCloud", "Signing in to MatCloud")));
                cloudAccount = await CloudService.HandOffAsync(app, latest.Version.Text, cancellationToken);
            }

            EnsureNotLeftAlone(app, installed); // started while its package was on the way
            EnsureClosed(app, installed, closeIfOpen);
            var before = ActivityOf(app, installed);
            try
            {
                await AppSystem.Current.InstallAsync(app, packageFile, installed, setup, new Reporter<string>(step => Report(app, new AppProgress(step))), cancellationToken);
            }
            finally
            {
                StartAsBefore(app, before); // also after a setup that failed: it may have ended the app already
            }

            var now = Detect(app);
            SetInstalled(app, now);

            if (now is null)
            {
                CloudService.ForgetHandoff(app);
                throw new BusinessException(!OperatingSystem.IsWindows() || setup.WindowsQuiet
                    ? F("{0} wurde nicht installiert. Details stehen im Protokoll.", "{0} was not installed. The details are in the log.", app.Name)
                    : F("{0} wurde nicht installiert – das Setup wurde abgebrochen.", "{0} was not installed – the setup was canceled.", app.Name));
            }

            Log.Info($"{app.Id} is installed: {now.VersionText} in {now.Location}");
            ManagedApps.Mark(app, now);
            LetGo(app.Id);
            return cloudAccount;
        }
        catch (Exception exception) when (exception is FeedException or AppSystemException or IOException or UnauthorizedAccessException)
        {
            Log.Error($"{(isUpdate ? "Update" : "Installation")} of {app.Id} failed", exception);
            // the app may be there all the same (macOS: copied, but its options refused): then it keeps the sign-in
            var now = Detect(app);
            SetInstalled(app, now);

            if (!isUpdate && now is null)
            {
                CloudService.ForgetHandoff(app);
            }

            throw new BusinessException(exception.Message);
        }
        finally
        {
            End(app);
            DeleteFolder(folder);
        }
    }

    /// <summary>The setup ended the app: it runs again as it did before the update, in the tray or with its window. A closed app stays closed.</summary>
    private static void StartAsBefore(ThixApp app, AppActivity before)
    {
        if (before == AppActivity.NotRunning)
        {
            return;
        }

        try
        {
            if (Detect(app) is { Executable: not null } now && ActivityOf(app, now) == AppActivity.NotRunning)
            {
                AppSystem.Current.Launch(app, now, inTray: before == AppActivity.InTray);
                Log.Info($"Started {app.Id} again{(before == AppActivity.InTray ? " in the tray" : "")}");
            }
        }
        catch (Exception exception) when (exception is AppSystemException or IOException or UnauthorizedAccessException)
        {
            // the update itself is done
            Log.Warning($"{app.Id} did not start again: {exception.Message}");
        }
    }

    private static async Task UninstallOnWorkerAsync(string appId, CancellationToken cancellationToken)
    {
        // every app that is installed can be removed – a personal one also when it is no longer granted or nobody can tell
        var app = Find(appId) ?? throw new BusinessException(T("Diese App gibt es nicht.", "This app does not exist."));
        AccessPolicy.EnsureAppChangesAllowed();
        EnsureSupported();
        var installed = Detect(app) ?? throw new BusinessException(F("{0} ist nicht installiert.", "{0} is not installed.", app.Name));

        Begin(app, AppState.Removing, new AppProgress(F("{0} wird entfernt", "Removing {0}", app.Name)));
        try
        {
            Log.Info($"Removing {app.Id} {installed.VersionText} from {installed.Location}");
            await AppSystem.Current.UninstallAsync(app, installed, new Reporter<string>(step => Report(app, new AppProgress(step))), cancellationToken);

            var now = Detect(app);
            SetInstalled(app, now);

            if (now is not null)
            {
                throw new BusinessException(F("{0} ist noch installiert – die Deinstallation wurde abgebrochen.", "{0} is still installed – the uninstall was canceled.", app.Name));
            }

            Log.Info($"{app.Id} was removed");
            CloudService.ForgetHandoff(app);
            ManagedApps.Forget(app.Id);
            LetGo(app.Id);
            if (app.IsPersonal)
            {
                ReportInstalledToCatalog();
            }
        }
        catch (Exception exception) when (exception is AppSystemException or IOException or UnauthorizedAccessException)
        {
            Log.Error($"Removing {app.Id} failed", exception);
            throw new BusinessException(exception.Message);
        }
        finally
        {
            End(app);
        }
    }

    /// <summary>
    /// Starts the installed app (a running one shows its window: every Thix app runs once per user). The start runs on a worker
    /// thread: Windows checks a freshly installed program inside CreateProcess, which can take seconds.
    /// </summary>
    public static async Task LaunchAsync(string appId)
    {
        var status = Get(appId);
        EnsureSupported();
        if (status.Installed is null)
        {
            throw new BusinessException(F("{0} ist nicht installiert.", "{0} is not installed.", status.App.Name));
        }

        if (status.IsBusy)
        {
            throw new BusinessException(F("{0} wird gerade geändert – gleich noch einmal versuchen.", "{0} is being changed right now – try again in a moment.", status.App.Name));
        }

        if (status.Installed.Executable is null)
        {
            throw new BusinessException(F("Die Programmdatei von {0} wurde nicht gefunden. Eine neue Installation behebt das.", "The program file of {0} was not found. Installing it again fixes this.", status.App.Name));
        }

        try
        {
            var installed = status.Installed;
            await Task.Run(() => AppSystem.Current.Launch(status.App, installed));
            Log.Info($"Started {status.App.Id}");
        }
        catch (AppSystemException exception)
        {
            throw new BusinessException(exception.Message);
        }
    }

    /// <summary>
    /// Updates every app that has an update; <paramref name="quietOnly"/> leaves out apps whose setup asks (the automatic
    /// update runs without anybody at the computer). One after the other; an app that is being changed right now is left
    /// alone. Only one run at a time. Returns what was updated and what failed, with the reason.
    /// </summary>
    public static async Task<AppUpdateReport> UpdateAllAsync(bool quietOnly, CancellationToken cancellationToken = default)
    {
        AccessPolicy.EnsureAppChangesAllowed();
        EnsureSupported();
        lock (Gate)
        {
            if (_actionsPaused)
            {
                throw new BusinessException(PausedMessage);
            }

            if (_isUpdatingAll)
            {
                throw new BusinessException(T("Die Apps werden gerade aktualisiert – bitte warten, bis das fertig ist.", "The apps are being updated right now – please wait until that is done."));
            }

            _isUpdatingAll = true;
        }

        RaiseChanged();
        var report = new AppUpdateReport();
        try
        {
            foreach (var status in All().Where(status => status.HasUpdate && !status.IsBusy && (!quietOnly || status.App.InstallsQuietly)))
            {
                // an open app is never updated from here: its update waits until it is closed
                if (await Task.Run(() => IsOpenNow(status.App, status.Installed), cancellationToken))
                {
                    Log.Info($"{status.App.Id} is open: {(quietOnly ? "the automatic update" : "\"Alle aktualisieren\"")} leaves it until it is closed");
                    UpdateWhenClosed(status.App.Id);
                    report.Waiting.Add(status.App.Name);
                    continue;
                }

                try
                {
                    await InstallAsync(status.App.Id, cancellationToken: cancellationToken);
                    report.Updated.Add(status.App.Name);
                }
                catch (BusinessException exception) when (exception.Field == AppIsOpen)
                {
                    UpdateWhenClosed(status.App.Id);
                    report.Waiting.Add(status.App.Name);
                }
                catch (BusinessException exception)
                {
                    report.Failed.Add((status.App.Name, exception.Message));
                }
            }
        }
        finally
        {
            lock (Gate)
            {
                _isUpdatingAll = false;
            }

            RaiseChanged();
        }

        return report;
    }

    /// <summary>Forgets every state (tests).</summary>
    internal static void ResetForTests()
    {
        lock (Gate)
        {
            Entries.Clear();
            _generation++;
            _refresh = null;
            _detection = null;
            _hasDetected = false;
            _isUpdatingAll = false;
            _actionsPaused = false;
            WaitingForClose.Clear();
            _lastApps = AppCatalog.Apps;
            LastRefresh = null;
        }

        StoreService.ResetForTests();
    }

    private static async Task RefreshAllAsync(CancellationToken cancellationToken)
    {
        var channel = Channel;
        var stamps = StampsNow();
        await Task.WhenAll(Everything().Select(async app =>
        {
            var installed = Detect(app);
            AppRelease? latest = null;
            string? error = null;
            try
            {
                // a personal app is asked only while it is granted (never "Update verfügbar" otherwise), without a download address
                latest = !app.IsPersonal ? await ReleaseFeed.LatestAsync(app, channel, UpdateService.PlatformKey, cancellationToken)
                    : CatalogService.AccessOf(app, installed is not null) == AppAccess.Granted ? await PersonalLatestAsync(app, channel, forDownload: false, cancellationToken)
                    : null;
            }
            catch (StoreAnswerException exception) when (exception is { Status: 404, Code: "app_not_available" })
            {
                // marked as no longer granted: no error, no update
            }
            catch (FeedException exception)
            {
                Log.Warning($"Feed of {app.Id} could not be read: {exception.Message} ({exception.InnerException?.Message})");
                error = exception.Message;
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // one app whose answer the launcher did not expect never ends the refresh of the others (their updates, the notices)
                Log.Error($"Feed of {app.Id} failed unexpectedly", exception);
                error = F("Die Angaben zu {0} konnten nicht gelesen werden.", "The information about {0} could not be read.", app.Name);
            }

            lock (Gate)
            {
                var entry = EntryOf(app);
                if (IsCurrent(app, entry, stamps))
                {
                    entry.Installed = installed;
                    entry.Detected = true;
                }

                if (error is null || entry.LatestChannel != channel)
                {
                    entry.Latest = latest;
                    entry.LatestChannel = channel;
                }

                entry.FeedError = error;
            }
        }));

        var current = false;
        lock (Gate)
        {
            current = stamps.Generation == _generation;
            _hasDetected |= current;
        }

        if (current)
        {
            ReportInstalledToCatalog();
        }

        LastRefresh = AppClock.Now;
        RaiseChanged();
    }

    /// <summary>Asks the system for every app (worker thread) and keeps what it said, unless an action changed the app meanwhile.</summary>
    private static void DetectAll(IAppSystem system, int generation)
    {
        try
        {
            if (DetectSome(Everything(), system, generation, isComplete: true))
            {
                ReportInstalledToCatalog();
            }

            RaiseChanged();
        }
        catch (Exception exception)
        {
            // a fire-and-forget task: whatever went wrong goes into the log, the state keeps what it knew
            Log.Error("Detecting the installed apps failed", exception);
        }
    }

    /// <summary>Asks the system for <paramref name="apps"/> and keeps it; false when a reset of the tests came in between.</summary>
    private static bool DetectSome(IReadOnlyList<ThixApp> apps, IAppSystem system, int generation, bool isComplete)
    {
        var stamps = StampsNow();
        var found = apps.Select(app => (App: app, Installed: Detect(app, system))).ToList();
        lock (Gate)
        {
            if (generation != _generation)
            {
                return false;
            }

            foreach (var (app, installed) in found)
            {
                var entry = EntryOf(app);
                if (IsCurrent(app, entry, stamps))
                {
                    entry.Installed = installed;
                    entry.Detected = true;
                }
            }

            _hasDetected |= isComplete;
        }

        return true;
    }

    /// <summary>
    /// The apps changed (a new catalog of the store, the personal apps, a sign-in or sign-out): apps the launcher has not looked for yet are
    /// detected on a worker thread (a cached app installed before a restart shows again), and the pages hear of it.
    /// </summary>
    private static void OnCatalogChanged()
    {
        List<ThixApp> undetected;
        int generation;
        lock (Gate)
        {
            generation = _generation;
            undetected = _hasDetected || CatalogService.KnownApps.Count > 0
                ? Everything().Where(app => !Entries.TryGetValue(app.Id, out var entry) || !entry.Detected).ToList()
                : []; // before the first detection of everything there is nothing to catch up on
        }

        if (undetected.Count > 0)
        {
            var system = AppSystem.Current;
            _ = Task.Run(() =>
            {
                try
                {
                    if (DetectSome(undetected, system, generation, isComplete: false) && HasDetected)
                    {
                        ReportInstalledToCatalog();
                    }

                    RaiseChanged();
                }
                catch (Exception exception)
                {
                    Log.Error("Detecting the personal apps failed", exception);
                }
            });
        }

        RaiseChanged();
    }

    /// <summary>After a detection: the catalog keeps a retained personal app only while it is installed, and every detected app gets its managed file or loses it (<see cref="ManagedApps"/>; never under <see cref="Gate"/>).</summary>
    private static void ReportInstalledToCatalog()
    {
        HashSet<string> installed;
        HashSet<string> detected;
        lock (Gate)
        {
            if (!_hasDetected)
            {
                return;
            }

            installed = InstalledIdsUnderGate();
            detected = Entries.Where(pair => pair.Value.Detected).Select(pair => pair.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        CatalogService.ForgetUninstalled(installed);
        ManagedApps.Sync(Everything().Where(app => detected.Contains(app.Id)).Select(app => (app, InstalledOf(app))));
    }

    /// <summary>Every app the launcher may find on this computer: the built-in ones and every personal one it knows (also hidden ones).</summary>
    private static IReadOnlyList<ThixApp> Everything()
    {
        var known = CatalogService.KnownApps;
        return known.Count == 0 ? AppCatalog.Apps : [.. AppCatalog.Apps, .. known];
    }

    /// <summary>What is known of the app's installation (takes <see cref="Gate"/>).</summary>
    private static InstalledApp? InstalledOf(ThixApp app)
    {
        lock (Gate)
        {
            return Entries.TryGetValue(app.Id, out var entry) ? entry.Installed : null;
        }
    }

    /// <summary>The ids of the installed apps (under <see cref="Gate"/>).</summary>
    private static HashSet<string> InstalledIdsUnderGate() =>
        Entries.Where(pair => pair.Value.Installed is not null).Select(pair => pair.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The newest build of a personal app from the store, with a ticket that may go there (<see cref="CatalogService.TrustedTicketAsync"/>):
    /// a refused ticket is replaced once; the answer app_not_available marks the app as no longer granted at once; a redirect drops the ticket.
    /// </summary>
    private static async Task<AppRelease?> PersonalLatestAsync(ThixApp app, string channel, bool forDownload, CancellationToken cancellationToken)
    {
        // the platform the store knows (Windows on ARM takes the x64 build, like the launcher itself)
        var platform = PersonalAppRules.StorePlatform ?? throw new FeedException(PersonalAppRules.NoPlatformMessage);
        for (var attempt = 0; ; attempt++)
        {
            var answer = await CatalogService.TrustedTicketAsync(cancellationToken);
            if (answer.Ticket is null)
            {
                throw new FeedException(answer.Problem == PersonalCatalogState.Off
                    ? F("Für {0} bitte zuerst bei der MatCloud anmelden.", "To get {0}, please sign in to MatCloud first.", app.Name)
                    : StoreApi.Unreachable(app.Name));
            }

            try
            {
                return await ReleaseFeed.LatestAsync(app, channel, platform, cancellationToken, answer.Ticket, forDownload);
            }
            catch (StoreAnswerException exception) when (exception.IsTicketRefused && attempt == 0)
            {
                Log.Warning($"The store refused the ticket for {app.Id} ({exception.Code}): asking MatCloud for a new one");
                CloudService.ForgetStoreTicket();
            }
            catch (StoreAnswerException exception)
            {
                if (exception is { Status: 404, Code: "app_not_available" })
                {
                    CatalogService.MarkNoLongerGranted(app.Id);
                }
                else if (exception is { Status: 403, Code: "issuer_untrusted" })
                {
                    CatalogService.ForgetIssuers();
                }

                if (exception.IsRedirect || exception.IsTicketRefused)
                {
                    CloudService.ForgetStoreTicket();
                }

                throw;
            }
        }
    }

    /// <summary>
    /// The build to install of a personal app: first its access (granted to the signed-in account), then a fresh answer of the store with the
    /// download address (signature, file name and address checked by <see cref="ReleaseFeed"/>).
    /// </summary>
    private static async Task<AppRelease?> FreshPersonalReleaseAsync(ThixApp app, InstalledApp? installed, CancellationToken cancellationToken)
    {
        switch (CatalogService.AccessOf(app, installed is not null))
        {
            case AppAccess.Granted:
                break;
            case AppAccess.NoLongerGranted:
                throw new BusinessException(F("{0} ist für dein Konto nicht mehr freigegeben.", "{0} is no longer shared with your account.", app.Name));
            default:
                throw new BusinessException(CloudService.IsConnected && !AccessPolicy.IsCloudDisabled
                    ? StoreApi.Unreachable(app.Name)
                    : F("Für {0} bitte zuerst bei der MatCloud anmelden.", "To get {0}, please sign in to MatCloud first.", app.Name));
        }

        var channel = Channel;
        try
        {
            var latest = await PersonalLatestAsync(app, channel, forDownload: true, cancellationToken);
            lock (Gate)
            {
                var entry = EntryOf(app);
                entry.Latest = latest;
                entry.LatestChannel = channel;
                entry.FeedError = null;
            }

            return latest;
        }
        catch (FeedException exception)
        {
            throw new BusinessException(exception.Message);
        }
    }

    /// <summary>The installation an action found afterwards; a detection that started before it does not overwrite it.</summary>
    private static void SetInstalled(ThixApp app, InstalledApp? installed)
    {
        lock (Gate)
        {
            var entry = EntryOf(app);
            entry.Installed = installed;
            entry.Detected = true;
            entry.Stamp++;
        }
    }

    private static Stamps StampsNow()
    {
        lock (Gate)
        {
            return new Stamps(_generation, Entries.ToDictionary(pair => pair.Key, pair => pair.Value.Stamp, StringComparer.OrdinalIgnoreCase));
        }
    }

    /// <summary>A detection may write the app's state: no action changed it since the detection began, and none runs now (under <see cref="Gate"/>).</summary>
    private static bool IsCurrent(ThixApp app, Entry entry, Stamps stamps) =>
        stamps.Generation == _generation && entry.Busy is null && entry.Stamp == stamps.ByApp.GetValueOrDefault(app.Id);

    /// <summary>
    /// The build an install or update downloads. A rolling channel (<see cref="FeedKind.ChannelManifest"/>) puts every build under the same
    /// address and replaces the package there, so its manifest is read again right before: the answer of the last refresh may be hours old
    /// and name the build before – whose checksum no longer matches the package (ThixGlide, 6 December 2026: every install "beschädigt" until the
    /// next refresh). A manifest that cannot be read now leaves the last answer; single GitHub releases never change.
    /// </summary>
    private static async Task<AppRelease?> ReleaseToInstallAsync(ThixApp app, CancellationToken cancellationToken)
    {
        var known = LatestOf(app);
        if (known is null || app.Feed != FeedKind.ChannelManifest)
        {
            return known ?? await ReadLatestAsync(app, cancellationToken);
        }

        try
        {
            return await ReadLatestAsync(app, cancellationToken);
        }
        catch (BusinessException exception)
        {
            Log.Warning($"The manifest of {app.Id} could not be read again ({exception.Message}): installing {known.Version.Text} as read before");
            return known;
        }
    }

    private static async Task<AppRelease?> ReadLatestAsync(ThixApp app, CancellationToken cancellationToken)
    {
        var channel = Channel;
        try
        {
            var latest = await ReleaseFeed.LatestAsync(app, channel, UpdateService.PlatformKey, cancellationToken);
            lock (Gate)
            {
                var entry = EntryOf(app);
                entry.Latest = latest;
                entry.LatestChannel = channel;
                entry.FeedError = null;
            }

            return latest;
        }
        catch (FeedException exception)
        {
            throw new BusinessException(exception.Message);
        }
    }

    /// <summary>
    /// The state kept in memory – never a question to the system (this runs on the UI thread). The first look before any
    /// detection starts one on a worker thread; until it is done the app counts as not installed.
    /// </summary>
    private static AppStatus StatusOf(ThixApp app)
    {
        var channel = Channel;
        bool startDetection;
        InstalledApp? installed;
        AppRelease? latest;
        AppState? busy;
        string? feedError;
        AppProgress? progress;
        lock (Gate)
        {
            startDetection = !_hasDetected && _detection is null && _refresh is not { IsCompleted: false };
            var entry = EntryOf(app);
            installed = entry.Installed;
            latest = entry.LatestChannel == channel ? entry.Latest : null;
            busy = entry.Busy;
            feedError = entry.FeedError;
            progress = entry.Progress;
        }

        // a personal app that is not granted (any more, or right now) offers no build: never "Update verfügbar", never "Installieren"
        var access = CatalogService.AccessOf(app, installed is not null);
        if (access is AppAccess.NoLongerGranted or AppAccess.Unverified)
        {
            latest = null;
            feedError = null;
        }

        bool waits;
        lock (Gate)
        {
            waits = WaitingForClose.Contains(app.Id, StringComparer.OrdinalIgnoreCase);
        }

        var status = new AppStatus(app, installed, latest, busy ?? StateOf(installed, latest), feedError, progress, access, waits);
        if (startDetection)
        {
            _ = DetectInstalledAsync();
        }

        return status;
    }

    private static AppState StateOf(InstalledApp? installed, AppRelease? latest)
    {
        if (installed is null)
        {
            return AppState.NotInstalled;
        }

        return latest is not null && installed.Version is { } current && latest.Version.IsNewerThan(current)
            ? AppState.UpdateAvailable
            : AppState.Installed;
    }

    private static AppRelease? LatestOf(ThixApp app)
    {
        lock (Gate)
        {
            var entry = EntryOf(app);
            return entry.LatestChannel == Channel ? entry.Latest : null;
        }
    }

    /// <summary>An app with jobs of hours (<see cref="ThixApp.IsLeftAloneWhileRunning"/>) is running: an update would end it.</summary>
    private static bool IsLeftAloneNow(ThixApp app, InstalledApp? installed) =>
        IsNeverEnded(app) && ActivityOf(app, installed) != AppActivity.NotRunning;

    /// <summary>The launcher never ends this app: jobs of hours, or a system that cannot ask it to quit (Linux).</summary>
    public static bool IsNeverEnded(ThixApp app) => app.IsLeftAloneWhileRunning || AppSystem.Current.NeverEndsApps;

    /// <summary>What the app does right now (asks the system).</summary>
    private static AppActivity ActivityOf(ThixApp app, InstalledApp? installed) =>
        installed is null ? AppActivity.NotRunning : AppSystem.Current.ActivityOf(app, installed);

    /// <summary>An update would disturb: the app has a window, or it runs in the tray and must not be ended there.</summary>
    private static bool IsOpenNow(ThixApp app, InstalledApp? installed) => ActivityOf(app, installed) switch
    {
        AppActivity.InUse => true,
        AppActivity.InTray => app.WorksInTray || IsNeverEnded(app),
        _ => false,
    };

    /// <summary>
    /// No feed of an installed app could be read: most likely there is no network yet (right after the sign-in). A single feed that fails is
    /// that app's own trouble.
    /// </summary>
    public static bool IsOffline
    {
        get
        {
            var installed = All().Where(status => status.IsInstalled).ToList();
            return installed.Count > 0 && installed.All(status => status.FeedError is not null);
        }
    }

    /// <summary>An update into an open app only when the user said so ("Beenden und aktualisieren"); a first install is never refused.</summary>
    private static void EnsureClosed(ThixApp app, InstalledApp? installed, bool closeIfOpen)
    {
        if (!closeIfOpen && IsOpenNow(app, installed))
        {
            throw new BusinessException(F("{0} ist geöffnet. Ein Update würde es beenden – schließe {0} zuerst, oder lass es nach dem Schließen aktualisieren.",
                "{0} is open. An update would quit it – close {0} first, or let it update once it is closed.", app.Name), AppIsOpen);
        }
    }

    private static void EnsureNotLeftAlone(ThixApp app, InstalledApp? installed)
    {
        if (IsLeftAloneNow(app, installed))
        {
            throw new BusinessException(F("{0} läuft gerade und wird deshalb nicht aktualisiert: Ein laufender Auftrag würde abbrechen. Beende {0} zuerst oder aktualisiere es dort unter Einstellungen › Updates.", "{0} is running and is therefore not updated: a running job would stop. Quit {0} first, or update it there under Settings › Updates.", app.Name));
        }
    }

    private static InstalledApp? Detect(ThixApp app, IAppSystem? system = null)
    {
        try
        {
            return (system ?? AppSystem.Current).Detect(app);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Warning($"Could not detect {app.Id}: {exception.Message}");
            return null;
        }
    }

    private static void EnsureSupported()
    {
        if (!AppSystem.Current.IsSupported)
        {
            throw new BusinessException(T("Auf diesem System kann MatLauncher keine Apps installieren (nur Windows, macOS und Linux).", "MatLauncher cannot install apps on this system (only Windows, macOS and Linux)."));
        }
    }

    /// <summary>Marks the app as busy; a second action on the same app is refused.</summary>
    private static void Begin(ThixApp app, AppState state, AppProgress progress)
    {
        lock (Gate)
        {
            if (_actionsPaused)
            {
                throw new BusinessException(PausedMessage);
            }

            var entry = EntryOf(app);
            if (entry.Busy is not null)
            {
                throw new BusinessException(F("{0} wird gerade geändert – bitte warten, bis das fertig ist.", "{0} is being changed right now – please wait until that is done.", app.Name));
            }

            entry.Busy = state;
            entry.Progress = progress;
        }

        RaiseChanged();
    }

    private static void Report(ThixApp app, AppProgress progress)
    {
        lock (Gate)
        {
            EntryOf(app).Progress = progress;
        }

        RaiseChanged();
    }

    private static void End(ThixApp app)
    {
        lock (Gate)
        {
            var entry = EntryOf(app);
            entry.Busy = null;
            entry.Progress = null;
        }

        RaiseChanged();
    }

    private static Entry EntryOf(ThixApp app)
    {
        if (!Entries.TryGetValue(app.Id, out var entry))
        {
            entry = new Entry();
            Entries[app.Id] = entry;
        }

        return entry;
    }

    private static bool Fits(AppStatus status, AppFilter filter) => filter switch
    {
        AppFilter.Installed => status.IsInstalled,
        AppFilter.Updates => status.HasUpdate || status.State == AppState.Updating,
        AppFilter.NotInstalled => !status.IsInstalled,
        _ => true,
    };

    /// <summary>What needs attention first: updates and running actions, then installed apps, then the rest.</summary>
    private static int Rank(AppStatus status) => status.State switch
    {
        AppState.UpdateAvailable or AppState.Installing or AppState.Updating or AppState.Removing => 0,
        AppState.Installed => 1,
        _ => 2,
    };

    /// <summary>Tells the UI: every change of a state, and – when the list itself changed (a personal app came, went or changed) – <see cref="AppsChanged"/>.</summary>
    private static void RaiseChanged()
    {
        var apps = Apps;
        bool listChanged;
        lock (Gate)
        {
            listChanged = !apps.SequenceEqual(_lastApps, ReferenceEqualityComparer.Instance);
            if (listChanged)
            {
                _lastApps = apps;
            }
        }

        if (listChanged)
        {
            AppsChanged?.Invoke(null, EventArgs.Empty);
        }

        Changed?.Invoke(null, EventArgs.Empty);
    }

    private static void DeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not delete {folder}: {exception.Message}");
        }
    }

    private sealed class Entry
    {
        public InstalledApp? Installed { get; set; }

        public AppRelease? Latest { get; set; }

        /// <summary>The channel <see cref="Latest"/> was read for: after a change of the setting it does not count.</summary>
        public string? LatestChannel { get; set; }

        public string? FeedError { get; set; }

        public AppState? Busy { get; set; }

        public AppProgress? Progress { get; set; }

        /// <summary>Counts the installations an action set (<see cref="SetInstalled"/>).</summary>
        public int Stamp { get; set; }

        /// <summary>The system was asked for this app at least once (a personal app the catalog brings later is looked for then).</summary>
        public bool Detected { get; set; }
    }

    /// <summary>The generation and each app's <see cref="Entry.Stamp"/> when a detection began.</summary>
    private sealed record Stamps(int Generation, Dictionary<string, int> ByApp);

    /// <summary>Reports straight away on the thread that reports (Progress&lt;T&gt; would post to the UI thread of the caller).</summary>
    private sealed class Reporter<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}

/// <summary>What "Alle aktualisieren" did.</summary>
public sealed class AppUpdateReport
{
    public List<string> Updated { get; } = [];

    public List<(string App, string Reason)> Failed { get; } = [];

    /// <summary>Apps that were open: their update waits until they are closed (<see cref="AppService.UpdateWhenClosed"/>).</summary>
    public List<string> Waiting { get; } = [];
}
