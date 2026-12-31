using Avalonia.Controls;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;
using MatLauncher.Dialogs;

namespace MatLauncher;

/// <summary>What a button does with an app.</summary>
public enum AppAction
{
    Open,
    Install,
    Update,
    Uninstall,
}

/// <summary>A button for an app: what it does, its words and its icon (Action null: shown, but disabled).</summary>
public sealed record AppButton(AppAction? Action, string Text, string Icon, string? Tip = null);

/// <summary>
/// The actions on an app as the list, the detail page and the tray offer them – one place for their words, icons, the
/// install options before a first install (<see cref="InstallOptionsDialog"/>) and the question before removing. What may happen is decided by the business layer (<see cref="AppService"/>); its refusal comes
/// back as a <see cref="BusinessException"/> for the page to show.
/// </summary>
internal static class AppActions
{
    /// <summary>The main action of an app: Aktualisieren, Öffnen, Installieren – or a disabled word while it cannot act.</summary>
    public static AppButton Primary(AppStatus status)
    {
        if (status.IsBusy)
        {
            return new AppButton(null, T("Bitte warten …", "Please wait …"), "clock");
        }

        var locked = AccessPolicy.AreAppChangesDisabled;
        return status.State switch
        {
            AppState.UpdateAvailable when !locked => new AppButton(AppAction.Update, T("Aktualisieren", "Update"), "download",
                status.WaitsForClose
                    ? F("Wird auf {0} aktualisiert, sobald {1} geschlossen ist", "Updates to {0} as soon as {1} is closed", status.Latest?.Version.Text, status.App.Name)
                    : F("Auf {0} aktualisieren", "Update to {0}", status.Latest?.Version.Text)),
            AppState.UpdateAvailable or AppState.Installed => status.CanLaunch
                ? new AppButton(AppAction.Open, T("Öffnen", "Open"), "play", F("{0} starten", "Start {0}", status.App.Name))
                : new AppButton(null, T("Öffnen", "Open"), "play", T("Die Programmdatei wurde nicht gefunden.", "The program file was not found.")),
            _ when status.Latest is null => new AppButton(null, T("Nicht verfügbar", "Not available"), "x-circle",
                status.FeedError ?? T("Für dieses System gibt es noch keinen Build.", "There is no build for this system yet.")),
            _ when locked => new AppButton(null, T("Installieren", "Install"), "download", T("Von deiner Organisation festgelegt", "Set by your organization")),
            _ => new AppButton(AppAction.Install, T("Installieren", "Install"), "download",
                status.App.InstallsQuietly ? null : T("Das Setup der App öffnet sich und fragt nach den Optionen.", "The app's setup opens and asks for the options.")),
        };
    }

    /// <summary>The second action of an installed app with an update: Öffnen (null: none).</summary>
    public static AppButton? Secondary(AppStatus status) =>
        status is { State: AppState.UpdateAvailable, CanLaunch: true } && !AccessPolicy.AreAppChangesDisabled
            ? new AppButton(AppAction.Open, T("Öffnen", "Open"), "play", F("{0} starten", "Start {0}", status.App.Name))
            : null;

    /// <summary>
    /// Starting the installed version – the click on the picture of a tile or the logo of a row, a double click, Space, the
    /// favourites in the title bar and the tray; also while an update waits (that one is "Aktualisieren"). Null while the app
    /// is not installed, busy or its program file is missing.
    /// </summary>
    public static AppButton? Start(AppStatus status) =>
        status.CanLaunch ? new AppButton(AppAction.Open, T("Starten", "Start"), "play", F("{0} starten", "Start {0}", status.App.Name)) : null;

    /// <summary>The title of an action's outcome when it comes as a notification (<see cref="Ui.ShowOutcome"/>): "ThixPaper nicht installiert".</summary>
    public static string OutcomeTitle(AppAction action, ThixApp app, bool failed) => (action, failed) switch
    {
        (AppAction.Install, false) => F("{0} installiert", "{0} installed", app.Name),
        (AppAction.Install, true) => F("{0} nicht installiert", "{0} not installed", app.Name),
        (AppAction.Update, false) => F("{0} aktualisiert", "{0} updated", app.Name),
        (AppAction.Update, true) => F("{0} nicht aktualisiert", "{0} not updated", app.Name),
        (AppAction.Uninstall, false) => F("{0} entfernt", "{0} removed", app.Name),
        (AppAction.Uninstall, true) => F("{0} nicht entfernt", "{0} not removed", app.Name),
        (_, false) => F("{0} gestartet", "{0} started", app.Name),
        _ => F("{0} nicht gestartet", "{0} not started", app.Name),
    };

    /// <summary>The words of the star: "Zu Favoriten hinzufügen" or "Aus Favoriten entfernen".</summary>
    public static string FavoriteTip(bool isFavorite) =>
        isFavorite ? T("Aus Favoriten entfernen", "Remove from favorites") : T("Zu Favoriten hinzufügen", "Add to favorites");

    /// <summary>Deinstallieren is offered for installed apps that are not busy (disabled under the policy).</summary>
    public static bool CanUninstall(AppStatus status) => status.IsInstalled && !status.IsBusy && !AccessPolicy.AreAppChangesDisabled && AppService.IsSupported;

    /// <summary>
    /// Whether starting the app asks about its waiting update first (<see cref="StartAsync"/>): an update waits, nothing runs on the app,
    /// the policy lets apps change and the user did not turn the question off (Einstellungen › Apps).
    /// </summary>
    public static bool AsksForUpdateBeforeStart(AppStatus status) =>
        status is { HasUpdate: true, IsBusy: false } && !AccessPolicy.AreAppChangesDisabled && AppService.IsSupported
        && SettingsService.Get().AskForUpdateBeforeStart;

