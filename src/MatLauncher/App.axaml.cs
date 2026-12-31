using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using MatDesktop;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;
using TrayIcon = MatLauncher.Tray.TrayIcon;

namespace MatLauncher;

/// <summary>
/// Start-up and end of MatLauncher.
///  - Windows: the published MatLauncher.exe is also its setup (RunSetupIfRequested).
///  - The look is MatDesktop's theme with MatLauncher's accent (DESK-02).
///  - One instance per user and data folder (MatSingleInstance, DESK-05): a second start opens the window of the first one.
///  - "--autostart" (sign-in) and "--tray" (after an update) start hidden in the tray / menu bar - after an update asked for in the
///    window (or with the window open) the window shows again (UpdateService.TakeShowWindowAfterUpdate).
///  - The apps: their state is read at start and every 6 hours (AppCoordinator), the launcher itself looks for its own
///    updates (UpdateCoordinator).
/// </summary>
public partial class App : Application
{
    public const string TrayArgument = "--tray";

    /// <summary>MatLauncher's accent (IDENT-01), the blue of the Thix family: MatDesktop derives every accent token from it.</summary>
    public const string Accent = "#2F6FED";

    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private MatSingleInstance? _instance;
    private TrayIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private bool _isExiting;

    /// <summary>The program file; the autostart entry points to it.</summary>
    public static string ExecutablePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "MatLauncher");

    public static App Instance => (App)Current!;

    /// <summary>The main window (null during setup).</summary>
    public MainWindow? MainWindow => _mainWindow;

    /// <summary>The main window is on the screen (not only in the tray).</summary>
    public bool IsMainWindowShown => _mainWindow is { IsVisible: true };

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // German or English (the system, or the setting Language): MatDesktop's texts, the windows and the core library follow this one choice.
        ApplyLanguage(LanguageForTests ?? SettingsService.Get().Language);
        MatTheme.Install(this, new MatThemeOptions(Accent) { Icon = Ui.AppIcon });
        // the menu of the program on macOS (instead of "About Avalonia"): Über MatLauncher = the About page, Einstellungen … = the settings page, beenden (⌘Q) = the same end as the tray's "Beenden"
        MatAppMenu.Install(this, "MatLauncher",
            about: () => ShowMainWindow(window => window.ShowAbout()),
            settings: () => ShowMainWindow(window => window.ShowSettings()),
            quit: ExitApplication);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        _desktop = desktop;
        var args = desktop.Args ?? [];

        var selfTest = Array.IndexOf(args, SelfTest.Argument);
        if (selfTest >= 0)
        {
            var report = selfTest + 1 < args.Length ? args[selfTest + 1] : Path.Combine(AppPaths.DataDirectory, "self-test.txt");
            Dispatcher.UIThread.Post(async () => EndProcess(await SelfTest.RunAsync(report)));
            return;
        }

        if (RunSetupIfRequested(args))
        {
            return;
        }

        if (!TakeSingleInstance())
        {
            EndProcess(0);
            return;
        }

        Start(args);
    }

    /// <summary>
    /// "--show-app &lt;app id&gt;" (ManagedApps.ShowAppArgument): an app MatLauncher keeps up to date asks for its page (its own updater says
    /// "Updates kommen über den MatLauncher"); null without it or for an app the launcher does not know.
    /// </summary>
    internal static Action<MainWindow>? ShowAppOf(string[] args)
    {
        if (args.Contains(ManagedApps.ConnectAppArgument))
        {
            return ManagedApps.ConnectTarget(args) is { } target ? window =>
            {
                window.ShowDetails(target.Id);
                _ = ConnectAppAsync(window, args);
            } : null;
        }

        var at = Array.IndexOf(args, ManagedApps.ShowAppArgument);
        return at >= 0 && at + 1 < args.Length && AppService.Find(args[at + 1]) is { } app
            ? window => window.ShowDetails(app.Id)
            : null;
    }

    private static bool _connectingApp;

    private static async Task ConnectAppAsync(MainWindow window, string[] args)
    {
        if (_connectingApp || Dialogs.DialogHost.IsAnyOpen)
        {
            return;
        }

        _connectingApp = true;
        try
        {
            var account = await AppService.ConnectInstalledAsync(args, (app, cloud) => Dialogs.ConfirmDialog.AskAsync(window,
                F("{0} mit MatCloud verbinden?", "Connect {0} to MatCloud?", app.Name),
                F("{0} auf diesem Computer als {1} bei {2} anmelden? Bitte nur bestätigen, wenn du die Anmeldung selbst angefordert hast.",
                    "Sign in to {0} on this computer as {1} on {2}? Confirm only if you requested this sign-in.",
                    app.Name, cloud.AccountText, cloud.ServerUrl), T("Verbinden", "Connect"), defaultCancel: true));
            if (account is not null)
            {
                await Dialogs.ConfirmDialog.ShowMessageAsync(window, T("Anmeldung bereit", "Sign-in ready"),
                    F("Wechsle zurück zu MatTalk, um die Anmeldung als {0} abzuschließen.",
                        "Return to MatTalk to finish signing in as {0}.", account));
            }
        }
        catch (BusinessException exception)
        {
            await Dialogs.ConfirmDialog.ShowMessageAsync(window, T("MatTalk mit MatCloud verbinden", "Connect MatTalk to MatCloud"), exception.Message);
        }
        finally
        {
            _connectingApp = false;
        }
    }

    /// <summary>Opens the main window (tray, second start, Dock) and optionally navigates.</summary>
    public void ShowMainWindow(Action<MainWindow>? navigate = null)
    {
        if (_mainWindow is null || _isExiting)
        {
            return;
        }

        _mainWindow.ShowWindow();
        navigate?.Invoke(_mainWindow);
    }

    /// <summary>
    /// A notification of MatLauncher's own (TRAY-04: only for what the user did not cause – or caused, but can no longer see on its page:
    /// <see cref="Ui.ShowOutcome"/>); a click opens the window.
    /// </summary>
    public void Notify(string title, string text, bool isWarning = false, Action<MainWindow>? navigate = null)
    {
        NotifiedForTests?.Invoke(title, text);
        MatNotification.Show(title, text, isWarning, () => ShowMainWindow(navigate));
    }

    /// <summary>Tests: told the title and the sentence of every notification.</summary>
    internal static Action<string, string>? NotifiedForTests { get; set; }

    /// <summary>The setting "Erscheinungsbild": Wie das System, Hell, Dunkel (DESK-02).</summary>
    public static void ApplyTheme(ThemeChoice theme) => MatTheme.SetAppearance(theme switch
    {
        ThemeChoice.Light => MatAppearance.Light,
        ThemeChoice.Dark => MatAppearance.Dark,
        _ => MatAppearance.System,
    });

    /// <summary>The language the tests run in, whatever the system and the settings say (set before the test app starts; else an English runner of CI starts the app in English).</summary>
    internal static string? LanguageForTests { get; set; }

    /// <summary>Sets the language of the process (null = the system); at the start, and in the tests and the snapshots.</summary>
    public static string ApplyLanguage(string? setting) => MatLanguage.Apply(setting);

    /// <summary>"Jetzt neu starten" of the setting Language: a new process waits for this one, which ends as Beenden does.</summary>
    public void Restart()
    {
        if (MatRestart.Start())
        {
            ExitApplication();
        }
    }

    /// <summary>"Beenden": ends the application (an app that is being installed goes on by itself: its setup is its own process).</summary>
    public void ExitApplication()
    {
        if (_isExiting)
        {
            return;
        }

        Release();
        _desktop?.Shutdown(0);
    }

    /// <summary>Logging off, a restart of the computer and "Beenden" in the Dock end MatLauncher without <see cref="ExitApplication"/>: what it holds goes there too.</summary>
    internal void ReleaseAtExitOf(IControlledApplicationLifetime lifetime) => lifetime.Exit += (_, _) => Release();

    private void Release()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        UiWatchdog.Stop();
        Log.Info("MatLauncher exiting");
        AppCoordinator.Stop();
        _trayIcon?.Dispose();
        if (_mainWindow is not null)
        {
            _mainWindow.IsExiting = true;
            _mainWindow.Close();
        }

        _instance?.Dispose();
    }

    /// <summary>
    /// Ends the process through the main loop. Shutting down straight from OnFrameworkInitializationCompleted (update,
    /// quiet uninstall, second instance) throws "Dispatcher shut down" because the loop has not started yet.
    /// </summary>
    private void EndProcess(int exitCode) => Dispatcher.UIThread.Post(() => _desktop?.Shutdown(exitCode));

    private void Start(string[] args)
    {
        Dispatcher.UIThread.UnhandledException += OnUnhandledException;
        ReleaseAtExitOf(_desktop!);
        UiWatchdog.Start();
        Log.Info($"MatLauncher {AppInfo.Version} starting on {UpdateService.PlatformKey} ({string.Join(' ', args)})");

        // was ThixLauncher: its settings, its autostart and shortcuts come over and the old installation goes (LegacyLauncher)
        if (TakeOverOldLauncher())
        {
            return;
        }

        ApplyTheme(SettingsService.Get().Theme);
        SettingsService.Changed += (_, settings) => Ui.Post(() => ApplyTheme(settings.Theme));

        _mainWindow = new MainWindow();
        _mainWindow.ExitRequested += (_, _) => Dispatcher.UIThread.Post(() => ExitApplication());
        _trayIcon = new TrayIcon(this);
        // "Anwendung ins Tray minimieren": the icon only while it is on (Einstellungen › Allgemein changes it at once)
        TrayBehavior.ApplyTrayIcon();
        SettingsService.Changed += (_, _) => Ui.Post(TrayBehavior.ApplyTrayIcon);

        // After an update asked for in the window (or with the window open) the window comes back, even though the restart says "--tray".
        // Without the tray a start in the background would leave nothing to see: then the window shows.
        var startHidden = (args.Contains(TrayArgument) || args.Contains(AutostartService.StartupArgument)) && !UpdateService.TakeShowWindowAfterUpdate()
                          && TrayBehavior.MinimizeToTray && ShowAppOf(args) is null;
        if (!startHidden)
        {
            _mainWindow.ShowWindow();
            ShowAppOf(args)?.Invoke(_mainWindow);
        }

        // Crashed or hung last time: say so, with the report.
        Dispatcher.UIThread.Post(() => Dialogs.ProblemReportDialog.ShowUnseen(), DispatcherPriority.Background);

        // macOS: opening the app again (Finder, Spotlight, the Dock) shows the window.
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
        {
            activatable.Activated += (_, activation) =>
            {
                if (activation.Kind == ActivationKind.Reopen)
                {
                    ShowMainWindow();
                }
            };
        }

        // The apps: what is installed and what their channel offers; updates are offered or (setting) installed.
        AppCoordinator.UpdatesFound += (_, updates) =>
        {
            var names = string.Join(", ", updates.Select(status => $"{status.App.Name} {status.Latest?.Version.Text}"));
            Notify(updates.Count == 1 ? T("Update verfügbar", "Update available") : T("Updates verfügbar", "Updates available"),
                F("{0} – im Launcher installieren.", "{0} – install in the launcher.", names),
                navigate: window => window.ShowApps(AppFilter.Updates));
        };
        AppCoordinator.AppsUpdated += (_, report) =>
        {
            if (report.Updated.Count > 0)
            {
                Notify(T("Apps aktualisiert", "Apps updated"), F("{0} wurde automatisch aktualisiert.", "{0} was updated automatically.", string.Join(", ", report.Updated)));
            }

            foreach (var (app, reason) in report.Failed)
            {
                Notify(F("{0} nicht aktualisiert", "{0} not updated", app), reason, isWarning: true);
            }
        };
        AppCoordinator.Start(atSignIn: args.Contains(AutostartService.StartupArgument));

        // The launcher itself (OTA, full auto update optional).
        UpdateCoordinator.Checked += (_, result) =>
        {
            _trayIcon?.SetUpdateAvailable(result.IsUpdateAvailable);
            if (result is { IsUpdateAvailable: true, Manifest: { } manifest } && (!SettingsService.Get().InstallUpdatesAutomatically || !UpdateService.MayInstallAutomatically(manifest)))
            {
                Notify(T("MatLauncher-Update verfügbar", "MatLauncher update available"),
                    F("Version {0} kann installiert werden (Einstellungen › Updates).", "Version {0} can be installed (Settings › Updates).", manifest.Version),
                    navigate: window => window.ShowSettings(Pages.SettingsPage.UpdatesTab));
            }
        };
        UpdateCoordinator.Start();
    }

    /// <summary>
    /// The command line of SETUP-05 with the install options of SETUP-08 (InstallerOptions; a wrong value: exit code 2, the
    /// reason on stderr and in the log, nothing installed).
    /// Windows: the published MatLauncher.exe is its own setup (InstallService):
    ///  - "--uninstall" (from "Installierte Apps"): the uninstall assistant, or silently with "--quiet".
    ///  - "--quiet [options]" (ThixInstall, an administrator): installs without a window; "--start" starts it in the tray.
    ///  - "--update [options]" (downloaded by the update check): installs itself silently and starts the installed MatLauncher in the tray.
    ///  - started anywhere else than the program folder (e.g. from Downloads): the setup assistant.
    /// Both systems: "--configure [options]" applies the options to the installed MatLauncher and ends. A development build
    /// (not single-file) runs as the application otherwise.
    /// </summary>
    private bool RunSetupIfRequested(string[] args)
    {
        SetupRequest request;
        try
        {
            request = InstallerOptions.Parse(args);
        }
        catch (BusinessException exception)
        {
            Log.Warning($"Setup arguments refused: {exception.Message}");
            Console.Error.WriteLine(exception.Message);
            EndProcess(2);
            return true;
        }

        if (request.Action == SetupAction.Configure)
        {
            var executable = OperatingSystem.IsWindows() && File.Exists(InstallService.InstalledExecutable) ? InstallService.InstalledExecutable : ExecutablePath;
            InstallerOptions.Apply(request.Choices, executable, Log.Info);
            EndProcess(0);
            return true;
        }

        return OperatingSystem.IsWindows() && RunWindowsSetup(request);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private bool RunWindowsSetup(SetupRequest request)
    {
        if (request.Action == SetupAction.Uninstall)
        {
            if (request.Quiet)
            {
                if (InstallService.Uninstall(deleteUserData: false, Log.Info))
                {
                    InstallService.ScheduleProgramFolderRemoval();
                }

                EndProcess(0);
                return true;
            }

            Setup.MatLauncherSetup.Run(isUninstall: true, removeProgramFolder =>
            {
                if (removeProgramFolder)
                {
                    InstallService.ScheduleProgramFolderRemoval();
                }

                EndProcess(0);
            });
            return true;
        }

        // over an old ThixLauncher (its updater starts this setup with "--update"): its settings first, so the install keeps them
        if (request.Action is SetupAction.Install or SetupAction.Update || !InstallService.IsInstalledExecutable(ExecutablePath))
        {
            AdoptOldLauncherData();
        }

        if (request.Action is SetupAction.Install or SetupAction.Update)
        {
            var isUpdate = request.Action == SetupAction.Update;
            var exitCode = 0;
            try
            {
                InstallService.Install(ExecutablePath, request.Choices, Log.Info);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
                                                  or System.Runtime.InteropServices.COMException or System.Security.SecurityException)
            {
                Log.Error(isUpdate ? "Update failed" : "Quiet install failed", exception);
                Console.Error.WriteLine(exception.Message);
                exitCode = 1;
            }

            // an update starts MatLauncher again; a quiet install only with "--start"
            if ((isUpdate || request.Start) && File.Exists(InstallService.InstalledExecutable))
            {
                InstallService.StartInstalled(TrayArgument);
            }

            EndProcess(exitCode);
            return true;
        }

#if SINGLE_FILE
        const bool isPublishedBuild = true;
#else
        const bool isPublishedBuild = false;
#endif
        if (isPublishedBuild && !InstallService.IsInstalledExecutable(ExecutablePath))
        {
            Setup.MatLauncherSetup.Run(isUninstall: false, _ => EndProcess(0));
            return true;
        }

        return false;
    }

    /// <summary>The setup (Windows): ThixLauncher's data, unless this is a development run or one with its own data folder.</summary>
    private static void AdoptOldLauncherData()
    {
#if SINGLE_FILE
        if (!AppPaths.HasOverride && !AppInfo.IsLocalBuild)
        {
            LegacyLauncher.AdoptData();
        }
#endif
    }

    /// <summary>
    /// The installed MatLauncher at its start (LegacyLauncher): ThixLauncher's data once, then – a little later, when the setup that the old
    /// updater started has ended – what is left of the old installation. macOS: running from ThixLauncher.app (the old updater swapped
    /// its content) it moves itself to MatLauncher.app and opens again from there: true = this process ends.
    /// </summary>
    private bool TakeOverOldLauncher()
    {
        var executable = ExecutablePath;
        if (!LegacyLauncher.AppliesTo(executable))
        {
            return false;
        }

        LegacyLauncher.AdoptData();
        if (OperatingSystem.IsMacOS() && LegacyLauncher.OldBundleToRename(executable) is { } oldBundle)
        {
            MacAppBundle.StartRename(oldBundle);
            _instance?.Dispose();
            EndProcess(0);
            return true;
        }

        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            LegacyLauncher.RemoveOldInstallation(executable);
        });
        return false;
    }

    /// <summary>
    /// One instance per user and data folder (MatSingleInstance, DESK-05): a second start hands its arguments to the first
    /// one, which shows its window, and ends. A development run with its own MATLAUNCHER_DATA_DIR does not meet the
    /// installed one. On Windows the setup may also ask the running instance to end (ListenForExitSignal).
    /// </summary>
    private bool TakeSingleInstance()
    {
        _instance = new MatSingleInstance(AppInfo.ProductName, AppPaths.HasOverride ? AppPaths.DataDirectory : null);
        _instance.SecondStart += (_, args) => Ui.Post(() => ShowMainWindow(ShowAppOf(args)));
        if (!_instance.TryClaim(_desktop?.Args ?? []))
        {
            Log.Info("MatLauncher runs already: its window was asked to show");
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            ListenForExitSignal();
        }

        return true;
    }

    /// <summary>The setup asks a running MatLauncher to end (update, uninstall).</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private void ListenForExitSignal()
    {
        if (AppPaths.HasOverride)
        {
            return; // a development run with its own data folder is none of the setup's business
        }

        var exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstallService.ExitSignalName);
        var listener = new Thread(() =>
        {
            exitSignal.WaitOne();
            Ui.Post(() =>
            {
                Log.Info("Setup asked MatLauncher to end");
                ExitApplication();
            });
        })
        {
            IsBackground = true,
            Name = "MatLauncher exit signal listener",
        };
        listener.Start();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled error", e.Exception);
        e.Handled = true;
        if (e.Exception is BusinessException business)
        {
            Notify("MatLauncher", business.Message, isWarning: true);
            return;
        }

        Notify(T("Unerwarteter Fehler", "Unexpected error"),
            F("{0} – Details im Protokoll ({1}).", "{0} – details in the log ({1}).", e.Exception.Message, AppPaths.LogDirectory), isWarning: true);
    }
}
