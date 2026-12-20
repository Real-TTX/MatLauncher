using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatLauncher.Controls;
using MatLauncher.Core.Business;
using MatLauncher.Core.Models;

namespace MatLauncher.Pages;

/// <summary>
/// The page of one app, like a store: what it is, its pictures from GitHub (<see cref="StoreService.PictureAsync"/>: one big, the
/// others to choose), its newest changes on GitHub (<see cref="StoreService.ChangesAsync"/>), what is installed and what the channel
/// offers, where it lives and how its package is checked, with every action. It follows the state of the app while it is shown
/// (an installation from the store or the tray shows here too).
/// </summary>
public partial class AppDetailPage : UserControl
{
    private bool _refreshPosted;
    private int _changesLoad;
    private string? _changesOf;
    private ThixApp? _app;

    public AppDetailPage()
    {
        InitializeComponent();
        BigPicture.Stretch = Stretch.Uniform;
        AppService.Changed += (_, _) => PostRefresh();
        AppService.AppsChanged += (_, _) => PostRefresh();
        SettingsService.Changed += (_, _) => PostRefresh();
        ActualThemeVariantChanged += (_, _) => ShowWash();
    }

    /// <summary>The page of another app was asked for (a row of "Passt gut dazu").</summary>
    public event EventHandler<string>? DetailsRequested;

    /// <summary>The apps of a category were asked for (its id).</summary>
    public event EventHandler<string>? CategoryRequested;

    /// <summary>"Zurück" (Esc): back to where the page was opened (the store or the library) – also when its app is no longer shown.</summary>
    public event EventHandler? BackRequested;

    /// <summary>The app shown (null: none yet).</summary>
    public string? AppId { get; private set; }

    public AppStatus? Status => AppId is null || AppService.Find(AppId) is null ? null : AppService.Get(AppId);

    /// <summary>The chip "Persönlich" beside the name shows (tests).</summary>
    public bool ShowsPersonalChip => PersonalChip.IsVisible;

    /// <summary>The tab "Änderungen" is offered (not for a personal app; tests).</summary>
    public bool ShowsChangesTab => ChangesTab.IsVisible;

    /// <summary>The note about the access of a personal app (null: none; tests).</summary>
    public string? AccessText => AccessMessage.IsVisible ? AccessMessage.Text : null;

    /// <summary>The words of the link back ("Store", "Bibliothek").</summary>
    public string BackText
    {
        get => BackLinkLabel.Text;
        set => BackLinkLabel.Text = value;
    }

    /// <summary>The apps that go well with this one (tests).</summary>
    public IReadOnlyList<StoreRow> Related => RelatedRows.Children.OfType<StoreRow>().ToList();

    /// <summary>The small pictures under the big one (tests).</summary>
    public IReadOnlyList<Button> ThumbnailButtons => Thumbnails.Children.OfType<Button>().ToList();

    /// <summary>The changes shown, their first lines (tests).</summary>
    public IReadOnlyList<string> ChangeTitles { get; private set; } = [];

    /// <summary>Shows the app with the overview in front and its first picture big; reads its changes from GitHub.</summary>
    public void Show(string appId)
    {
        AppId = appId;
        PageMessage.Hide();
        Tabs.SelectedItem = OverviewTab;
        Scroller.Offset = default;
        Build(AppService.Get(appId).App);
        Refresh();
    }

