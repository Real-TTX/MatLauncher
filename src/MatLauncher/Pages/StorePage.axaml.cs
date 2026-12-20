using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MatDesktop;
using MatLauncher.Controls;
using MatLauncher.Core.Business;
using MatLauncher.Core.Models;

namespace MatLauncher.Pages;

/// <summary>What the store shows.</summary>
public enum StoreView
{
    /// <summary>The start page: the banner and the sections.</summary>
    Home,

    /// <summary>The apps of a category.</summary>
    Category,

    /// <summary>The apps of a collection.</summary>
    Collection,

    /// <summary>Every app.</summary>
    All,

    /// <summary>The results of the search (as long as something is typed).</summary>
    Search,
}

/// <summary>
/// The store: what there is (<see cref="AppCatalog"/>), arranged by <see cref="StoreFront"/>. The start page shows one app big on its own
/// colour – the spotlights of the catalog, changing by themselves while nobody is busy with them –, then the sections; the bar of the
/// categories leads to each of them and to every app as tiles; typing searches (<see cref="StoreSearch"/>). A click on an app opens its page
/// (<see cref="DetailsRequested"/>), its round button installs, updates or opens it; on a tile the picture of an installed app starts it, like
/// in the library. A new catalog while the store is open (<see cref="LiveCatalog"/>) rebuilds the sections; every other change only shows the
/// new state on the rows and tiles that are there.
/// </summary>
public partial class StorePage : UserControl
{
    private const string AllId = "*";

    /// <summary>The rows a category shows on the start page.</summary>
    private const int RowsPerCategory = 6;

    /// <summary>The height of a screenshot of the apps in its width (1180 x 760).</summary>
    private const double ScreenshotShape = 760d / 1180;

    private static readonly TimeSpan HeroTime = TimeSpan.FromSeconds(9);

    private readonly Dictionary<string, AppCard> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, StoreRow> _resultRows = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<StoreRow> _homeRows = [];
    private readonly ControlTheme _tile;
    private readonly DispatcherTimer _heroTimer = new() { Interval = HeroTime };
    private List<object> _homeOf = [];
    private List<object> _barOf = [];
    private StoreView _browsing = StoreView.Home;
    private string? _part;
    private string? _heroId;
    private ThixApp? _heroApp;
    private string? _bestId;
    private bool _refreshPosted;

    public StorePage()
    {
        InitializeComponent();
        _tile = this.TryFindResource("AppTile", out var tile) && tile is ControlTheme theme
            ? theme
            : throw new InvalidOperationException("The control theme AppTile is missing (Pages/TileStyles.axaml).");
        AppList.ItemContainerTheme = _tile;
        FilterBox.SelectedIndex = SortBox.SelectedIndex = 0;
        FilterBox.SelectionChanged += (_, _) => Refresh();
        SortBox.SelectionChanged += (_, _) => Refresh();
        SearchBox.TextChanged += (_, _) =>
        {
            Scroller.Offset = default;
            Refresh();
        };
        WireList(AppList);
        OnClick(HeroPictureFrame, () => RequestDetails(_heroId));
        OnClick(BestPictureFrame, () => RequestDetails(_bestId));

        _heroTimer.Tick += (_, _) => PlayHero();
        AppService.Changed += (_, _) => PostRefresh();
        AppService.AppsChanged += (_, _) => PostRefresh();
        SettingsService.Changed += (_, _) => PostRefresh();
        ActualThemeVariantChanged += (_, _) => ShowBestWash();
        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
        Refresh();
    }

    /// <summary>
    /// In a narrow window the search gives way to the title, and the banner and the best hit keep their words and drop the picture; in a wide
    /// one the words get more room and the picture keeps the size of a screenshot at the right, running out of the banner.
    /// </summary>
    private void Arrange(double width)
    {
        SearchBox.Width = Math.Clamp(width - 270, 150, 360);
        var hasRoom = width >= 720;
        HeroPictureFrame.IsVisible = BestPictureFrame.IsVisible = hasRoom;
        var content = width - 56; // the margins of the page
        var words = Math.Clamp(content * 0.42, 390, 560);
        HeroContent.ColumnDefinitions = new ColumnDefinitions(hasRoom ? $"{words:0},*" : "*,28");
        HeroPictureFrame.Width = Math.Clamp(content - words + 52, 200, 820);
        BestHitContent.ColumnDefinitions = new ColumnDefinitions(hasRoom ? "*,*" : "*,0");
        BestPictureFrame.Width = Math.Clamp(content / 2 + 32, 200, 640);
        // the whole screenshot in its shape, cut at its foot by the frame: its top says which app it is
        HeroPicture.Height = HeroPictureFrame.Width * ScreenshotShape;
        BestPicture.Height = BestPictureFrame.Width * ScreenshotShape;
    }

