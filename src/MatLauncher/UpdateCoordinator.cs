using Avalonia.Threading;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher;

/// <summary>
/// When to look for updates and what to do with one: check shortly after start and every 6 hours (when enabled),
/// install on its own with "full auto update", otherwise only point to it (tray, settings).
/// </summary>
internal static class UpdateCoordinator
{
    private static readonly DispatcherTimer Timer = new() { Interval = UpdateService.CheckInterval };

    /// <summary>Raised on the UI thread with the newest result.</summary>
    public static event EventHandler<UpdateCheckResult>? Checked;

    public static void Start()
    {
        if (!UpdateService.CanUpdate)
        {
            return;
        }

        Timer.Tick += async (_, _) => await CheckInBackgroundAsync();
        Timer.Start();

        // The first check waits a bit: the sign-in has more important things to do.
        DispatcherTimer.RunOnce(() => _ = CheckInBackgroundAsync(), TimeSpan.FromSeconds(45));
    }

    public static async Task<UpdateCheckResult> CheckAsync()
    {
        var result = await UpdateService.CheckAsync();
        Checked?.Invoke(null, result);
        return result;
    }

    /// <summary>
    /// Downloads and starts the installation, then ends MatLauncher; the update starts it again - with its window when the update was asked
    /// for there (<paramref name="showWindow"/>) or the window was open, else quietly in the tray. Between the download and the start it
    /// waits until no app is being installed, updated or removed and no dialog is open (<see cref="PauseAppActionsAsync"/>): ending the
    /// launcher would cut such an install off without a word.
    /// </summary>
    public static async Task InstallAsync(UpdateManifest manifest, IProgress<double>? progress = null, bool showWindow = false)
    {
        try
        {
            await UpdateService.DownloadAndStartInstallerAsync(manifest, progress, showWindowAfter: showWindow || App.Instance.IsMainWindowShown,
                beforeStart: PauseAppActionsAsync);
        }
        catch
        {
            AppService.ResumeActions(); // the update did not start: the apps can be changed again
            throw;
        }

        App.Instance.ExitApplication();
    }

    /// <summary>
    /// Waits until nothing runs on an app and no dialog (install options, a question before a start or a removal) is open, then pauses the
    /// actions on the apps (<see cref="AppService.TryPauseActions"/>) – checked together on the UI thread, where a click starts an action.
    /// </summary>
    internal static async Task PauseAppActionsAsync()
    {
        var waited = false;
        while (!await Dispatcher.UIThread.InvokeAsync(() => !Dialogs.DialogHost.IsAnyOpen && AppService.TryPauseActions()))
        {
            if (!waited)
            {
                Log.Info("The update of MatLauncher waits until the apps are installed and the open questions answered");
                waited = true;
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        if (waited)
        {
            Log.Info("The apps are done: the update of MatLauncher goes on");
        }
    }

    private static async Task CheckInBackgroundAsync()
    {
        // The new version could not start while the display of a Mac sleeps: the update waits for it, and this one works through the night.
        if (MatDesktop.MatDisplay.PostponeUntilOn(CheckInBackgroundAsync))
        {
            return;
        }

        var settings = SettingsService.Get();
        if (!settings.CheckForUpdates)
        {
            return;
        }

        try
        {
            var result = await CheckAsync();
            if (result is { IsUpdateAvailable: true, Manifest: { } manifest } && settings.InstallUpdatesAutomatically && UpdateService.MayInstallAutomatically(manifest))
            {
                Log.Info($"Full auto update: installing {manifest.Version}");
                await InstallAsync(manifest);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or Core.Models.BusinessException)
        {
            Log.Warning($"Automatic update failed: {exception.Message}");
        }
    }
}