    /// <summary>The parts that follow the app's value: the logo, the gallery, the tabs and links a personal app does not have, its changes.</summary>
    private void Build(ThixApp app)
    {
        _app = app;
        Logo.AppId = null; // a bound logo is set anew (a personal app with a new logo)
        Logo.AppId = app.Id;
        Logo.FallbackIcon = app.Icon;
        PersonalChip.IsVisible = app.IsPersonal;
        ChangesTab.IsVisible = !app.IsPersonal;
        ProjectButton.IsVisible = !app.IsPersonal;
        ShareButton.IsVisible = StoreService.WebPageUrl(app) is not null;
        if (app.IsPersonal && Tabs.SelectedItem == ChangesTab)
        {
            Tabs.SelectedItem = OverviewTab;
        }

        ShowWash();
        var category = AppCatalog.Current.Category(app.Category);
        CategoryButton.IsVisible = category is not null;
        CategoryButton.Content = category?.Name.ToString();
        ToolTip.SetTip(CategoryButton, category is null ? null : F("Alle Apps in „{0}“", "All apps in “{0}”", category.Name));
        ShowRelated(app);
        ShowGallery(app);
        if (!app.IsPersonal)
        {
            _ = LoadChangesAsync(app);
        }
    }

    private void ShowWash() => HeaderWash.Background = AppColors.Wash(_app?.Accent, ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark);

    private void ShowRelated(ThixApp app)
    {
        RelatedRows.Children.Clear();
        foreach (var status in StoreFront.Related(app))
        {
            var row = new StoreRow(status.App);
            row.DetailsRequested += (_, _) => DetailsRequested?.Invoke(this, status.App.Id);
            row.ActionRequested += async (_, action) => await RunAsync(action, AppService.Get(status.App.Id));
            row.Show(status);
            RelatedRows.Children.Add(row);
        }

        RelatedSection.IsVisible = RelatedRows.Children.Count > 0;
    }

    /// <summary>Shows the picture at <paramref name="index"/> big and marks its small one.</summary>
    public void ShowPicture(int index)
    {
        if (Status is not { } status || index < 0 || index >= status.App.Screenshots.Count)
        {
            return;
        }

        var picture = status.App.Screenshots[index];
        BigPicture.Show(status.App, picture);
        CaptionText.Text = F("{0}  ·  Bild {1} von {2}", "{0}  ·  Picture {1} of {2}", picture.Caption, index + 1, status.App.Screenshots.Count);
        foreach (var (button, position) in ThumbnailButtons.Select((button, position) => (button, position)))
        {
            button.Classes.Set("current", position == index);
        }
    }

    public void SelectChangesTab() => Tabs.SelectedItem = ChangesTab;

    /// <summary>The big picture and a small button per picture; no pictures – no gallery.</summary>
    private void ShowGallery(ThixApp app)
    {
        Thumbnails.Children.Clear();
        Gallery.IsVisible = app.Screenshots.Count > 0;
        for (var index = 0; index < app.Screenshots.Count; index++)
        {
            var picture = app.Screenshots[index];
            var thumbnail = new AppPicture { Width = 156, Height = 96, DecodeWidth = 320, LogoSize = 32 };
            thumbnail.Show(app, picture);
            var button = new Button { Content = thumbnail, Tag = index };
            button.Classes.Add("thumbnail");
            ToolTip.SetTip(button, picture.Caption);
            Avalonia.Automation.AutomationProperties.SetName(button, F("Bild {0}: {1}", "Picture {0}: {1}", index + 1, picture.Caption));
            button.Click += (_, _) => ShowPicture((int)button.Tag!);
            Thumbnails.Children.Add(button);
        }

        if (app.Screenshots.Count > 0)
        {
            ShowPicture(0);
        }
        else
        {
            BigPicture.Show(app, null);
        }
    }

