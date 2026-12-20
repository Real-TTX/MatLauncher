using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Core.Business;

/// <summary>
/// How the store arranges the apps (docs/catalog.json: categories, relevance, collections, spotlights): the sections of its start page, a
/// category, what goes well with an app. Only apps the launcher shows here (<see cref="AppService.All"/>): a hidden one is in no section.
/// </summary>
public static class StoreFront
{
    /// <summary>How long an app is new in the store.</summary>
    private static readonly TimeSpan NewFor = TimeSpan.FromDays(14);

    private const int MaxNew = 8;

    /// <summary>The apps the start page shows big one after the other, the ones not installed first; without any in the catalog the first recommendation.</summary>
    public static IReadOnlyList<(AppStatus Status, StoreSpotlight? Words)> Spotlights()
    {
        var all = ById();
        var chosen = AppCatalog.Current.Spotlights.Where(spotlight => all.ContainsKey(spotlight.AppId))
            .Select(spotlight => (Status: all[spotlight.AppId], Words: (StoreSpotlight?)spotlight))
            .OrderBy(each => each.Status.IsInstalled).ToList();
        return chosen.Count > 0 ? chosen : AppService.All().Take(1).Select(status => (status, (StoreSpotlight?)null)).ToList();
    }

    /// <summary>The personal apps of the signed-in account.</summary>
    public static IReadOnlyList<AppStatus> Personal() => AppService.All().Where(status => status.App.IsPersonal).ToList();

    /// <summary>The apps that came into the store last, the newest first.</summary>
    public static IReadOnlyList<AppStatus> Newest() =>
        AppService.All().Where(status => status.App.Added is not null)
            .OrderByDescending(status => status.App.Added).ThenByDescending(status => status.App.Relevance).ThenBy(status => status.App.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxNew).ToList();

    /// <summary>The app came into the store in the last two weeks.</summary>
    public static bool IsNew(ThixApp app) =>
        app.Added is { } added && AppClock.Today - added.ToDateTime(TimeOnly.MinValue) is var age && age >= TimeSpan.Zero && age < NewFor;

    /// <summary>The categories that have an app here, in the order of the catalog.</summary>
    public static IReadOnlyList<StoreCategory> Categories()
    {
        var used = AppService.Apps.Select(app => app.Category).ToHashSet();
        return AppCatalog.Current.Categories.Where(category => used.Contains(category.Id)).ToList();
    }

    /// <summary>Every app of a category: the ones for everybody first, the ones for special cases last, each by name.</summary>
    public static IReadOnlyList<AppStatus> InCategory(string categoryId) => ByRelevance(AppService.All().Where(status => status.App.Category == categoryId));

    /// <summary>The apps for special cases, of every category.</summary>
    public static IReadOnlyList<AppStatus> Special() => ByRelevance(AppService.All().Where(status => status.App is { Relevance: AppRelevance.Special, IsPersonal: false }));

    /// <summary>The collections of which at least two apps are offered here.</summary>
    public static IReadOnlyList<StoreCollection> Collections()
    {
        var shown = AppService.Apps.Select(app => app.Id).ToHashSet(StringComparer.Ordinal);
        return AppCatalog.Current.Collections.Where(collection => collection.AppIds.Count(shown.Contains) > 1).ToList();
    }

    /// <summary>The apps of a collection in its order.</summary>
    public static IReadOnlyList<AppStatus> InCollection(StoreCollection collection)
    {
        var all = ById();
        return collection.AppIds.Where(all.ContainsKey).Select(id => all[id]).ToList();
    }

    /// <summary>Every app, the ones for everybody first.</summary>
    public static IReadOnlyList<AppStatus> ByRelevance(IEnumerable<AppStatus> apps) =>
        apps.OrderByDescending(status => status.App.Relevance).ThenBy(status => status.App.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>What goes well with an app: the other apps of its collections and its category, the ones it shares most with first.</summary>
    public static IReadOnlyList<AppStatus> Related(ThixApp app, int count = 4)
    {
        if (app.IsPersonal)
        {
            return [];
        }

        var collections = AppCatalog.Current.Collections.Where(collection => collection.AppIds.Contains(app.Id)).ToList();
        return AppService.All().Where(status => status.App.Id != app.Id && !status.App.IsPersonal)
            .Select(status => (Status: status, Score: collections.Count(collection => collection.AppIds.Contains(status.App.Id)) * 3 +
                                                      (status.App.Category is not null && status.App.Category == app.Category ? 4 : 0)))
            .Where(each => each.Score > 0)
            .OrderByDescending(each => each.Score + (int)each.Status.App.Relevance).ThenBy(each => each.Status.App.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(count).Select(each => each.Status).ToList();
    }

    /// <summary>How many apps came into the store since it was open the last time (the menu says it); none before it was open at all.</summary>
    public static int UnseenCount()
    {
        var seen = SettingsService.Get().SeenApps;
        return seen.Count == 0 ? 0 : AppService.Apps.Count(app => !app.IsPersonal && !seen.Contains(app.Id, StringComparer.Ordinal));
    }

    /// <summary>The store is open: everything in it is seen.</summary>
    public static void MarkSeen()
    {
        var apps = AppCatalog.Apps.Select(app => app.Id).Order(StringComparer.Ordinal).ToList();
        if (SettingsService.Get().SeenApps.SequenceEqual(apps))
        {
            return;
        }

        try
        {
            SettingsService.Remember(settings => settings with { SeenApps = apps });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"The apps seen in the store were not saved: {exception.Message}");
        }
    }

    private static Dictionary<string, AppStatus> ById() => AppService.All().ToDictionary(status => status.App.Id, StringComparer.Ordinal);
}
