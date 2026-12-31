using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Core.Business;

/// <summary>
/// Reads docs/catalog.json, the one source of the apps (docs/CATALOG.md): the copy the launcher carries and the live one from GitHub
/// (<see cref="LiveCatalog"/>) alike. The file decides which programs the launcher installs, starts and removes, so every field is checked:
/// repositories only of the owner, addresses only where that repository publishes, names of programs, bundles and uninstall entries only
/// plain ones, none the launcher keeps for itself and none twice. An entry that breaks a rule is left out alone (a log line names the id
/// and the field); unknown fields are ignored, so a newer file still reads. JSON only through <see cref="JsonDocument"/> (no reflection:
/// the program is trimmed).
/// </summary>
internal static partial class CatalogFile
{
    /// <summary>The shape of the file this launcher understands; a file with another number is not taken at all.</summary>
    public const int Format = 1;

    /// <summary>The owner of every repository the launcher installs from.</summary>
    public const string Owner = "Real-TTX";

    private const int MaxApps = 300;

    /// <summary>
    /// The catalog, or null when the text is none (broken JSON, another format, no app that can be read).
    /// <paramref name="problems"/> names what was left out.
    /// </summary>
    public static StoreCatalog? Read(string json, out IReadOnlyList<string> problems)
    {
        var found = new List<string>();
        problems = found;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number ||
                !format.TryGetInt32(out var number) || number != Format || StoreApi.ParseTime(Text(root, "updatedAt")) is not { } updatedAt)
            {
                found.Add("format");
                return null;
            }

