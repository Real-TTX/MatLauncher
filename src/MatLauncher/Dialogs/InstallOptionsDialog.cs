using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatLauncher.Controls;
using MatLauncher.Core.Models;

namespace MatLauncher.Dialogs;

/// <summary>
/// The questions of an app's setup before its first install (SETUP-08): one switch per option the app offers on this system
/// (<see cref="Core.Business.AppService.InstallOptionsOf"/>) – Desktop-Verknüpfung, Beim Anmelden starten, Anwendung ins Tray minimieren,
/// Updates automatisch installieren, and "&lt;.ext&gt;-Dateien mit &lt;App&gt; öffnen" per file type –, each set to the app's default. Installieren / Abbrechen;
/// Esc cancels. The dialog only asks: the business layer turns the answers into the setup's arguments.
/// </summary>
public sealed class InstallOptionsDialog : MatWindow
{
    public const string ShortcutKey = "shortcut";
    public const string AutostartKey = "autostart";
    public const string UpdatesKey = "updates";
    public const string TrayKey = "tray";
    public const string FileTypeKey = "type:";

    /// <summary>The words of the option "Anwendung ins Tray minimieren" – the same in this dialog, the setup and Einstellungen.</summary>
    public static string TrayTitle => T("Anwendung ins Tray minimieren", "Minimize to tray");

    /// <summary>What "Anwendung ins Tray minimieren" does for <paramref name="appName"/> on this system.</summary>
    public static string TrayDescription(string appName) => OperatingSystem.IsMacOS()
        ? F("Beim Schließen läuft {0} in der Menüleiste weiter, ohne Symbol im Dock – aus: Schließen beendet {0}",
            "When closed, {0} keeps running in the menu bar, without an icon in the Dock – off: closing quits {0}", appName)
        : F("Beim Schließen läuft {0} im Infobereich der Taskleiste weiter – aus: kein Symbol dort, Schließen beendet {0}",
            "When closed, {0} keeps running in the notification area of the taskbar – off: no icon there, closing quits {0}", appName);

    private readonly Dictionary<string, ToggleSwitch> _switches = new(StringComparer.Ordinal);
    private readonly InstallerConfig _config;
    private bool _confirmed;

    private InstallOptionsDialog(ThixApp app, InstallerConfig config)
    {
        _config = config;
        Title = F("{0} installieren", "Install {0}", app.Name);
        Width = 500;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        this.Use(BackgroundProperty, "Mat.Surface");

        InstallButton = new Button
        {
            Content = new IconLabel { Icon = "download", Text = T("Installieren", "Install") },
            IsDefault = true,
            Theme = Ui.Theme("MatButton.Primary"),
        };
        InstallButton.Click += (_, _) =>
        {
            _confirmed = true;
            Close();
        };
        var cancel = new Button { Content = new IconLabel { Icon = "x", Text = T("Abbrechen", "Cancel") }, IsCancel = true };
        cancel.Click += (_, _) => Close();

        var heading = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 14,
            Margin = new Thickness(0, 0, 0, 10),
            Children =
            {
                new AppLogo { AppId = app.Id, FallbackIcon = app.Icon, Size = 40 },
                new TextBlock { Text = Title, FontSize = MatTokens.Type.FsLg, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        var text = new TextBlock
        {
            Text = F("So richtet sich {0} ein – ändern kannst du das später in {0}.", "This is how {0} sets itself up – you can change it later in {0}.", app.Name),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14),
        }.Use(TextBlock.ForegroundProperty, "Mat.TextMuted");

        var rows = new StackPanel();
        foreach (var (key, title, description, isOn) in Questions(app, config))
        {
            var toggle = new ToggleSwitch { IsChecked = isOn, OnContent = string.Empty, OffContent = string.Empty };
            AutomationProperties.SetName(toggle, title);
            _switches[key] = toggle;
            rows.Children.Add(new MatSettingRow { Title = title, Description = description, Content = toggle });
        }

        if (rows.Children.LastOrDefault() is MatSettingRow last)
        {
            last.BorderThickness = new Thickness(0);
        }

        var card = new Border { Padding = new Thickness(16, 0), Margin = new Thickness(0, 0, 0, 22), Child = rows }.Themed("MatCard");
        Content = new StackPanel { Margin = new Thickness(24, 22), Children = { heading, text, card, new ActionBar { Children = { InstallButton, cancel } } } };
        Opened += (_, _) => InstallButton.Focus();
    }

    /// <summary>The switches by their key ("shortcut", "autostart", "tray", "updates", "type:.md").</summary>
    internal IReadOnlyDictionary<string, ToggleSwitch> Switches => _switches;

    internal Button InstallButton { get; }

    /// <summary>The answers as they stand (an option that is not asked stays null).</summary>
    internal InstallChoices Choices => new(
        Answer(ShortcutKey),
        Answer(AutostartKey),
        Answer(UpdatesKey),
        _config.FileTypes.Count == 0
            ? null
            : _config.FileTypes.Where(type => Answer(FileTypeKey + type.Extension) == true).Select(type => type.Extension).ToList(),
        Answer(TrayKey));

    /// <summary>Asks the questions; the answers, or null when the user cancelled.</summary>
    public static async Task<InstallChoices?> AskAsync(Window? owner, ThixApp app, InstallerConfig config)
    {
        var dialog = new InstallOptionsDialog(app, config);
        await DialogHost.ShowAsync(dialog, owner);
        return dialog._confirmed ? dialog.Choices : null;
    }

    /// <summary>The questions in the order of the setup assistant, each with the app's default.</summary>
    private static IEnumerable<(string Key, string Title, string Description, bool IsOn)> Questions(ThixApp app, InstallerConfig config)
    {
        if (config.DesktopShortcut is { } shortcut)
        {
            yield return (ShortcutKey, T("Desktop-Verknüpfung", "Desktop shortcut"), T("Ein Startmenü-Eintrag wird immer angelegt", "A Start menu entry is always created"), shortcut.Default);
        }

        if (config.Autostart is { } autostart)
        {
            yield return (AutostartKey, T("Beim Anmelden starten", "Start at sign-in"),
                F("{0} startet mit deiner Anmeldung im Hintergrund", "{0} starts in the background when you sign in", app.Name), autostart.Default);
        }

        if (config.MinimizeToTray is { } tray)
        {
            yield return (TrayKey, TrayTitle, TrayDescription(app.Name), tray.Default);
        }

        if (config.AutomaticUpdates is { } updates)
        {
            yield return (UpdatesKey, T("Updates automatisch installieren", "Install updates automatically"),
                F("Neue Versionen von {0} ohne Rückfrage", "New versions of {0} without asking", app.Name), updates.Default);
        }

        foreach (var type in config.FileTypes)
        {
            yield return (FileTypeKey + type.Extension, F("{0}-Dateien mit {1} öffnen", "Open {0} files with {1}", type.Extension, app.Name), type.Name, type.Default);
        }
    }

    private bool? Answer(string key) => _switches.TryGetValue(key, out var toggle) ? toggle.IsChecked == true : null;
}
