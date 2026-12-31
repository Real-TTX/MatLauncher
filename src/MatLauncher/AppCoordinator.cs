using Avalonia.Threading;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher;

/// <summary>
/// When the launcher looks at the apps and what it does with an update: it reads what is installed and what the channel
/// offers shortly after start, every 6 hours (setting "Automatisch nach Updates suchen") and after a change of the channel.
/// An update is installed by itself when the user chose "Apps automatisch aktualisieren" and the app installs without a
/// window; otherwise it is offered once (a notification, the badge of the tray and the menu). Beside it, it asks MatCloud whether the launcher
/// is still signed in – apart from the apps, so that a cloud that does not answer never holds them up.
/// An update never goes into an open app: it waits until the app is closed or only in the tray (AppService.UpdateWhenClosed), and the apps that
/// wait are looked at again and again (<see cref="ClosedTimer"/>). At the sign-in the apps come first of all, before anybody works with them;
/// without a network it tries again until there is one (<see cref="OfflineRetry"/>).
/// </summary>
internal static class AppCoordinator
{
    private static readonly DispatcherTimer Timer = new() { Interval = UpdateService.CheckInterval };
    private static readonly HashSet<string> Announced = [];

    /// <summary>The updates that wait for their app to be closed (only while one waits; asks the system on a worker).</summary>
    private static readonly DispatcherTimer ClosedTimer = new() { Interval = TimeSpan.FromSeconds(30) };

    /// <summary>Runs while no feed can be read: soon after the sign-in, then less and less often (a notebook may be without a network all day).</summary>
    private static readonly DispatcherTimer OfflineRetry = new() { Interval = FirstRetry };
    private static TimeSpan FirstRetry => TimeSpan.FromSeconds(15);
    private static TimeSpan LongestRetry => TimeSpan.FromMinutes(15);
    private static bool _updatingClosed;
    private static AppChannel _channel;
    private static bool _started;
    private static bool _wasConnected;
    private static bool _waitsForKeyring;

    /// <summary>Updates that were not announced before (UI thread).</summary>
    public static event EventHandler<IReadOnlyList<AppStatus>>? UpdatesFound;

    /// <summary>What the automatic update did (UI thread).</summary>
    public static event EventHandler<AppUpdateReport>? AppsUpdated;

    /// <summary><paramref name="atSignIn"/>: the system started the launcher, together with the other apps of the autostart.</summary>
    public static void Start(bool atSignIn)
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _channel = SettingsService.Get().AppChannel;
        Timer.Tick += async (_, _) =>
        {
            try
            {
                if (SettingsService.Get().CheckForUpdates)
                {
                    await RefreshAsync(automatic: true);
                }
            }
            finally
            {
                // the cloud is checked whatever the apps did
                await CheckCloudAsync();
            }
        };
        Timer.Start();
        ClosedTimer.Tick += async (_, _) => await UpdateClosedAppsAsync();
        ClosedTimer.Start();
        OfflineRetry.Tick += async (_, _) =>
        {
            OfflineRetry.Stop();
            OfflineRetry.Interval = OfflineRetry.Interval * 2 < LongestRetry ? OfflineRetry.Interval * 2 : LongestRetry;
            await RefreshAsync(automatic: true);
        };

        SettingsService.Changed += (_, settings) => Ui.Post(() =>
        {
            if (settings.AppChannel != _channel)
            {
                _channel = settings.AppChannel;
                Announced.Clear();
                _ = RefreshAsync(automatic: false);
            }
        });

        // A sign-in or a sign-out changes the personal apps: their catalog is fetched (or put aside) at once, then the apps are read again.
        _wasConnected = CloudService.IsConnected;
        CloudService.StatusChanged += (_, _) => Ui.Post(() =>
        {
            if (CloudService.IsConnected != _wasConnected)
            {
                _wasConnected = CloudService.IsConnected;
                _ = RefreshPersonalAppsAsync();
            }
        });

        // The cache of the personal apps first (an installed one shows also while signed out), then the installed apps are searched on a
        // worker thread (the window shows them a moment later); the feeds follow after that.
        var loading = LoadAndDetectAsync();
        _ = RefreshFirstAsync();

        async Task RefreshFirstAsync()
        {
            var pause = Task.Delay(TimeSpan.FromSeconds(2));
            await (atSignIn ? Task.WhenAny(loading, pause) : pause);
            await RefreshAsync(automatic: true);
        }