            var categories = Objects(root, "categories").Select(Category).OfType<StoreCategory>().DistinctBy(category => category.Id).ToList();
            var apps = new List<ThixApp>();
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in Objects(root, "apps").Take(MaxApps))
            {
                var app = App(entry, categories, out var problem);
                if (app is not null)
                {
                    problem = PersonalAppRules.IsReserved(app) ? "reserved" : PersonalAppRules.CollisionWith(app, apps) is { } field ? $"{field} twice" : null;
                }

                if (app is null || problem is not null)
                {
                    found.Add($"{Text(entry, "id") ?? "?"}: {problem}");
                    continue;
                }

                apps.Add(app);
                entries[app.Id] = Canonical(entry);
            }

            if (apps.Count == 0)
            {
                found.Add("apps");
                return null;
            }

            var ids = apps.Select(app => app.Id).ToHashSet(StringComparer.Ordinal);
            return new StoreCatalog(updatedAt, apps, categories,
                Objects(root, "collections").Select(entry => Collection(entry, ids)).OfType<StoreCollection>().DistinctBy(collection => collection.Id).ToList(),
                Objects(root, "spotlights").Select(Spotlight).OfType<StoreSpotlight>()
                    .Where(spotlight => ids.Contains(spotlight.AppId)).DistinctBy(spotlight => spotlight.AppId).ToList(),
                Objects(root, "searches").Select(Words).OfType<LocalText>().ToList())
            {
                Entries = entries,
            };
        }
        catch (JsonException exception)
        {
            found.Add(exception.Message);
            return null;
        }
    }

    /// <summary>The entry without its formatting: two with the same text are the same app.</summary>
    private static string Canonical(JsonElement entry)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            entry.WriteTo(writer);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The manifest of the release channel: version and the package of every platform.</summary>
    public static string ManifestUrl(string repository, string fileName) => $"https://github.com/{repository}/releases/download/release-channel/{fileName}";

    /// <summary>One app, or null with the field that breaks a rule.</summary>
    private static ThixApp? App(JsonElement entry, List<StoreCategory> categories, out string? problem)
    {
        var fields = new Fields();
        var windows = Part(entry, "windows");
        var mac = Part(entry, "mac");
        var linux = Part(entry, "linux");
        var repository = fields.Take(entry, "repository", RepositoryPattern());
        var manifest = (Text(entry, "manifest") ?? "").Split('/')[^1];
        if (!ManifestPattern().IsMatch(manifest) || ManifestUrl(repository, manifest) != Text(entry, "manifest"))
        {
            fields.Fail("manifest");
        }

        var upgradeCode = fields.Optional(windows, "msiUpgradeCode", GuidPattern());
        var cloudApp = fields.Optional(entry, "cloudApp", ShortNamePattern());
        var category = Text(entry, "category");
        var screenshots = Pictures(entry, repository, out var folder);
        var app = new ThixApp
        {
            Id = fields.Take(entry, "id", IdPattern()),
            ShortName = fields.Take(entry, "shortName", ShortNamePattern()),
            Name = fields.Take(entry, "name", NamePattern()),
            Tagline = fields.Take(entry, "tagline", LinePattern()),
            Description = fields.Take(entry, "description", DescriptionPattern()),
            Icon = fields.Optional(entry, "symbol", IconPattern()) ?? "apps",
            Repository = repository,
            Feed = FeedKind.ChannelManifest,
            ManifestFileName = manifest,
            WindowsExecutable = fields.Take(windows, "executable", ExecutablePattern()),
            WindowsUninstallKey = fields.Take(windows, "uninstallKey", PlainPattern()),
            WindowsMsiUpgradeCode = Guid.TryParse(upgradeCode, out var code) ? code : null,
            WindowsQuietInstallArguments = fields.Optional(windows, "quietArguments", PersonalAppRules.QuietArgumentsPattern()),
            MacBundleName = fields.Take(mac, "bundle", BundlePattern()),
            MacBundleId = fields.Take(mac, "bundleId", BundleIdPattern()),
            LinuxExecutable = fields.Optional(linux, "executable", PlainPattern()),
            IsLeftAloneWhileRunning = IsTrue(entry, "leaveAloneWhileRunning"),
            WorksInTray = IsTrue(entry, "worksInTray"),
            TrayArgument = fields.Optional(entry, "trayArgument", TrayArgumentPattern()) ?? "--tray",
            CloudApp = cloudApp,
            Features = Features(entry, cloudApp is not null),
            ScreenshotFolder = folder,
            Screenshots = screenshots,
            // an app of a category this catalog does not describe still installs: it stands under "Alle Apps" only
            Category = categories.Any(each => each.Id == category) ? category : null,
            Relevance = Text(entry, "relevance") switch
            {
                "top" => AppRelevance.Top,
                "special" => AppRelevance.Special,
                _ => AppRelevance.Normal,
            },
            Keywords = Strings(entry, "keywords").Where(word => word.Length is > 0 and <= 60).Take(60).ToList(),
            Accent = Accent(entry),
            Added = DateOnly.TryParseExact(Text(entry, "added"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var added) ? added : null,
            IsRetired = IsTrue(entry, "retired"),
            LogoSha256 = Text(entry, "iconSha256") is { } hash && StoreApi.IsSha256(hash) ? hash : null,
        };
        problem = fields.Failed;
        return problem is null ? app : null;
    }

    /// <summary>The features this launcher has words for ("cloud" goes with the cloud app).</summary>
    private static List<AppFeature> Features(JsonElement entry, bool hasCloud)
    {
        var names = Objects(entry, "features").Select(feature => Text(feature, "id")).ToHashSet();
        return AppFeatures.All.Where(feature => feature == AppFeature.Cloud ? hasCloud : names.Contains(AppFeatures.Key(feature))).ToList();
    }

    /// <summary>The pictures: files of one folder on the main branch of the app's own repository; others are left out.</summary>
    private static List<AppScreenshot> Pictures(JsonElement entry, string repository, out string folder)
    {
        var start = $"https://raw.githubusercontent.com/{repository}/{StoreService.ImagesBranch}/";
        var pictures = new List<AppScreenshot>();
        string? common = null;
        foreach (var picture in Objects(entry, "screenshots"))
        {
            var url = Text(picture, "url") ?? "";
            var slash = url.LastIndexOf('/');
            if (!url.StartsWith(start, StringComparison.Ordinal) || slash <= start.Length)
            {
                continue;
            }

            var path = url[start.Length..slash];
            var file = url[(slash + 1)..];
            common ??= path;
            if (path == common && FolderPattern().IsMatch(path) && StoreService.IsSafePictureName(file))
            {
                pictures.Add(new AppScreenshot(file, Text(picture, "caption") ?? ""));
            }
        }

        folder = pictures.Count > 0 ? common! : StoreService.ImagesFolder;
        return pictures;
    }

    private static StoreCategory? Category(JsonElement entry) =>
        Text(entry, "id") is { } id && IdPattern().IsMatch(id) && Words(entry, "name") is { } name
            ? new StoreCategory(id, name, Words(entry, "text") ?? new LocalText("", ""), Text(entry, "icon") ?? "apps")
            : null;

    private static StoreCollection? Collection(JsonElement entry, HashSet<string> ids)
    {
        var apps = Strings(entry, "apps").Where(ids.Contains).Distinct(StringComparer.Ordinal).ToList();
        return Text(entry, "id") is { } id && IdPattern().IsMatch(id) && Words(entry, "name") is { } name && Accent(entry) is { } accent && apps.Count > 1
            ? new StoreCollection(id, name, Words(entry, "text") ?? new LocalText("", ""), Text(entry, "icon") ?? "apps", accent, apps)
            : null;
    }

    private static StoreSpotlight? Spotlight(JsonElement entry) =>
        Text(entry, "app") is { } app && Words(entry, "title") is { } title ? new StoreSpotlight(app, title, Words(entry, "text") ?? new LocalText("", "")) : null;

    private static string? Accent(JsonElement entry) => Text(entry, "accent") is { } accent && AccentPattern().IsMatch(accent) ? accent : null;

    private static LocalText? Words(JsonElement entry, string name) => Words(Part(entry, name));

    private static LocalText? Words(JsonElement value) =>
        Text(value, "de") is { Length: > 0 and <= 400 } german
            ? new LocalText(german, Text(value, "en") is { Length: > 0 and <= 400 } english ? english : german)
            : null;

    private static JsonElement Part(JsonElement entry, string name) =>
        entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : default;

    private static string? Text(JsonElement entry, string name) =>
        entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : null;

    private static bool IsTrue(JsonElement entry, string name) => entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static IEnumerable<JsonElement> Elements(JsonElement entry, string name, JsonValueKind kind) =>
        entry.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Where(element => element.ValueKind == kind) : [];

    private static IEnumerable<JsonElement> Objects(JsonElement entry, string name) => Elements(entry, name, JsonValueKind.Object);

    private static IEnumerable<string> Strings(JsonElement entry, string name) =>
        Elements(entry, name, JsonValueKind.String).Select(element => element.GetString()!.Trim());

    /// <summary>The checked fields of an entry; the first one that breaks its rule is the problem of the entry.</summary>
    private sealed class Fields
    {
        public string? Failed { get; private set; }

        public void Fail(string name) => Failed ??= name;

        /// <summary>A required field.</summary>
        public string Take(JsonElement entry, string name, Regex pattern)
        {
            if (Text(entry, name) is { } value && pattern.IsMatch(value))
            {
                return value;
            }

            Fail(name);
            return "";
        }

        /// <summary>A field that may be missing (or null), but not wrong.</summary>
        public string? Optional(JsonElement entry, string name, Regex pattern) =>
            entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
                ? Take(entry, name, pattern)
                : null;
    }

    [GeneratedRegex("^[a-z0-9]{2,32}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[a-z]{1,30}$", RegexOptions.CultureInvariant)]
    private static partial Regex ShortNamePattern();

    [GeneratedRegex(@"^[^\p{Cc}]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^[^\p{Cc}]{1,200}$", RegexOptions.CultureInvariant)]
    private static partial Regex LinePattern();

    [GeneratedRegex(@"^[^\p{Cc}]{1,6000}$", RegexOptions.CultureInvariant)]
    private static partial Regex DescriptionPattern();

    [GeneratedRegex("^[a-z0-9-]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex IconPattern();

    [GeneratedRegex("^#[0-9a-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex AccentPattern();

    [GeneratedRegex("^" + Owner + "/[A-Za-z0-9_-][A-Za-z0-9._-]{0,80}$", RegexOptions.CultureInvariant)]
    private static partial Regex RepositoryPattern();

    [GeneratedRegex("^[a-z0-9-]{1,60}\\.json$", RegexOptions.CultureInvariant)]
    private static partial Regex ManifestPattern();

    [GeneratedRegex("^[A-Za-z0-9]{2,60}\\.exe$", RegexOptions.CultureInvariant)]
    private static partial Regex ExecutablePattern();

    [GeneratedRegex("^[A-Za-z0-9]{2,60}$", RegexOptions.CultureInvariant)]
    private static partial Regex PlainPattern();

    [GeneratedRegex("^[A-Za-z0-9]{2,60}\\.app$", RegexOptions.CultureInvariant)]
    private static partial Regex BundlePattern();

    [GeneratedRegex(@"^(info\.schmoldt|de\.thixapps)(\.[a-z0-9]{2,40}){1,2}$", RegexOptions.CultureInvariant)]
    private static partial Regex BundleIdPattern();

    [GeneratedRegex("^--[a-z]{2,20}$", RegexOptions.CultureInvariant)]
    private static partial Regex TrayArgumentPattern();

    [GeneratedRegex("^[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}$", RegexOptions.CultureInvariant)]
    private static partial Regex GuidPattern();

    [GeneratedRegex("^[A-Za-z0-9_-]+(/[A-Za-z0-9_-]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex FolderPattern();
}
