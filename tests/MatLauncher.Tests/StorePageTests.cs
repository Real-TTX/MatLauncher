using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MatLauncher.Controls;
using MatLauncher.Core.Business;
using MatLauncher.Core.Models;
using MatLauncher.Pages;

namespace MatLauncher.Tests;

/// <summary>The store as a person uses it: the start page and its sections, the bar of the categories, the search, an app's page and the way back, and a new app while it is open.</summary>
public sealed class StorePageTests
{
    private static RawInputModifiers RawCommand => OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    [AvaloniaFact]
    public async Task The_start_page_has_the_banner_what_is_new_the_collections_every_category_and_the_special_apps()
    {
        using var data = new TestData();
        data.System.Add(AppCatalog.Find("thixclip")!, "0.1.9-20261110");
        await AppService.RefreshAsync();
        var window = OpenStore();
        var store = window.Store;

        Assert.Equal(StoreView.Home, store.View);
        Assert.NotNull(store.HeroAppId);
        Assert.Equal(StoreFront.Newest().Select(status => status.App.Id), store.Shelves.Single().Cards.Select(card => card.App.Id));
        Assert.Equal(AppCatalog.Current.Collections.Select(collection => collection.Id), store.CollectionCards.Select(card => card.Collection.Id));

        // every app for special cases is in its own section at the end, none of them among its category
        var rows = store.HomeRows.Select(row => row.App).ToList();
        var special = StoreFront.Special().Select(status => status.App.Id).ToList();
        Assert.Equal(special, rows.TakeLast(special.Count).Select(app => app.Id));
        Assert.Equal(special.Count, rows.Count(app => app.Relevance == AppRelevance.Special));
        Assert.Equal(AppCatalog.Current.Categories.Select(category => category.Id), rows.SkipLast(special.Count).Select(app => app.Category).Distinct());

        // a row: the round button installs; while that runs the line says so, then it opens the app; a click beside it opens the page
        data.System.Hold = new TaskCompletionSource();
        var row = store.HomeRows.First(each => each.App.Id == "thixcalc");
        Assert.Equal("Installieren: ThixCalc", AutomationProperties.GetName(row.ActionButton));
        Click(row.ActionButton);
        await WaitUntil(window, () => row.Status!.IsBusy && row.Line != row.App.Tagline);
        Assert.Same(store, window.PageHost.Content);
        Assert.False(row.ActionButton.IsVisible);
        data.System.Hold.TrySetResult();
        await WaitUntil(window, () => AutomationProperties.GetName(row.ActionButton) == "Öffnen: ThixCalc" && row.ActionButton.IsVisible);
        Assert.Equal(row.App.Tagline, row.Line);
        Assert.Equal("Aktualisieren: ThixClip", AutomationProperties.GetName(store.HomeRows.First(each => each.App.Id == "thixclip").ActionButton));
        Click(row);
        Settle(window);
        Assert.Equal("thixcalc", Assert.IsType<AppDetailPage>(window.PageHost.Content).AppId);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_bar_leads_to_every_category_and_Esc_back_to_the_start_page_then_to_the_library()
    {
        using var data = new TestData();
        await AppService.RefreshAsync();
        var window = OpenStore();
        var store = window.Store;
        Assert.Equal(["Entdecken", .. AppCatalog.Current.Categories.Select(category => category.Name.De), "Alle Apps"], store.CategoryButtons.Select(button => button.Content));
        Assert.Equal(["Entdecken"], Current(store));

        Click(store.CategoryButtons.Single(button => button.Content is "System"));
        Settle(window);
        Assert.Equal((StoreView.Category, "System"), (store.View, store.SectionTitle.Text));
        Assert.Equal(["System"], Current(store));
        Assert.Equal(StoreFront.InCategory("system").Select(status => status.App.Id), store.Cards.Select(card => card.App.Id));
        Assert.False(store.SortBox.IsVisible);

        // every app: by importance, by name, the newest; only those not installed
        Click(store.CategoryButtons[^1]);
        Settle(window);
        Assert.Equal(AppCatalog.Apps.Count, store.Cards.Count);
        store.SortBox.SelectedIndex = 1;
        Assert.Equal(store.Cards.Select(card => card.App.Name).Order(StringComparer.CurrentCultureIgnoreCase), store.Cards.Select(card => card.App.Name));
        store.SortBox.SelectedIndex = 2;
        Assert.Equal(store.Cards.Select(card => card.App.Added).OrderDescending(), store.Cards.Select(card => card.App.Added));
        await AppService.InstallAsync("thixclip");
        store.FilterBox.SelectedIndex = 1;
        Assert.DoesNotContain(store.Cards, card => card.App.Id == "thixclip");
        Assert.Equal(AppCatalog.Apps.Count - 1, store.Cards.Count);

        // a collection keeps the order it was given
        store.ShowHome();
        Settle(window);
        var collection = store.CollectionCards[0];
        Click(collection);
        Settle(window);
        Assert.Equal(collection.Collection.AppIds, store.Cards.Select(card => card.App.Id));
        Assert.Empty(Current(store));

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Same(store, window.PageHost.Content);
        Assert.Equal(StoreView.Home, store.View);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Same(window.Apps, window.PageHost.Content);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Typing_searches_the_best_hit_is_big_and_a_search_without_result_offers_others()
    {
        using var data = new TestData();
        await AppService.RefreshAsync();
        var window = OpenStore();
        var store = window.Store;

        // no field has the keyboard: what is typed goes into the search
        window.KeyTextInput("e");
        window.KeyTextInput("xcel");
        Settle(window);
        Assert.Equal("excel", store.SearchBox.Text);
        Assert.Equal(StoreView.Search, store.View);
        Assert.Equal("thixcalc", store.Hits[0].App.Id);
        Assert.Equal("Passt zu „Excel“", store.Hits[0].Reason);
        Assert.True(store.BestHit.IsVisible);
        Assert.Equal("1 App", store.ResultsText.Text);

        // the next search: the row of the old best hit becomes one of many, and the big one is another
        store.SearchBox.Text = "tabelle";
        Settle(window);
        Assert.Contains(store.Hits, row => row.App.Id == "thixcalc");
        store.SearchBox.Text = "tastatur";
        Settle(window);
        Assert.Equal("thixglide", store.Hits[0].App.Id);
        Assert.True(store.WeakHits.IsVisible); // the ones that only mention it
        Assert.Equal(store.Hits.Count, store.Hits.Select(row => row.App.Id).Distinct().Count());

        store.SearchBox.Text = "Exel";
        Settle(window);
        Assert.Equal("Dafür gibt es nichts. Meintest du „Excel“?", store.ResultsText.Text);

        store.SearchBox.Text = "Kaffeemaschine";
        Settle(window);
        Assert.Empty(store.Hits);
        Assert.True(store.EmptyState.IsVisible);
        var suggestions = store.SuggestedSearches.Children.OfType<Button>().ToList();
        Assert.Equal(AppCatalog.Current.Searches.Select(search => search.De), suggestions.Select(button => button.Content));
        Click(suggestions[0]);
        Settle(window);
        Assert.Equal("thixpdf", store.Hits[0].App.Id);

        // the big one installs; Esc leaves the search
        Click(store.BestAction);
        await WaitUntil(window, () => AppService.Get("thixpdf") is { IsInstalled: true, IsBusy: false });
        await WaitUntil(window, () => store.BestActionLabel.Text == "Öffnen");
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);
        Assert.Equal(("", StoreView.Home), (store.SearchBox.Text, store.View));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_search_of_the_library_leads_on_to_the_store()
    {
        using var data = new TestData();
        data.System.Add(AppCatalog.Find("thixclip")!, "0.1.12-20261115");
        await AppService.RefreshAsync();
        var window = new MainWindow();
        window.ShowWindow();
        Settle(window);
        window.KeyTextInput("power");
        window.KeyTextInput("point");
        Settle(window);
        Assert.Equal("powerpoint", window.Apps.SearchBox.Text);
        Assert.Empty(window.Apps.Cards);
        Assert.Equal("1 Treffer im Store ansehen", window.Apps.SearchStoreLabel.Text);
        Click(window.Apps.SearchStoreButton);
        Settle(window);
        Assert.Same(window.Store, window.PageHost.Content);
        Assert.Equal("thixshow", window.Store.Hits[0].App.Id);

        window.ShowApps();
        window.Apps.SearchBox.Text = "Kaffeemaschine";
        Settle(window);
        Assert.False(window.Apps.SearchStoreButton.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_page_of_an_app_leads_to_its_category_and_to_apps_that_go_with_it_and_back_the_same_way()
    {
        using var data = new TestData();
        await AppService.RefreshAsync();
        var window = OpenStore();
        window.ShowDetails("thixwrite");
        Settle(window);
        Assert.Equal("Store", window.Detail.BackText);
        Assert.Equal("Büro", window.Detail.CategoryButton.Content);
        var related = window.Detail.Related;
        Assert.Equal(StoreFront.Related(AppCatalog.Find("thixwrite")!).Select(status => status.App.Id), related.Select(row => row.App.Id));

        var next = related[0].App;
        Click(related[0]);
        Settle(window);
        Assert.Equal(next.Id, window.Detail.AppId);
        Assert.Equal("ThixWrite", window.Detail.BackText);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);
        Assert.Equal(("thixwrite", "Store"), (window.Detail.AppId, window.Detail.BackText));

        Click(window.Detail.CategoryButton);
        Settle(window);
        Assert.Same(window.Store, window.PageHost.Content);
        Assert.Equal("Büro", window.Store.SectionTitle.Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_app_published_while_the_launcher_runs_comes_into_the_open_store_with_its_logo_and_the_menu_counts_it()
    {
        using var data = new TestData();
        await AppService.RefreshAsync();
        var window = OpenStore();
        Assert.Equal("Store", StoreLabel(window));
        var row = window.Store.HomeRows.First(each => each.App.Id == "thixclip");

        window.ShowApps();
        Settle(window);
        LiveCatalogTests.Publish(data);
        await LiveCatalog.RefreshAsync();
        await AppService.RefreshAsync();
        await WaitUntil(window, () => StoreLabel(window) == "Store (1 neu)");

        window.ShowStore();
        await WaitUntil(window, () => window.Store.HomeRows.Any(each => each.App.Id == "thixneu"));
        await WaitUntil(window, () => StoreLabel(window) == "Store"); // seen
        Assert.NotSame(row, window.Store.HomeRows.First(each => each.App.Id == "thixclip")); // the sections were built again
        window.Store.ShowCategory("everyday");
        Settle(window);
        var card = window.Store.Cards.Single(each => each.App.Id == "thixneu");
        await WaitUntil(window, () => card.Logo.ShowsPicture);
        Click(card.InstallButton);
        await WaitUntil(window, () => AppService.Get("thixneu") is { IsInstalled: true, IsBusy: false });
        window.Close();
    }

    private static string StoreLabel(MainWindow window) => window.Sidebar.Items[1].Label;

    private static List<object?> Current(StorePage store) => store.CategoryButtons.Where(button => button.Classes.Contains("current")).Select(button => button.Content).ToList();

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));

    private static MainWindow OpenStore()
    {
        var window = new MainWindow();
        window.ShowWindow();
        window.ShowStore();
        Settle(window);
        return window;
    }

    private static void Settle(Window window)
    {
        for (var round = 0; round < 6; round++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        window.UpdateLayout();
    }

    private static async Task WaitUntil(Window window, Func<bool> condition)
    {
        for (var round = 0; round < 300 && !condition(); round++)
        {
            Settle(window);
            await Task.Delay(10);
        }

        Assert.True(condition(), "the condition was not met in time");
    }
}