    /// <summary>The newest commits of the app's repository (the branch of the channel), in the tab "Änderungen".</summary>
    private async Task LoadChangesAsync(ThixApp app)
    {
        var load = ++_changesLoad;
        if (_changesOf != app.Id)
        {
            ChangeTitles = [];
            ChangesList.Children.Clear();
        }

        _changesOf = app.Id;
        ChangesIntro.Text = F("Die neuesten Änderungen im Projekt {0} auf GitHub (Branch {1}, Kanal {2}) – werden gelesen …", "The newest changes in the project {0} on GitHub (branch {1}, channel {2}) – reading …",
            app.Repository, StoreService.ChangesBranch, AppService.ChannelName);
        ChangesCard.IsVisible = ChangesList.Children.Count > 0;
        try
        {
            var changes = await StoreService.ChangesAsync(app);
            if (load != _changesLoad)
            {
                return;
            }

            ChangesIntro.Text = changes.Count == 0
                ? F("Im Projekt {0} gibt es noch keine Änderungen auf GitHub.", "The project {0} has no changes on GitHub yet.", app.Repository)
                : F("Die neuesten Änderungen im Projekt {0} auf GitHub (Branch {1}, Kanal {2}).", "The newest changes in the project {0} on GitHub (branch {1}, channel {2}).",
                    app.Repository, StoreService.ChangesBranch, AppService.ChannelName);
            ChangeTitles = changes.Select(change => change.Title).ToList();
            ChangesList.Children.Clear();
            foreach (var change in changes)
            {
                ChangesList.Children.Add(ChangeRow(change));
            }

            ChangesCard.IsVisible = changes.Count > 0;
        }
        catch (BusinessException exception)
        {
            if (load == _changesLoad)
            {
                ChangesIntro.Text = exception.Message;
            }
        }
    }