        // The cloud on its own: whether it answers changes nothing for the apps (it only decides whether an app installed now is signed in too).
        DispatcherTimer.RunOnce(() => _ = CheckCloudAsync(), TimeSpan.FromSeconds(3));
    }

    public static void Stop()
    {
        Timer.Stop();
        ClosedTimer.Stop();
        OfflineRetry.Stop();
    }

    /// <summary>
    /// Whether the cloud still knows this computer. On Linux its keyring may be closed: the desktop asks for the password, and when nobody gives it, the keyring is opened
    /// for another program some day. Then the personal apps are there again, too.
    /// </summary>
    private static async Task CheckCloudAsync()
    {
        var wasLocked = CloudService.IsKeyringLocked;
        await CloudService.CheckAsync();
        if (!wasLocked || _waitsForKeyring)
        {
            return;
        }

        if (OperatingSystem.IsLinux() && CloudService.IsKeyringLocked)
        {
            _waitsForKeyring = true;
            await LinuxApp.WaitForKeyringAsync(CancellationToken.None);
            _waitsForKeyring = false;
            await CloudService.CheckAsync();
        }

        await RefreshPersonalAppsAsync();
    }

    /// <summary>The apps whose update waited until they were closed: those closed now are updated (one run at a time).</summary>
    private static async Task UpdateClosedAppsAsync()
    {
        if (_updatingClosed || AppService.WaitingUntilClosed().Count == 0)
        {
            return;
        }

        _updatingClosed = true;
        try
        {
            var report = await AppService.UpdateClosedAppsAsync();
            if (report.Updated.Count + report.Failed.Count > 0)
            {
                AppsUpdated?.Invoke(null, report);
            }
        }
        catch (Exception exception) when (exception is BusinessException or IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Updating the closed apps: {exception.Message}");
        }
        finally
        {
            _updatingClosed = false;
        }
    }

    private static async Task LoadAndDetectAsync()
    {
        await LiveCatalog.LoadCacheAsync();
        await CatalogService.LoadCacheAsync();
        await AppService.DetectInstalledAsync();
    }

    /// <summary>The store is opened: its catalog is asked again (GitHub, at most every 5 minutes), and what is new in it with its version.</summary>
    public static async Task RefreshCatalogAsync()
    {
        if (!_started)
        {
            return; // the tests and the snapshots
        }

        var before = AppCatalog.Current;
        await LiveCatalog.RefreshAsync();
        if (!ReferenceEquals(before, AppCatalog.Current))
        {
            await AppService.RefreshAsync();
        }
    }

    /// <summary>
    /// "Jetzt abrufen" (Einstellungen › Cloud), a sign-in or a sign-out: the catalog of the personal apps at once, then the state of every app.
    /// </summary>
    public static async Task RefreshPersonalAppsAsync()
    {
        await CatalogService.RefreshAsync(manual: true);
        await AppService.RefreshAsync();
    }

    /// <summary>
    /// Reads the state of every app – the catalog of the store and of the personal apps first, so a new app is there with its version; <paramref name="automatic"/> may install updates (setting) and
    /// announce new ones (and fetches the catalog at most every 5 minutes; "Nach Updates suchen" always).
    /// </summary>
    public static async Task RefreshAsync(bool automatic)
    {
        try
        {
            await LiveCatalog.RefreshAsync();
            await CatalogService.RefreshAsync(manual: !automatic);
            await AppService.RefreshAsync();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or HttpRequestException)
        {
            Log.Warning($"Refreshing the apps failed: {exception.Message}");
            return;
        }

        if (automatic && AppService.IsOffline)
        {
            OfflineRetry.Start();
            return;
        }

        OfflineRetry.Stop();
        OfflineRetry.Interval = FirstRetry;
        var settings = SettingsService.Get();
        if (automatic && settings.UpdateAppsAutomatically && !AccessPolicy.AreAppChangesDisabled && AppService.IsSupported)
        {
            try
            {
                var report = await AppService.UpdateAllAsync(quietOnly: true);
                if (report.Updated.Count + report.Failed.Count > 0)
                {
                    AppsUpdated?.Invoke(null, report);
                }
            }
            catch (BusinessException exception)
            {
                Log.Warning($"Automatic app update: {exception.Message}");
            }
        }

        var waiting = AppService.Query(new AppQuery(Filter: AppFilter.Updates))
            .Where(status => status.Latest is not null && Announced.Add($"{status.App.Id}:{status.Latest.Version.Text}"))
            .ToList();
        if (waiting.Count > 0 && settings.NotifyAboutAppUpdates)
        {
            UpdatesFound?.Invoke(null, waiting);
        }
    }
}