    /// <summary>The page of an app was asked for (a tile, a row, Enter, "Mehr erfahren", a big picture).</summary>
    public event EventHandler<string>? DetailsRequested;

    /// <summary>What the store shows now.</summary>
    public StoreView View => Search.Length > 0 ? StoreView.Search : _browsing;

    /// <summary>The tiles of the list shown (a category, a collection, every app), in their order.</summary>
    public IReadOnlyList<AppCard> Cards => View is StoreView.Home or StoreView.Search ? [] : AppList.ItemsSource?.OfType<AppCard>().ToList() ?? [];

    /// <summary>The rows of the start page (tests).</summary>
    public IReadOnlyList<StoreRow> HomeRows => _homeRows;

    /// <summary>The shelves of the start page (tests).</summary>
    public IReadOnlyList<AppShelf> Shelves => Sections.Children.OfType<AppShelf>().Where(shelf => shelf.IsVisible).ToList();

    /// <summary>The collections of the start page (tests).</summary>
    public IReadOnlyList<CollectionCard> CollectionCards => Sections.GetLogicalDescendants().OfType<CollectionCard>().ToList();

    /// <summary>The buttons of the bar: the start page, each category, every app (tests).</summary>
    public IReadOnlyList<Button> CategoryButtons => CategoryBar.Children.OfType<Button>().ToList();

    /// <summary>What the search found, the best first (the big one's row first; tests).</summary>
    public IReadOnlyList<StoreRow> Hits => View != StoreView.Search ? []
        : [.. new[] { BestHit.IsVisible ? BestRow.Content as StoreRow : null }.OfType<StoreRow>(), .. MoreHitsRows.Children.OfType<StoreRow>(), .. WeakHitsRows.Children.OfType<StoreRow>()];

    /// <summary>The app on the banner (null: another part of the store shows).</summary>
    public string? HeroAppId => View == StoreView.Home ? _heroId : null;

    private string Search => (SearchBox.Text ?? "").Trim();

    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    /// <summary>Words typed while nothing takes them start a search.</summary>
    public void TypeSearch(string text)
    {
        SearchBox.Text += text;
        SearchBox.Focus();
        SearchBox.CaretIndex = SearchBox.Text!.Length;
    }

    /// <summary>The keyboard goes to the tiles of a list (arrows choose, Enter opens the app's page).</summary>
    public void FocusList()
    {
        if (View is StoreView.Home or StoreView.Search)
        {
            return;
        }

        if (AppList.SelectedItem is { } selected && AppList.ContainerFromItem(selected) is { } container)
        {
            container.Focus(NavigationMethod.Directional);
            return;
        }

        AppList.Focus();
    }

    public void ShowHome() => Browse(StoreView.Home, null);

    public void ShowCategory(string categoryId) => Browse(StoreView.Category, categoryId);

    public void ShowCollection(string collectionId) => Browse(StoreView.Collection, collectionId);

    /// <summary>Every app as a tile.</summary>
    public void ShowAll() => Browse(StoreView.All, AllId);

    /// <summary>Esc: out of a search, then back to the start page; false when the store is there already.</summary>
    public bool GoBack()
    {
        if (Search.Length == 0 && _browsing == StoreView.Home)
        {
            return false;
        }

        if (Search.Length > 0)
        {
            SearchBox.Text = "";
        }
        else
        {
            ShowHome();
        }

        return true;
    }

    /// <summary>Chooses the tile of an app in the list shown (and scrolls to it); false when it has none there.</summary>
    public bool Select(string appId)
    {
        if (Cards.FirstOrDefault(card => string.Equals(card.App.Id, appId, StringComparison.OrdinalIgnoreCase)) is not { } card)
        {
            return false;
        }

        AppList.SelectedItem = card;
        card.BringIntoView(); // the page scrolls, not the list
        return true;
    }

