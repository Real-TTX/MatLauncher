using MatLauncher.Core.Business;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatLauncher.Controls;
using MatLauncher.Core.Models;

namespace MatLauncher.Dialogs;

/// <summary>What the user chose for the update of an app that is open.</summary>
public enum AppOpenChoice
{
    /// <summary>Nothing happens (Abbrechen, Esc, the window closed).</summary>
    Cancel,

    /// <summary>"Nach dem Schließen aktualisieren": the update waits until the app is closed (AppService.UpdateWhenClosed).</summary>
    UpdateWhenClosed,

    /// <summary>"Beenden und aktualisieren": the app's setup ends it and updates it now.</summary>
    QuitAndUpdate,
}

/// <summary>
/// The question when "Aktualisieren" meets an app that is open (<see cref="AppActions.RunAsync"/>): the app's logo, why, and "Nach dem Schließen
/// aktualisieren" (the default: nothing is lost), "Beenden und aktualisieren" (not for an app with jobs of hours – that one is never ended
/// from here), "Abbrechen" (Esc).
/// </summary>
public sealed class AppOpenDialog : MatWindow
{
    private readonly Button _later;

    private AppOpenDialog(AppStatus status)
    {
        var app = status.App;
        Title = F("{0} ist geöffnet", "{0} is open", app.Name);
        Width = 740; // the three buttons in one row
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        this.Use(BackgroundProperty, "Mat.Surface");

        CanQuit = !AppService.IsNeverEnded(app);
        MessageText = CanQuit
            ? F("Ein Update würde {0} beenden. Du kannst es aktualisieren lassen, sobald du {0} schließt – oder jetzt beenden und aktualisieren; was in {0} nicht gespeichert ist, geht dabei verloren.",
                "An update would quit {0}. You can let it update as soon as you close {0} – or quit and update it now; whatever is not saved in {0} is lost.", app.Name)
            : !app.IsLeftAloneWhileRunning
            ? F("{0} wird aktualisiert, sobald du es schließt.", "{0} is updated as soon as you close it.", app.Name)
            : F("{0} läuft gerade – ein laufender Auftrag würde abbrechen. Es wird aktualisiert, sobald du {0} schließt.",
                "{0} is running – a running job would stop. It is updated as soon as you close {0}.", app.Name);

        _later = new Button
        {
            Content = new IconLabel { Icon = "clock", Text = T("Nach dem Schließen aktualisieren", "Update when closed") },
            IsDefault = true,
            Theme = Ui.Theme("MatButton.Primary"),
        };
        _later.Click += (_, _) => Choose(AppOpenChoice.UpdateWhenClosed);
        var quit = new Button { Content = new IconLabel { Icon = "download", Text = T("Beenden und aktualisieren", "Quit and update") }, IsVisible = CanQuit };
        quit.Click += (_, _) => Choose(AppOpenChoice.QuitAndUpdate);
        var cancel = new Button { Content = new IconLabel { Icon = "x", Text = T("Abbrechen", "Cancel") }, IsCancel = true };
        cancel.Click += (_, _) => Choose(AppOpenChoice.Cancel);

        var heading = new TextBlock
        {
            Text = F("{0} ist geöffnet", "{0} is open", app.Name),
            FontSize = MatTokens.Type.FsLg,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var logo = new AppLogo { AppId = app.Id, FallbackIcon = app.Icon, Size = 40 };
        AutomationProperties.SetName(logo, app.Name);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12), Children = { logo, heading } };
        DockPanel.SetDock(logo, Dock.Left);
        logo.Margin = new Thickness(0, 0, 14, 0);

        var text = new SelectableTextBlock { Text = MessageText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 18) }
            .Use(SelectableTextBlock.ForegroundProperty, "Mat.TextMuted");

        Content = new StackPanel
        {
            Margin = new Thickness(24, 22),
            Children = { head, text, new ActionBar { Children = { _later, quit, cancel } } },
        };
        Opened += (_, _) => _later.Focus();
    }

    /// <summary>What was chosen (Cancel until a button was pressed).</summary>
    public AppOpenChoice Choice { get; private set; } = AppOpenChoice.Cancel;

    /// <summary>"Beenden und aktualisieren" is offered (not for an app with jobs of hours).</summary>
    public bool CanQuit { get; }

    /// <summary>The sentence of the dialog (tests, snapshots).</summary>
    public string MessageText { get; }

    /// <summary>Presses a button as the user would (tests).</summary>
    internal void Choose(AppOpenChoice choice)
    {
        Choice = choice;
        Close();
    }

    /// <summary>Asks on the owner, or – from the tray without the window – as a window of its own.</summary>
    public static async Task<AppOpenChoice> AskAsync(Window? owner, AppStatus status)
    {
        var dialog = new AppOpenDialog(status);
        await DialogHost.ShowAsync(dialog, owner);
        return dialog.Choice;
    }
}