    /// <summary>
    /// Starts an installed app – every way of starting (tiles, rows, the menu, Space, the favourites in the title bar, the tray) comes
    /// here. While an update waits it asks first (<see cref="UpdateBeforeStartDialog"/>, unless <paramref name="askForUpdate"/> is false:
    /// the "Öffnen" beside "Aktualisieren" is that choice already): updated first, it then starts the new version. Returns the sentence of
    /// what happened (null: started as it was, or cancelled); throws <see cref="BusinessException"/> when the update or the start failed –
    /// after a failed update nothing starts.
    /// </summary>
    public static async Task<string?> StartAsync(AppStatus status, Window? owner, bool askForUpdate = true)
    {
        status = AppService.Get(status.App.Id); // a card's status may be a moment old
        var app = status.App;
        // an app that runs already, also in the tray, only comes to the front: whoever wants its window waits for no update
        if (askForUpdate && AsksForUpdateBeforeStart(status) && !await AppService.IsRunningAsync(app.Id))
        {
            // null: the question for this app is open already (another start of it, e.g. the tray and the window) – it was brought to the front
            var dialog = await UpdateBeforeStartDialog.AskAsync(owner, status);
            if (dialog is null || dialog.Choice == UpdateBeforeStartChoice.Cancel)
            {
                return null;
            }

            if (dialog.DontAskAgain)
            {
                try
                {
                    SettingsService.Update(settings => settings with { AskForUpdateBeforeStart = false });
                }
                catch (BusinessException exception)
                {
                    // the choice to start stands: not asking again is only a wish – it is asked again next time
                    Log.Warning($"\"Nicht mehr fragen\" not saved: {exception.Message}");
                }
            }

            // what happened while the question was open (an update from the tray or the window): updated already, it just starts
            if (dialog.Choice == UpdateBeforeStartChoice.UpdateAndStart && AppService.Get(app.Id).HasUpdate)
            {
                await AppService.InstallAsync(app.Id, null);
                await AppService.LaunchAsync(app.Id);
                return F("{0} wurde auf {1} aktualisiert und gestartet.", "{0} was updated to {1} and started.",
                    app.Name, AppService.Get(app.Id).Installed?.VersionText);
            }
        }

        await AppService.LaunchAsync(app.Id);
        return null;
    }

    /// <summary>
    /// Runs the action; returns the sentence of what happened (null: nothing to say, e.g. after a start, or the user did not confirm).
    /// Throws <see cref="BusinessException"/> when the business layer refuses or the action failed. <paramref name="askForUpdate"/>: see
    /// <see cref="StartAsync"/>.
    /// </summary>
    public static async Task<string?> RunAsync(AppAction action, AppStatus status, Window? owner, bool askForUpdate = true)
    {
        var app = status.App;
        switch (action)
        {
            case AppAction.Open:
                return await StartAsync(status, owner, askForUpdate);

            case AppAction.Install:
            case AppAction.Update:
                AppService.EnsureActionsAllowed(); // MatLauncher's own update is about to end it: said now, not after the questions
                // a first install of an app that offers install options (SETUP-08) asks them first
                InstallChoices? choices = null;
                if (action == AppAction.Install && AppService.InstallOptionsOf(app.Id) is { } offered)
                {
                    choices = await InstallOptionsDialog.AskAsync(owner, app, offered);
                    if (choices is null)
                    {
                        return null;
                    }
                }

                // an update never goes into an open app unasked (its setup would end it): later, now, or not at all
                var closeIfOpen = false;
                if (action == AppAction.Update && await AppService.IsOpenAsync(app.Id))
                {
                    switch (await AppOpenDialog.AskAsync(owner, status))
                    {
                        case AppOpenChoice.UpdateWhenClosed:
                            AppService.UpdateWhenClosed(app.Id);
                            return F("{0} wird aktualisiert, sobald du es schließt.", "{0} is updated as soon as you close it.", app.Name);
                        case AppOpenChoice.QuitAndUpdate:
                            closeIfOpen = true;
                            break;
                        default:
                            return null;
                    }
                }

                var cloudAccount = await AppService.InstallAsync(app.Id, choices, closeIfOpen: closeIfOpen);
                var now = AppService.Get(app.Id);
                if (action == AppAction.Update)
                {
                    return F("{0} wurde auf {1} aktualisiert.", "{0} was updated to {1}.", app.Name, now.Installed?.VersionText);
                }

                return cloudAccount is null
                    ? F("{0} {1} ist installiert.", "{0} {1} is installed.", app.Name, now.Installed?.VersionText)
                    : F("{0} {1} ist installiert und meldet sich beim ersten Start bei der MatCloud an ({2}).",
                        "{0} {1} is installed and signs in to MatCloud when it first starts ({2}).", app.Name, now.Installed?.VersionText, cloudAccount);

            case AppAction.Uninstall:
                AppService.EnsureActionsAllowed();
                if (!await ConfirmDialog.AskAsync(owner, F("{0} deinstallieren?", "Uninstall {0}?", app.Name),
                        F("{0} wird von diesem Computer entfernt. Deine Daten und Einstellungen der App bleiben erhalten – eine spätere Installation findet sie wieder.",
                            "{0} will be removed from this computer. Your data and the app's settings are kept – a later installation finds them again.", app.Name),
                        T("Deinstallieren", "Uninstall"), isDestructive: true))
                {
                    return null;
                }

                await AppService.UninstallAsync(app.Id);
                return F("{0} wurde entfernt.", "{0} was removed.", app.Name);

            default:
                return null;
        }
    }
}
