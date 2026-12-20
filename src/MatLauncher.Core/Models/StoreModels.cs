namespace MatLauncher.Core.Models;

/// <summary>A text of the catalog in both languages of the launcher (docs/catalog.json: { "de": …, "en": … }).</summary>
public sealed record LocalText(string De, string En)
{
    /// <summary>The text in the language of the launcher.</summary>
    public override string ToString() => T(De, En);
}

/// <summary>How prominent the store shows an app ("relevance" in docs/catalog.json).</summary>
public enum AppRelevance
{
    /// <summary>For special cases (data recovery, SSH tunnels …): last in every list, on the store's start page in a section of their own.</summary>
    Special = 0,

    Normal = 1,

    /// <summary>An app for everybody: first in its category and in the recommendations.</summary>
    Top = 2,
}

/// <summary>An area of the store ("Büro"): every app is in exactly one (<see cref="ThixApp.Category"/>).</summary>
public sealed record StoreCategory(string Id, LocalText Name, LocalText Text, string Icon);

/// <summary>Apps that belong together across the categories ("Grundausstattung"), chosen by hand, in their order.</summary>
public sealed record StoreCollection(string Id, LocalText Name, LocalText Text, string Icon, string Accent, IReadOnlyList<string> AppIds);

/// <summary>An app the store's start page shows big, with words of its own.</summary>
public sealed record StoreSpotlight(string AppId, LocalText Title, LocalText Text);

/// <summary>
/// The catalog of the store as docs/catalog.json says it (<see cref="Business.CatalogFile"/> reads and checks it): the apps and how the
/// store arranges them. Immutable; <see cref="Business.AppCatalog.Current"/> is the one in use.
/// </summary>
public sealed record StoreCatalog(
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ThixApp> Apps,
    IReadOnlyList<StoreCategory> Categories,
    IReadOnlyList<StoreCollection> Collections,
    IReadOnlyList<StoreSpotlight> Spotlights,
    IReadOnlyList<LocalText> Searches)
{
    /// <summary>The entry of every app as the file holds it: an entry that did not change keeps its <see cref="ThixApp"/> (the pages rebuild nothing).</summary>
    internal IReadOnlyDictionary<string, string> Entries { get; init; } = new Dictionary<string, string>();

    /// <summary>The category with this id, or null.</summary>
    public StoreCategory? Category(string? id) => Categories.FirstOrDefault(category => category.Id == id);
}
