using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using MatDesktop;
using MatLauncher.Controls;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Setup;

/// <summary>
/// The Windows setup of MatLauncher in MatDesktop's setup window (SETUP-01, SETUP-02): one window for install, update and
/// uninstall, 600 × 560, the footer with "Version x · channel" (SETUP-07). Install: Welcome (per user, no administrator
/// rights, where to: SETUP-03) → Options → Progress → Finish. Update: Welcome with the installed and the new version →
/// Progress → Finish. Uninstall: what goes and "Auch meine Einstellungen löschen" (off) → Progress → Finish (SETUP-04). The
/// apps installed with the launcher stay: they are programs of their own. The work (InstallService) runs on a background
/// task and reports its steps; the window only steers and cannot be closed halfway through.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class MatLauncherSetup
{
    /// <summary>Shows the assistant; <paramref name="finished"/> gets true when the program folder has to be removed after this process ended.</summary>
    public static void Run(bool isUninstall, Action<bool> finished)
    {
        var removeProgramFolder = false;
        var isUpdate = !isUninstall && InstallService.IsInstalled;
        var source = App.ExecutablePath;
        MatSetupWindow? window = null;
        window = Create(isUninstall, isUpdate, InstallService.InstalledVersion, InstallService.ProgramFolder, async run =>
        {
            void Report(string step) => run.Progress.Report(new MatSetupReport(step, MatSetupStepState.Done));
            try
            {
                if (isUninstall)
                {
                    removeProgramFolder = await Task.Run(() => InstallService.Uninstall(run.DeleteData, Report));
                    window!.Steps[^1].Text = UninstalledText(run.DeleteData);
                }
                else
                {
                    var choices = isUpdate ? null : Choices(run.Options);
                    await Task.Run(() => InstallService.Install(source, choices, Report));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
                                                  or System.Runtime.InteropServices.COMException or System.Security.SecurityException)
            {
                Log.Error(isUninstall ? "Uninstall failed" : "Setup failed", exception);
                throw new InvalidOperationException(F("{0}\n\nDetails stehen im Protokoll ({1}).", "{0}\n\nThe details are in the log ({1}).", exception.Message, AppPaths.LogDirectory), exception);
            }
        });

        window.Finished += (_, _) =>
        {
            if (window.StartNow)
            {
                InstallService.StartInstalled();
            }

            finished(removeProgramFolder);
        };
        window.Show();
        window.Activate();
    }

    /// <summary>
    /// The window for install (or update) or uninstall, with what it shows decided here once: the mode, the installed
    /// version and the program folder. <paramref name="work"/> is the work of the Install, Update or Uninstall button.
    /// The self test and the snapshots pass work that touches nothing.
    /// </summary>
    public static MatSetupWindow Create(bool isUninstall, bool isUpdate, string? installedVersion, string programFolder, Func<MatSetupRun, Task> work)
    {
        var mode = isUninstall ? MatSetupMode.Uninstall : isUpdate ? MatSetupMode.Update : MatSetupMode.Setup;
        IReadOnlyList<MatSetupStep> steps = mode switch
        {
            MatSetupMode.Uninstall =>
            [
                MatSetupStep.Uninstall(T("Programm, Startmenü-Eintrag, Desktop-Verknüpfung und Autostart werden entfernt. Die installierten Apps (ThixClip, ThixNote …) bleiben – sie haben ihre eigenen Einträge unter „Installierte Apps“.",
                    "The program, the Start menu entry, the desktop shortcut and the autostart are removed. The installed apps (ThixClip, ThixNote …) stay – they have their own entries under “Installed apps”.")),
            ],
            MatSetupMode.Update =>
            [
                MatSetupStep.Welcome(string.Empty, Note(T("Ein laufender MatLauncher wird beendet und danach wieder gestartet. Deine Apps und Einstellungen bleiben.",
                    "A running MatLauncher is closed and then started again. Your apps and settings stay."))),
            ],
            _ =>
            [
                // SETUP-03: for the user, without administrator rights, and where to (the folder on a line of its own).
                MatSetupStep.Welcome(
                    T("MatLauncher installiert die Mat- und Thix-Apps mit einem Klick, hält sie aktuell und startet sie. Er läuft im Infobereich der Taskleiste.",
                        "MatLauncher installs the Mat and Thix apps with one click, keeps them up to date and starts them. It runs in the notification area of the taskbar."),
                    Note(F("Wird für dein Benutzerkonto installiert – ohne Administratorrechte – nach\n{0}", "Installed for your user account – without administrator rights – to\n{0}", programFolder))),
                MatSetupStep.WithOptions(null, [.. Options()]),
            ],
        };

        var finish = isUninstall
            ? MatSetupStep.Finish(UninstalledText(deleteData: false), offersStart: false)
            : MatSetupStep.Finish(F("MatLauncher {0} ist installiert. Du findest ihn im Startmenü und im Infobereich der Taskleiste.",
                "MatLauncher {0} is installed. You find it in the Start menu and in the notification area of the taskbar.", AppInfo.Version));
        var version = isUninstall ? installedVersion ?? AppInfo.Version : AppInfo.Version;
        return new MatSetupWindow(new MatSetup(AppInfo.ProductName, version, AppInfo.Channel, mode, steps, work)
        {
            Logo = Ui.Logo,
            WordMark = WordMark(),
            InstalledVersion = installedVersion ?? T("eine ältere Version", "an older version"),
            Finish = finish,
            DeleteDataText = T("Auch meine Einstellungen löschen", "Also delete my settings"),
            DeleteDataDescription = T("Einstellungen und Protokolle von MatLauncher auf diesem Computer. Die Apps und ihre Daten bleiben in jedem Fall.",
                "The settings and logs of MatLauncher on this computer. The apps and their data stay in any case."),
        });
    }

    /// <summary>
    /// The switches of the Options step from the install options (installer.json, SETUP-08), each on as its default: the same
    /// questions a quiet install takes on its command line.
    /// </summary>
    internal static IEnumerable<MatSetupOption> Options()
    {
        var config = InstallerOptions.Config;
        if (config.Autostart is { } autostart)
        {
            yield return MatSetupOption.Autostart(T("Im Infobereich, ohne Fenster – hält die Apps aktuell", "In the notification area, without a window – keeps the apps up to date")) with { IsOn = autostart.Default };
        }

        if (config.MinimizeToTray is { } tray)
        {
            yield return new MatSetupOption(Dialogs.InstallOptionsDialog.TrayKey, Dialogs.InstallOptionsDialog.TrayTitle,
                Dialogs.InstallOptionsDialog.TrayDescription("MatLauncher"), tray.Default);
        }

        if (config.DesktopShortcut is { } shortcut)
        {
            yield return MatSetupOption.DesktopShortcut(T("Ein Startmenü-Eintrag wird immer angelegt", "A Start menu entry is always created")) with { IsOn = shortcut.Default };
        }

        if (config.AutomaticUpdates is { } updates)
        {
            yield return MatSetupOption.AutomaticUpdates(T("Neue Versionen von MatLauncher ohne Rückfrage, er startet danach neu", "New versions of MatLauncher without asking, it restarts afterwards")) with { IsOn = updates.Default };
        }
    }

    /// <summary>The answers of the Options step as install choices (a switch that was not shown: null, the default).</summary>
    internal static InstallChoices Choices(IReadOnlyDictionary<string, bool> options) => new(
        options.TryGetValue("shortcut", out var shortcut) ? shortcut : null,
        options.TryGetValue("autostart", out var autostart) ? autostart : null,
        options.TryGetValue("updates", out var updates) ? updates : null,
        MinimizeToTray: options.TryGetValue(Dialogs.InstallOptionsDialog.TrayKey, out var tray) ? tray : null);

    /// <summary>The word mark of the title bar ("Mat" and "Launcher" in the accent text) for the header of the setup.</summary>
    private static TextBlock WordMark()
    {
        var mark = new TextBlock { FontSize = MatTokens.Type.Fs2xl, FontWeight = Avalonia.Media.FontWeight.SemiBold };
        var launcher = new Run("Launcher");
        launcher.Bind(TextElement.ForegroundProperty, mark.GetResourceObservable("Mat.AccentText"));
        mark.Inlines = [new Run("Mat"), launcher];
        return mark;
    }

    /// <summary>A note under the text of a step, in the tint of information.</summary>
    private static InfoBar Note(string text)
    {
        var note = new InfoBar { Margin = new Avalonia.Thickness(0) };
        note.Show(text, InfoSeverity.Info);
        return note;
    }

    private static string UninstalledText(bool deleteData) =>
        deleteData
            ? T("MatLauncher und seine Einstellungen wurden entfernt. Die Apps bleiben installiert.", "MatLauncher and its settings were removed. The apps stay installed.")
            : T("MatLauncher wurde entfernt. Die Apps bleiben installiert.", "MatLauncher was removed. The apps stay installed.");
}
