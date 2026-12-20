using MatLauncher.Core.Models;

namespace MatLauncher.Core.Business;

/// <summary>
/// The apps the launcher knows. They are data, not code: docs/catalog.json (docs/CATALOG.md) – the copy this launcher carries
/// (<see cref="Bundled"/>) and, newer, the one on GitHub (<see cref="LiveCatalog"/> reads it while the launcher runs and calls
/// <see cref="Use"/>). So a new app, another text or another order of the store needs a push of that file and no release of MatLauncher.
/// </summary>
public static class AppCatalog
{
    private static readonly Lazy<StoreCatalog> File = new(ReadFile);
    private static readonly Lazy<StoreCatalog> BundledCatalog = new(() =>
        File.Value with { Apps = File.Value.Apps.Select(app => app with { LogoSha256 = null }).ToList() });

    private static StoreCatalog? _current;

    /// <summary>The catalog this launcher was built with: the start without a connection and the fallback of everything else.</summary>
    public static StoreCatalog Bundled => BundledCatalog.Value;

    /// <summary>The catalog in use.</summary>
    public static StoreCatalog Current => Volatile.Read(ref _current) ?? Bundled;

    /// <summary>Every app of the catalog in use, also retired ones (<see cref="ThixApp.IsRetired"/>: shown only while installed).</summary>
    public static IReadOnlyList<ThixApp> Apps => Current.Apps;

    /// <summary>The app with this id, or null.</summary>
    public static ThixApp? Find(string appId) =>
        Apps.FirstOrDefault(app => string.Equals(app.Id, appId, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Takes <paramref name="catalog"/> as the one in use, unless the copy of this launcher is newer (a nightly knows apps the main branch
    /// does not name yet). An app whose entry did not change keeps its value; an app the launcher was built with that is gone from the
    /// catalog is kept as a retired one, so an installation of it can still be started and removed. True when something changed.
    /// </summary>
    internal static bool Use(StoreCatalog catalog)
    {
        var now = Current;
        var next = catalog.UpdatedAt < Bundled.UpdatedAt ? Bundled : catalog;
        if (ReferenceEquals(next, now) || next.UpdatedAt == now.UpdatedAt && SameEntries(next, now))
        {
            return false;
        }

        if (!ReferenceEquals(next, Bundled))
        {
            var apps = next.Apps.Select(app =>
                now.Entries.TryGetValue(app.Id, out var before) && before == next.Entries[app.Id] ? now.Apps.First(each => each.Id == app.Id) : WithBundledLogo(app)).ToList();
            foreach (var gone in Bundled.Apps.Where(app => !next.Entries.ContainsKey(app.Id)))
            {
                if (PersonalAppRules.CollisionWith(gone, apps) is null)
                {
                    apps.Add(now.Apps.FirstOrDefault(app => app.Id == gone.Id && app.IsRetired) ?? gone with { IsRetired = true });
                }
            }

            next = next with { Apps = apps };
        }

        Volatile.Write(ref _current, next);
        return true;
    }

    /// <summary>The catalog of this launcher again (tests).</summary>
    internal static void ResetForTests() => Volatile.Write(ref _current, null);

    private static bool SameEntries(StoreCatalog a, StoreCatalog b) =>
        a.Entries.Count == b.Entries.Count && a.Entries.All(entry => b.Entries.TryGetValue(entry.Key, out var other) && other == entry.Value);

    /// <summary>A logo that comes with the launcher is an asset: only another one is fetched (<see cref="ThixApp.LogoSha256"/>).</summary>
    private static ThixApp WithBundledLogo(ThixApp app) =>
        app.LogoSha256 is { } logo && File.Value.Apps.Any(each => each.Id == app.Id && each.LogoSha256 == logo) ? app with { LogoSha256 = null } : app;

    private static StoreCatalog ReadFile()
    {
        using var stream = typeof(AppCatalog).Assembly.GetManifestResourceStream("catalog.json") ?? throw new InvalidOperationException("catalog.json is not embedded.");
        using var reader = new StreamReader(stream);
        return CatalogFile.Read(reader.ReadToEnd(), out var problems) ?? throw new InvalidOperationException($"catalog.json cannot be read: {string.Join(", ", problems)}");
    }
}