    /// <summary>One change: the day, the first line of the commit, a click opens it on GitHub.</summary>
    private static Button ChangeRow(AppChange change)
    {
        var day = new TextBlock { Text = Ui.FormatDate(change.Date), Width = 96, VerticalAlignment = VerticalAlignment.Top }
            .Use(TextBlock.ForegroundProperty, "Mat.TextMuted");
        var title = new TextBlock { Text = change.Title, TextWrapping = TextWrapping.Wrap };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { day, title } };
        Grid.SetColumn(title, 1);
        var button = new Button
        {
            Content = row,
            Theme = Ui.Theme("MatButton.Ghost"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 6),
        };
        ToolTip.SetTip(button, T("Auf GitHub öffnen", "Open on GitHub"));
        button.Click += (_, _) => Ui.OpenExternal(change.Url);
        return button;
    }

    public void SelectDetailsTab() => Tabs.SelectedItem = DetailsTab;

    public void Refresh()
    {
        if (AppId is { } appId && !AppService.Apps.Any(app => string.Equals(app.Id, appId, StringComparison.OrdinalIgnoreCase)))
        {
            // the app went (a personal app taken away and not installed, a sign-out): back to where the page was opened
            if (VisualRoot is not null)
            {
                BackRequested?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

        if (Status is not { } status)
        {
            return;
        }

        var app = status.App;
        if (!ReferenceEquals(app, _app))
        {
            // the same app with a new value (name, logo …): built anew
            Build(app);
        }

        foreach (var row in Related.Where(row => AppService.Find(row.App.Id) is not null))
        {
            row.Show(AppService.Get(row.App.Id));
        }

        NameText.Text = app.Name;
        Features.Show(app);
        TaglineText.Text = app.Tagline;
        DescriptionText.Text = app.Description;
        Badge.Show(status);
        VersionText.Text = Ui.VersionLine(status);
        Progress.IsVisible = status.IsBusy;
        Progress.IsIndeterminate = status.Progress?.Fraction is null;
        Progress.Value = status.Progress?.Fraction ?? 0;

        InstalledText.Text = status.Installed is { } installed ? installed.VersionText ?? T("ja (Version unbekannt)", "yes (version unknown)") : T("Nein", "No");
        AvailableText.Text = status.Access switch
        {
            AppAccess.NoLongerGranted => T("Keine Updates – nicht mehr freigegeben", "No updates – no longer shared"),
            AppAccess.Unverified => T("Keine Updates, solange sich die Freigabe nicht prüfen lässt", "No updates while the sharing cannot be checked"),
            _ => status.Latest?.Version.Text ?? status.FeedError ?? T("Für dieses System gibt es noch keinen Build.", "There is no build for this system yet."),
        };
        ChannelText.Text = F("{0} (für alle Apps, Einstellungen › Apps)", "{0} (for all apps, Settings › Apps)", AppService.ChannelName);
        PublishedText.Text = status.Latest?.PublishedAt is { } published ? Ui.FormatDate(published) : "–";
        SetupText.Text = app.InstallsQuietly
            ? T("Mit einem Klick, ohne Rückfrage", "With one click, no questions asked")
            : T("Das Setup der App öffnet sich und fragt nach Ordner und Optionen", "The app’s setup opens and asks for the folder and options");
        FeaturesLabel.IsVisible = FeaturesText.IsVisible = app.Features.Count > 0;
        FeaturesText.Text = string.Join("\n", app.Features.Select(feature => $"{AppFeatures.Name(feature)}: {AppFeatures.Description(feature)}"));

        LocationText.Text = status.Installed?.Location is { Length: > 0 } location ? location : "–";
        PackageText.Text = status.Latest is { } latest
            ? latest.Size is { } size ? $"{latest.PackageFile} ({Ui.FormatBytes(size)})" : latest.PackageFile
            : "–";
        ChecksumText.Text = status.Latest?.Sha256?.ToLowerInvariant() ?? "–";
        SourceText.Text = app.IsPersonal ? T("Persönliche App über thixapps.de", "Personal app through thixapps.de") : status.Latest?.ReleasePage ?? app.ProjectUrl;
        FeedErrorLabel.IsVisible = FeedErrorText.IsVisible = status.FeedError is not null;
        FeedErrorText.Text = status.FeedError;
        ShowAccess(status);

        var primary = AppActions.Primary(status);
        PrimaryLabel.Icon = primary.Icon;
        PrimaryLabel.Text = primary.Text;
        PrimaryButton.IsEnabled = primary.Action is not null;
        ToolTip.SetTip(PrimaryButton, primary.Tip);
        var secondary = AppActions.Secondary(status);
        SecondaryButton.IsVisible = secondary is not null;
        ShowFavorite(status);
        UninstallButton.IsVisible = status.IsInstalled;
        UninstallButton.IsEnabled = AppActions.CanUninstall(status);
        ToolTip.SetTip(UninstallButton, AccessPolicy.AreAppChangesDisabled ? T("Von deiner Organisation festgelegt", "Set by your organization") : F("{0} entfernen – deine Daten bleiben", "Uninstall {0} – your data stays", app.Name));
    }

    /// <summary>The note about the access of a personal app: no longer granted, or not to be checked now (signed out, the store not reached).</summary>
    private void ShowAccess(AppStatus status)
    {
        var name = status.App.Name;
        switch (status.Access)
        {
            case AppAccess.NoLongerGranted:
                AccessMessage.Show(F("{0} ist für dein Konto nicht mehr freigegeben. Die App bleibt installiert und lässt sich öffnen und entfernen, bekommt aber keine Updates mehr.",
                        "{0} is no longer shared with your account. The app stays installed and can be opened and uninstalled, but it gets no more updates.", name),
                    InfoSeverity.Warning);
                break;
            case AppAccess.Unverified when !CloudService.IsConnected || AccessPolicy.IsCloudDisabled:
                AccessMessage.Show(F("Updates für {0} gibt es nach der Anmeldung bei der MatCloud.", "Updates for {0} come once you sign in to MatCloud.", name), InfoSeverity.Info);
                break;
            case AppAccess.Unverified:
                AccessMessage.Show(F("Ob {0} für dein Konto freigegeben ist, lässt sich gerade nicht prüfen. Updates gibt es, sobald der Store wieder erreichbar ist.",
                        "Whether {0} is shared with your account cannot be checked right now. Updates come as soon as the store can be reached again.", name),
                    InfoSeverity.Info);
                break;
            default:
                AccessMessage.Hide();
                break;
        }
    }

    /// <summary>The star of an installed app: "Zu Favoriten", or "Favorit" filled in the accent's tint; a click turns it.</summary>
    private void ShowFavorite(AppStatus status)
    {
        var isFavorite = SettingsService.IsFavorite(status.App.Id);
        FavoriteButton.IsVisible = status.IsInstalled;
        FavoriteButton.Classes.Set("on", isFavorite);
        FavoriteLabel.Text = isFavorite ? T("Favorit", "Favorite") : T("Zu Favoriten", "Add to favorites");
        FavoriteLabel.IsIconFilled = isFavorite;
        var tip = AppActions.FavoriteTip(isFavorite);
        ToolTip.SetTip(FavoriteButton, isFavorite
            ? F("{0} – nicht mehr in der Titelleiste und im Tray", "{0} – no longer in the title bar and the tray", tip)
            : F("{0} – in der Titelleiste und im Tray mit einem Klick starten", "{0} – start it with one click in the title bar and the tray", tip));
        Avalonia.Automation.AutomationProperties.SetName(FavoriteButton, $"{tip}: {status.App.Name}");
    }

    private void OnFavoriteClick(object? sender, RoutedEventArgs e)
    {
        if (Status is not { } status)
        {
            return;
        }

        try
        {
            SettingsService.SetFavorite(status.App.Id, !SettingsService.IsFavorite(status.App.Id));
        }
        catch (BusinessException exception)
        {
            PageMessage.Show(exception.Message, InfoSeverity.Error);
        }

        ShowFavorite(status);
    }

    private void PostRefresh()
    {
        if (_refreshPosted)
        {
            return;
        }

        _refreshPosted = true;
        Ui.Post(() =>
        {
            _refreshPosted = false;
            Refresh();
        });
    }

    private async Task RunAsync(AppAction action, bool askForUpdate = true)
    {
        if (Status is { } status)
        {
            await RunAsync(action, status, askForUpdate);
        }
    }

    private async Task RunAsync(AppAction action, AppStatus status, bool askForUpdate = true)
    {
        PageMessage.Hide();
        try
        {
            if (await AppActions.RunAsync(action, status, Ui.WindowOf(this), askForUpdate) is { } message)
            {
                Ui.ShowOutcome(PageMessage, AppActions.OutcomeTitle(action, status.App, failed: false), message, InfoSeverity.Success);
            }
        }
        catch (BusinessException exception)
        {
            Ui.ShowOutcome(PageMessage, AppActions.OutcomeTitle(action, status.App, failed: true), exception.Message, InfoSeverity.Error);
        }

        Refresh();
    }

    private async void OnPrimaryClick(object? sender, RoutedEventArgs e)
    {
        if (Status is { } status && AppActions.Primary(status).Action is { } action)
        {
            await RunAsync(action);
        }
    }

    // "Öffnen" beside "Aktualisieren": the choice is made, no question
    private async void OnSecondaryClick(object? sender, RoutedEventArgs e) => await RunAsync(AppAction.Open, askForUpdate: false);

    private async void OnUninstallClick(object? sender, RoutedEventArgs e) => await RunAsync(AppAction.Uninstall);

    /// <summary>The flyout of the last "Teilen" (tests).</summary>
    internal ShareFlyout? Share { get; private set; }

    private void OnShareClick(object? sender, RoutedEventArgs e)
    {
        if (_app is { } app && StoreService.WebPageUrl(app) is not null)
        {
            Share = new ShareFlyout(app);
            Share.ShowAt(ShareButton);
        }
    }

    private void OnCategoryClick(object? sender, RoutedEventArgs e)
    {
        if (_app?.Category is { } category)
        {
            CategoryRequested?.Invoke(this, category);
        }
    }

    private void OnProjectClick(object? sender, RoutedEventArgs e)
    {
        if (Status is { } status)
        {
            Ui.OpenExternal(status.App.ProjectUrl);
        }
    }

    private void OnBackClick(object? sender, RoutedEventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);

    private void OnAllChangesClick(object? sender, RoutedEventArgs e)
    {
        if (Status is { } status)
        {
            Ui.OpenExternal(StoreService.ChangesPage(status.App));
        }
    }
}