    /// <summary>Shows <paramref name="appId"/> on the banner.</summary>
    public void ShowHero(string appId)
    {
        var changed = _heroId != appId;
        _heroId = appId;
        RefreshHero(StoreFront.Spotlights());
        if (changed && VisualRoot is not null)
        {
            HeroContent.Opacity = 0;
            Ui.Post(() => HeroContent.Opacity = 1);
        }
    }

    /// <summary>The next (or previous) spotlight, round and round.</summary>
    public void MoveHero(int step)
    {
        var spotlights = StoreFront.Spotlights().Select(each => each.Status.App.Id).ToList();
        if (spotlights.Count > 0)
        {
            var index = spotlights.IndexOf(_heroId ?? "");
            ShowHero(spotlights[index < 0 ? 0 : ((index + step) % spotlights.Count + spotlights.Count) % spotlights.Count]);
        }
    }

    /// <summary>Shows the state of now: the part that is open, and the others when they are opened.</summary>
    public void Refresh()
    {
        var all = AppService.All();
        var notInstalled = all.Count(status => !status.IsInstalled);
        var count = all.Count == 1 ? T("1 App", "1 app") : F("{0} Apps", "{0} apps", all.Count);
        SubtitleText.Text = F("{0} · {1} noch nicht installiert · Kanal {2}", "{0} · {1} not installed yet · Channel {2}", count, notInstalled, AppService.ChannelName);
        SourceText.Text = T("Direkt von GitHub, jedes Paket mit SHA-256 geprüft. Neue Apps erscheinen hier von selbst.", "Straight from GitHub, every package checked with SHA-256. New apps appear here by themselves.");
        AllAppsLabel.Text = F("Alle {0} Apps ansehen", "See all {0} apps", all.Count);

        // apps that went (a personal app no longer granted and not installed, a sign-out, another catalog) take their tiles and rows along
        Forget(_cards, all);
        Forget(_resultRows, all);

        if (_browsing == StoreView.Category && StoreFront.Categories().All(category => category.Id != _part) ||
            _browsing == StoreView.Collection && StoreFront.Collections().All(collection => collection.Id != _part))
        {
            (_browsing, _part) = (StoreView.Home, null);
        }

        RefreshBar();
        var view = View;
        Home.IsVisible = view == StoreView.Home;
        ListView.IsVisible = view is StoreView.Category or StoreView.Collection or StoreView.All;
        Results.IsVisible = view == StoreView.Search;
        switch (view)
        {
            case StoreView.Home:
                RefreshHome(all);
                break;
            case StoreView.Search:
                RefreshResults(all);
                break;
            default:
                RefreshList(all);
                break;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // only in the running app: the headless tests and the snapshots turn the banner themselves
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime)
        {
            _heroTimer.Start();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _heroTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void Browse(StoreView view, string? part)
    {
        (_browsing, _part) = (view, part);
        AppList.SelectedItem = null;
        Scroller.Offset = default;
        if (Search.Length > 0)
        {
            SearchBox.Text = ""; // refreshes
            return;
        }

        Refresh();
    }

    // ---- the bar of the categories ------------------------------------------------------------------------------------------

    private void RefreshBar()
    {
        var categories = StoreFront.Categories();
        if (!_barOf.SequenceEqual(categories))
        {
            _barOf = [.. categories];
            CategoryBar.Children.Clear();
            CategoryBar.Children.Add(BarButton(T("Entdecken", "Discover"), null, ShowHome));
            foreach (var category in categories)
            {
                CategoryBar.Children.Add(BarButton(category.Name.ToString(), category.Id, () => ShowCategory(category.Id)));
            }

            CategoryBar.Children.Add(BarButton(T("Alle Apps", "All apps"), AllId, ShowAll));
        }

        var view = View;
        foreach (var button in CategoryButtons)
        {
            var isCurrent = view switch
            {
                StoreView.Home => button.Tag is null,
                StoreView.Category or StoreView.All => Equals(button.Tag, _part),
                _ => false,
            };
            button.Classes.Set("current", isCurrent);
            AutomationProperties.SetItemStatus(button, isCurrent ? T("ausgewählt", "selected") : "");
        }
    }

    private static Button BarButton(string text, string? tag, Action open)
    {
        var button = new Button { Content = text, Tag = tag };
        button.Classes.Add("store-category");
        button.Click += (_, _) => open();
        return button;
    }

    // ---- the start page -----------------------------------------------------------------------------------------------------

    private void RefreshHome(IReadOnlyList<AppStatus> all)
    {
        var personal = StoreFront.Personal();
        var newest = StoreFront.Newest();
        var collections = StoreFront.Collections();
        var categories = StoreFront.Categories();
        var special = StoreFront.Special();

        // the sections are built again only when an app came, went or changed, or the catalog arranges them differently
        List<object> home = [.. personal.Select(status => status.App), "|", .. newest.Select(status => status.App), "|", .. collections, "|", .. categories, "|", .. all.Select(status => status.App)];
        if (!home.SequenceEqual(_homeOf))
        {
            _homeOf = home;
            BuildSections(personal, newest, collections, categories, special);
        }

        var states = all.ToDictionary(status => status.App.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var row in _homeRows)
        {
            if (states.TryGetValue(row.App.Id, out var status))
            {
                row.Show(status);
            }
        }

        foreach (var card in Shelves.SelectMany(shelf => shelf.Cards))
        {
            if (states.TryGetValue(card.App.Id, out var status))
            {
                card.Show(status);
            }
        }

        var spotlights = StoreFront.Spotlights();
        if (_heroId is null || !states.ContainsKey(_heroId))
        {
            _heroId = spotlights.Count > 0 ? spotlights[0].Status.App.Id : null;
        }

        Hero.IsVisible = _heroId is not null;
        RefreshHero(spotlights);
    }

    private void BuildSections(IReadOnlyList<AppStatus> personal, IReadOnlyList<AppStatus> newest, IReadOnlyList<StoreCollection> collections,
        IReadOnlyList<StoreCategory> categories, IReadOnlyList<AppStatus> special)
    {
        Sections.Children.Clear();
        _homeRows.Clear();
        AddShelf(T("Für dich freigegeben", "Shared with you"), T("Persönliche Apps deines MatCloud-Kontos", "Personal apps of your MatCloud account"), personal);
        AddShelf(T("Neu im Store", "New in the store"), T("Zuletzt dazugekommen", "The latest arrivals"), newest);

        if (collections.Count > 0)
        {
            var cards = new ColumnsPanel { MinColumnWidth = 200, MaxColumns = 4, Gap = 14 };
            foreach (var collection in collections)
            {
                var card = new CollectionCard(collection, StoreFront.InCollection(collection));
                card.Click += (_, _) => ShowCollection(collection.Id);
                cards.Children.Add(card);
            }

            Sections.Children.Add(Section(T("Sammlungen", "Collections"), T("Apps, die gut zusammenpassen", "Apps that go well together"), cards));
        }

        foreach (var category in categories)
        {
            var apps = StoreFront.InCategory(category.Id);
            var shown = apps.Where(status => status.App.Relevance > AppRelevance.Special).Take(RowsPerCategory).ToList();
            if (shown.Count > 0)
            {
                var more = new Button { Content = new IconLabel { Text = F("Alle {0} ansehen", "See all {0}", apps.Count), Icon = null }, VerticalAlignment = VerticalAlignment.Bottom }.Themed("MatButton.Link");
                more.Click += (_, _) => ShowCategory(category.Id);
                AutomationProperties.SetName(more, F("{0}: alle {1} Apps ansehen", "{0}: see all {1} apps", category.Name, apps.Count));
                Sections.Children.Add(Section(category.Name.ToString(), category.Text.ToString(), Rows(shown), apps.Count > shown.Count ? more : null));
            }
        }

        if (special.Count > 0)
        {
            Sections.Children.Add(Section(T("Für besondere Fälle", "For special cases"), T("Spezialwerkzeuge, die man selten braucht – dann aber richtig", "Special tools you rarely need – but then badly"), Rows(special)));
        }
    }

    private void AddShelf(string title, string text, IReadOnlyList<AppStatus> apps)
    {
        if (apps.Count == 0)
        {
            return;
        }

        var shelf = new AppShelf(title, text, _tile);
        WireList(shelf.List);
        shelf.Show(apps.Select(status =>
        {
            var card = NewCard(status.App); // an app may stand on two shelves and in the lists: each place has a tile of its own
            card.Show(status);
            return card;
        }).ToList());
        Sections.Children.Add(shelf);
    }

    private ColumnsPanel Rows(IReadOnlyList<AppStatus> apps)
    {
        var rows = new ColumnsPanel { MinColumnWidth = 262, MaxColumns = 4, Gap = 4, Margin = new Thickness(-10, 0, 0, 0) };
        foreach (var status in apps)
        {
            var row = NewRow(status.App);
            row.Show(status);
            _homeRows.Add(row);
            rows.Children.Add(row);
        }

        return rows;
    }

    private static StackPanel Section(string title, string text, Control content, Control? more = null)
    {
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { StoreHeading.Texts(title, text) } };
        if (more is not null)
        {
            Grid.SetColumn(more, 1);
            more.Margin = new Thickness(16, 0, 0, 0);
            head.Children.Add(more);
        }

        return new StackPanel { Spacing = 12, Children = { head, content } };
    }

    private void RefreshHero(IReadOnlyList<(AppStatus Status, StoreSpotlight? Words)> spotlights)
    {
        if (_heroId is null || AppService.Find(_heroId) is null)
        {
            return;
        }

        var status = AppService.Get(_heroId);
        var app = status.App;
        var words = spotlights.FirstOrDefault(each => each.Status.App.Id == app.Id).Words;
        if (!ReferenceEquals(app, _heroApp))
        {
            // another app, or the same with a new value (name, logo, colour): the logo is set anew
            _heroApp = app;
            HeroPicture.Show(app, app.Screenshots.FirstOrDefault());
            HeroLogo.AppId = null;
            Hero.Background = AppColors.Banner(app.Accent);
            HeroAction.Foreground = AppColors.Ink(app.Accent);
        }

        HeroLogo.AppId = app.Id;
        HeroLogo.FallbackIcon = app.Icon;
        HeroEyebrow.Text = status.HasUpdate ? T("UPDATE VERFÜGBAR", "UPDATE AVAILABLE")
            : status.IsInstalled ? T("AUS DEINER BIBLIOTHEK", "FROM YOUR LIBRARY")
            : StoreFront.IsNew(app) ? T("NEU IM STORE", "NEW IN THE STORE")
            : T("EMPFOHLEN", "FEATURED");
        HeroName.Text = app.Name;
        HeroFeatures.Show(app);
        HeroTitle.Text = words?.Title.ToString() ?? app.Tagline;
        HeroText.Text = status.IsBusy ? Ui.BusyLine(status) : words?.Text.ToString() is { Length: > 0 } text ? text : app.Description;
        HeroShare.IsVisible = StoreService.WebPageUrl(app) is not null;
        HeroProgress.IsVisible = status.IsBusy;
        HeroProgress.IsIndeterminate = status.Progress?.Fraction is null;
        HeroProgress.Value = status.Progress?.Fraction ?? 0;
        ShowAction(HeroAction, HeroActionLabel, status);
        ToolTip.SetTip(HeroPictureFrame, F("{0}: Bilder, Änderungen und Details", "{0}: pictures, changes and details", app.Name));
        ShowDots(spotlights.Select(each => each.Status.App).ToList());
    }

    private void ShowDots(List<ThixApp> apps)
    {
        if (!HeroDots.Children.OfType<Button>().Select(dot => dot.Tag).SequenceEqual(apps.Select(app => app.Id)))
        {
            HeroDots.Children.Clear();
            foreach (var app in apps.Where(_ => apps.Count > 1))
            {
                var dot = new Button { Tag = app.Id };
                dot.Classes.Add("banner-dot");
                ToolTip.SetTip(dot, app.Name);
                AutomationProperties.SetName(dot, F("{0} zeigen", "Show {0}", app.Name));
                dot.Click += (_, _) => ShowHero(app.Id);
                HeroDots.Children.Add(dot);
            }
        }

        foreach (var dot in HeroDots.Children.OfType<Button>())
        {
            dot.Classes.Set("current", Equals(dot.Tag, _heroId));
        }
    }

    /// <summary>The next app on the banner – not while the pointer or the keyboard is on it, its app is being installed, or nobody looks.</summary>
    private void PlayHero()
    {
        if (View == StoreView.Home && Ui.WindowOf(this) is { IsActive: true } && !Hero.IsPointerOver && !Hero.IsKeyboardFocusWithin &&
            Scroller.Offset.Y < Hero.Height / 2 && _heroId is not null && AppService.Find(_heroId) is not null && !AppService.Get(_heroId).IsBusy)
        {
            MoveHero(1);
        }
    }

    // ---- a category, a collection, every app --------------------------------------------------------------------------------

    private void RefreshList(IReadOnlyList<AppStatus> all)
    {
        IReadOnlyList<AppStatus> apps;
        switch (_browsing)
        {
            case StoreView.Category:
                var category = StoreFront.Categories().First(each => each.Id == _part);
                apps = StoreFront.InCategory(category.Id);
                ShowHeading(category.Name.ToString(), category.Text.ToString(), category.Icon);
                break;
            case StoreView.Collection:
                var collection = StoreFront.Collections().First(each => each.Id == _part);
                apps = StoreFront.InCollection(collection);
                ShowHeading(collection.Name.ToString(), collection.Text.ToString(), collection.Icon);
                break;
            default:
                apps = StoreFront.ByRelevance(all);
                ShowHeading(T("Alle Apps", "All apps"), T("Klick auf eine App für Bilder, Änderungen und Details.", "Click an app for pictures, changes and details."), "grid");
                break;
        }

        FilterBox.IsVisible = SortBox.IsVisible = _browsing == StoreView.All;
        if (_browsing == StoreView.All)
        {
            apps = SortBox.SelectedIndex switch
            {
                1 => apps.OrderBy(status => status.App.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
                2 => apps.OrderByDescending(status => status.App.Added ?? DateOnly.MinValue).ThenBy(status => status.App.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
                _ => apps,
            };
            if (FilterBox.SelectedIndex == 1)
            {
                apps = apps.Where(status => !status.IsInstalled || status.IsBusy).ToList();
            }
        }

        var cards = apps.Select(status =>
        {
            var card = CardOf(status.App);
            card.Show(status);
            return card;
        }).ToList();
        if (!cards.SequenceEqual(Cards))
        {
            // the chosen app stays chosen (also when its card was rebuilt); one that went gives way to the next card
            var selected = AppList.SelectedItem as AppCard;
            var index = AppList.SelectedIndex;
            AppList.ItemsSource = cards;
            AppList.SelectedItem = selected is null ? null
                : cards.FirstOrDefault(card => card.App.Id == selected.App.Id)
                  ?? (all.All(status => status.App.Id != selected.App.Id) && cards.Count > 0 ? cards[Math.Clamp(index, 0, cards.Count - 1)] : null);
        }

        ListEmptyText.IsVisible = cards.Count == 0;
    }

    private void ShowHeading(string title, string text, string icon)
    {
        SectionTitle.Text = title;
        SectionText.Text = text;
        SectionIcon.Icon = MatIcon.Find(icon) is null ? "apps" : icon;
    }

    // ---- the search ---------------------------------------------------------------------------------------------------------

    private void RefreshResults(IReadOnlyList<AppStatus> all)
    {
        var result = StoreSearch.Find(Search, all);
        var hits = result.Hits;
        ResultsTitle.Text = F("Suche nach „{0}“", "Search for “{0}”", result.Search);
        ResultsText.Text = hits.Count == 0 ? ""
            : result.Meant is { } meant ? F("Dafür gibt es nichts. Meintest du „{0}“?", "There is nothing for that. Did you mean “{0}”?", meant)
            : result.IsPartial ? T("Keine App passt zu allen Wörtern. Diese passen zu einem Teil davon.", "No app fits all the words. These fit some of them.")
            : hits.Count == 1 ? T("1 App", "1 app") : F("{0} Apps", "{0} apps", hits.Count);
        ResultsText.IsVisible = hits.Count > 0;

        var rows = hits.Select(hit =>
        {
            var row = RowOf(hit.Status.App);
            row.Explain(result.Terms, hit.Reason);
            row.Show(hit.Status);
            return row;
        }).ToList();
        BestHit.IsVisible = rows.Count > 0;
        if (rows.Count > 0)
        {
            ShowBest(hits[0], rows[0]);
        }

        var strong = hits.Count(hit => hit.IsStrong);
        Fill(MoreHitsRows, rows.Skip(1).Take(Math.Max(0, strong - 1)).ToList());
        Fill(WeakHitsRows, rows.Skip(Math.Max(1, strong)).ToList());
        MoreHits.IsVisible = MoreHitsRows.Children.Count > 0;
        MoreHitsTitle.Text = T("Passt auch", "Also fits");
        WeakHits.IsVisible = WeakHitsRows.Children.Count > 0;

        EmptyState.IsVisible = hits.Count == 0;
        EmptyText.Text = F("Keine App passt zu „{0}“.", "No app matches “{0}”.", result.Search);
        if (hits.Count == 0)
        {
            SuggestedSearches.Children.Clear();
            foreach (var search in AppCatalog.Current.Searches.Select(search => search.ToString()))
            {
                SuggestedSearches.Children.Add(BarButton(search, null, () =>
                {
                    SearchBox.Text = search;
                    SearchBox.Focus();
                    SearchBox.CaretIndex = search.Length;
                }));
            }
        }
    }

    private void ShowBest(StoreHit hit, StoreRow row)
    {
        var app = hit.Status.App;
        if (_bestId != app.Id || !ReferenceEquals(BestRow.Content, row))
        {
            _bestId = app.Id;
            Release(row);
            BestRow.Content = row;
            BestPicture.Show(app, app.Screenshots.FirstOrDefault());
            ShowBestWash();
        }

        row.ActionButton.IsVisible = false; // the big one has its action as a button with words
        BestText.Text = app.Description;
        ShowAction(BestAction, BestActionLabel, hit.Status);
        ToolTip.SetTip(BestPictureFrame, F("{0}: Bilder, Änderungen und Details", "{0}: pictures, changes and details", app.Name));
    }

    private void ShowBestWash()
    {
        if (_bestId is not null && AppService.Find(_bestId) is { } app)
        {
            BestWash.Background = AppColors.Wash(app.Accent, ActualThemeVariant == ThemeVariant.Dark);
        }
    }

    private void Fill(ColumnsPanel panel, List<StoreRow> rows)
    {
        if (rows.SequenceEqual(panel.Children.OfType<StoreRow>()))
        {
            return;
        }

        panel.Children.Clear();
        foreach (var row in rows)
        {
            Release(row);
            panel.Children.Add(row);
        }
    }

    /// <summary>A result moves between the big one and the rows while somebody types: it leaves its old place first.</summary>
    private void Release(StoreRow row)
    {
        if (ReferenceEquals(BestRow.Content, row))
        {
            BestRow.Content = null;
        }

        (row.Parent as Panel)?.Children.Remove(row);
    }

    // ---- cards, rows, actions -----------------------------------------------------------------------------------------------

    private static void Forget<T>(Dictionary<string, T> built, IReadOnlyList<AppStatus> all)
        where T : Control
    {
        foreach (var gone in built.Keys.Where(id => all.All(status => !string.Equals(status.App.Id, id, StringComparison.OrdinalIgnoreCase))).ToList())
        {
            built.Remove(gone);
        }
    }

    /// <summary>The tile of an app in the lists: the one built for it, or a new one when the app is new or its value changed (a bound logo is not set again).</summary>
    private AppCard CardOf(ThixApp app) =>
        _cards.TryGetValue(app.Id, out var card) && ReferenceEquals(card.App, app) ? card : _cards[app.Id] = NewCard(app);

    private AppCard NewCard(ThixApp app)
    {
        var card = new AppCard(app, AppsView.Tiles, AppCardMode.Store);
        card.ActionRequested += async (_, action) => await RunAsync(action, card.Status!);
        card.DetailsRequested += (_, _) => DetailsRequested?.Invoke(this, app.Id);
        card.FavoriteRequested += (_, isFavorite) => SetFavorite(card, isFavorite);
        return card;
    }

    private StoreRow RowOf(ThixApp app) =>
        _resultRows.TryGetValue(app.Id, out var row) && ReferenceEquals(row.App, app) ? row : _resultRows[app.Id] = NewRow(app);

    private StoreRow NewRow(ThixApp app)
    {
        var row = new StoreRow(app);
        row.DetailsRequested += (_, _) => DetailsRequested?.Invoke(this, app.Id);
        row.ActionRequested += async (_, action) => await RunAsync(action, AppService.Get(app.Id));
        return row;
    }

    private static void ShowAction(Button button, IconLabel label, AppStatus status)
    {
        var primary = AppActions.Primary(status);
        label.Icon = primary.Icon;
        label.Text = primary.Text;
        button.IsEnabled = primary.Action is not null;
        ToolTip.SetTip(button, primary.Tip);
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

    private async Task RunAsync(AppAction action, AppStatus status)
    {
        PageMessage.Hide();
        try
        {
            if (await AppActions.RunAsync(action, status, Ui.WindowOf(this)) is { } message)
            {
                Ui.ShowOutcome(PageMessage, AppActions.OutcomeTitle(action, status.App, failed: false), message, InfoSeverity.Success);
            }
        }
        catch (BusinessException exception)
        {
            Ui.ShowOutcome(PageMessage, AppActions.OutcomeTitle(action, status.App, failed: true), exception.Message, InfoSeverity.Error);
        }
    }

    private async Task RunPrimaryAsync(string? appId)
    {
        if (appId is not null && AppService.Get(appId) is { } status && AppActions.Primary(status).Action is { } action)
        {
            await RunAsync(action, status);
        }
    }

    /// <summary>The star of an installed app's tile: the business layer keeps the favourites; a refusal shows here.</summary>
    private void SetFavorite(AppCard card, bool isFavorite)
    {
        PageMessage.Hide();
        try
        {
            SettingsService.SetFavorite(card.App.Id, isFavorite);
        }
        catch (BusinessException exception)
        {
            PageMessage.Show(exception.Message, InfoSeverity.Error);
        }

        card.ShowFavorite();
    }

    private void WireList(ListBox list)
    {
        list.Tapped += OnListTapped;
        list.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>
    /// A click on a tile opens the app's page – not a click on one of its buttons (they act) and not on the picture of an installed
    /// app (it started the app: the card handled the click).
    /// </summary>
    private void OnListTapped(object? sender, TappedEventArgs e)
    {
        var source = e.Source as Visual;
        if (source?.FindAncestorOfType<Button>(includeSelf: true) is not null)
        {
            return;
        }

        if (source?.FindAncestorOfType<AppCard>(includeSelf: true) is { } card)
        {
            DetailsRequested?.Invoke(this, card.App.Id);
        }
    }

    /// <summary>
    /// Enter opens the chosen app's page, Space starts an installed app or installs one that is not installed yet; Tab goes from
    /// the chosen tile through its buttons (Info, the star, the install button), then on out of the list.
    /// </summary>
    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (AppCard.TabWithin(e))
        {
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers != KeyModifiers.None || (sender as ListBox)?.SelectedItem is not AppCard card || (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            DetailsRequested?.Invoke(this, card.App.Id);
            e.Handled = true;
        }
        else if (e.Key == Key.Space)
        {
            card.RunDefaultAction();
            e.Handled = true;
        }
    }

    private static void OnClick(Control control, Action action) => control.PointerReleased += (_, e) =>
    {
        if (e.InitialPressMouseButton == MouseButton.Left)
        {
            action();
        }
    };

    private void RequestDetails(string? appId)
    {
        if (appId is not null)
        {
            DetailsRequested?.Invoke(this, appId);
        }
    }

    private async void OnHeroActionClick(object? sender, RoutedEventArgs e) => await RunPrimaryAsync(_heroId);

    private void OnHeroMoreClick(object? sender, RoutedEventArgs e) => RequestDetails(_heroId);

    private async void OnBestActionClick(object? sender, RoutedEventArgs e) => await RunPrimaryAsync(_bestId);

    private void OnBestMoreClick(object? sender, RoutedEventArgs e) => RequestDetails(_bestId);

    private void OnAllAppsClick(object? sender, RoutedEventArgs e) => ShowAll();

    /// <summary>The flyout of the last "Teilen" of the banner (tests).</summary>
    internal ShareFlyout? Share { get; private set; }

    private void OnHeroShareClick(object? sender, RoutedEventArgs e)
    {
        if (_heroApp is { } app && StoreService.WebPageUrl(app) is not null)
        {
            Share = new ShareFlyout(app);
            Share.ShowAt(HeroShare);
        }
    }
}
