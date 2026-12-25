using System.Security.Cryptography;
using System.Text.Json.Nodes;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Tests;

/// <summary>
/// docs/catalog.json, the one source of the apps: complete (what tools/catalog.mjs fills in is filled in), readable without anything left
/// out, with everything the website reads – and the reader (<see cref="CatalogFile"/>) that takes nothing wrong from it. No test names the
/// apps: a new one is an entry in the file and nothing here.
/// </summary>
public sealed class CatalogFileTests
{
    private static string FilePath => Path.Combine(Repository.Root, "docs", "catalog.json");

    private static JsonObject File() => JsonNode.Parse(System.IO.File.ReadAllText(FilePath))!.AsObject();

    [Fact]
    public void The_file_reads_without_anything_left_out_and_is_the_copy_the_launcher_carries()
    {
        var catalog = CatalogFile.Read(System.IO.File.ReadAllText(FilePath), out var problems);
        Assert.Empty(problems);
        Assert.Equal(File()["apps"]!.AsArray().Count, catalog!.Apps.Count);
        Assert.Equal(catalog.UpdatedAt, AppCatalog.Bundled.UpdatedAt);
        Assert.Equal(catalog.Apps.Select(app => app.Id), AppCatalog.Apps.Select(app => app.Id));
        Assert.All(AppCatalog.Apps, app => Assert.Null(app.LogoSha256)); // their logos are assets
    }

    [Fact]
    public void What_the_tool_fills_in_is_filled_in()
    {
        const string again = ": run node tools/catalog.mjs";
        var file = File();
        Assert.Equal("https://github.com/Real-TTX/MatLauncher/releases/download/release-channel/matlauncher-update.json", (string?)file["launcher"]!["manifest"]);
        foreach (var entry in file["apps"]!.AsArray())
        {
            var id = (string)entry!["id"]!;
            var logo = Path.Combine(Repository.Root, StoreService.LogoFolder, id + ".png");
            Assert.True(System.IO.File.Exists(logo), $"{id} has no logo {StoreService.LogoFolder}/{id}.png");
            Assert.True(Convert.ToHexStringLower(SHA256.HashData(System.IO.File.ReadAllBytes(logo))) == (string?)entry["iconSha256"], id + again);
            Assert.True(StoreService.LogoUrl(id) == (string?)entry["icon"], id + again);
            Assert.True($"https://github.com/{entry["repository"]}" == (string?)entry["project"], id + again);
            Assert.True(entry["cloudApp"] is not null == (bool)entry["cloud"]!, id + again);

            var app = AppCatalog.Find(id)!;
            var features = entry["features"]!.AsArray();
            Assert.Equal(app.Features.Select(AppFeatures.Key), features.Select(feature => (string?)feature!["id"]));
            Assert.Equal(app.Features.Select(AppFeatures.Name), features.Select(feature => (string?)feature!["name"]));
            Assert.Equal(app.Features.Select(feature => AppFeatures.Description(feature, german: true)), features.Select(feature => (string?)feature!["description"]));
            Assert.Equal(app.Screenshots.Count, entry["screenshots"]!.AsArray().Count);
            foreach (var (picture, shown) in entry["screenshots"]!.AsArray().Zip(app.Screenshots))
            {
                Assert.Equal(StoreService.PictureUrl(app, shown.File), (string?)picture!["url"]);
                var dark = StoreService.DarkFileOf(shown.File);
                // no "dark" where the app's repository has only the light picture (the tool asks GitHub, the launcher tries by itself)
                Assert.True(picture["dark"] is null || (dark != shown.File && StoreService.PictureUrl(app, dark) == (string?)picture["dark"]), id + again);
            }
        }
    }

    [Fact]
    public void Every_app_has_its_place_in_the_store_and_a_short_name_of_its_own()
    {
        var catalog = AppCatalog.Current;
        var sprite = System.IO.File.ReadAllText(Path.Combine(Repository.Root, "src", "MatLauncher", "MatDesktop", "Themes", "MatIcons.axaml"));
        Assert.All(catalog.Apps, app =>
        {
            Assert.True(app.Category is not null, $"{app.Id} has no category");
            Assert.True(app.Keywords.Count > 0, $"{app.Id} has no keywords");
            Assert.True(app.Accent is not null, $"{app.Id} has no accent");
            Assert.True(app.Added is not null, $"{app.Id} has no day it was added");
            Assert.Matches("^[a-z]+$", app.ShortName);
            Assert.Contains($"x:Key=\"MatIcon.{app.Icon}\"", sprite);
        });
        Assert.Equal(catalog.Apps.Count, catalog.Apps.Select(app => app.ShortName).Distinct().Count());

        // every category has an app for everybody, every collection and spotlight has all its apps
        Assert.All(catalog.Categories, category => Assert.Contains(catalog.Apps, app => app.Category == category.Id && app.Relevance > AppRelevance.Special));
        Assert.All(catalog.Categories.Select(category => category.Icon).Concat(catalog.Collections.Select(collection => collection.Icon)), icon => Assert.Contains($"x:Key=\"MatIcon.{icon}\"", sprite));
        var file = File();
        Assert.Equal(file["collections"]!.AsArray().Sum(collection => collection!["apps"]!.AsArray().Count), catalog.Collections.Sum(collection => collection.AppIds.Count));
        Assert.Equal(file["spotlights"]!.AsArray().Count, catalog.Spotlights.Count);
        Assert.All(catalog.Spotlights, spotlight => Assert.NotEqual(AppRelevance.Special, catalog.Apps.Single(app => app.Id == spotlight.AppId).Relevance));

        // every text in both languages, and every suggested search finds something in both
        LocalText[] texts = [.. catalog.Categories.SelectMany(category => new[] { category.Name, category.Text }), .. catalog.Collections.SelectMany(collection => new[] { collection.Name, collection.Text }),
            .. catalog.Spotlights.SelectMany(spotlight => new[] { spotlight.Title, spotlight.Text })];
        Assert.All(texts, text => Assert.True(text.De.Length > 0 && text.En.Length > 0));
        var all = catalog.Apps.Select(app => new AppStatus(app, null, null, AppState.NotInstalled)).ToList();
        Assert.All(catalog.Searches.SelectMany(search => new[] { search.De, search.En }), search => Assert.True(StoreSearch.Find(search, all) is { Meant: null, IsPartial: false, Hits.Count: > 0 }, search));
    }

    [Fact]
    public void White_reads_on_the_colour_of_every_app_and_collection()
    {
        foreach (var accent in AppCatalog.Apps.Select(app => app.Accent!).Concat(AppCatalog.Current.Collections.Select(collection => collection.Accent)))
        {
            Assert.True(1.05 / (Luminance(accent) + 0.05) >= 4.5, $"white on {accent}");
        }

        static double Luminance(string hex)
        {
            var channels = new[] { 1, 3, 5 }.Select(at => Convert.ToInt32(hex.Substring(at, 2), 16) / 255d).Select(value => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4)).ToArray();
            return 0.2126 * channels[0] + 0.7152 * channels[1] + 0.0722 * channels[2];
        }
    }

    [Fact]
    public async Task Personal_apps_never_reach_the_catalog_also_when_the_cache_holds_some()
    {
        using var data = new TestData();
        await CloudService.ConnectAsync(SampleCloud.Address, SampleCloud.UserName, SampleCloud.Password, "ANNA-PC");
        await CatalogService.RefreshAsync(manual: true);
        Assert.NotEmpty(CatalogService.KnownApps);
        Assert.DoesNotContain(AppCatalog.Apps, app => app.IsPersonal);
        Assert.DoesNotContain("thixlab", System.IO.File.ReadAllText(FilePath), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A field that could lead the launcher to a foreign program, or away with its own, leaves the entry out – alone.</summary>
    [Theory]
    [InlineData("repository", "\"Evil/ThixClip\"")]
    [InlineData("repository", "\"Real-TTX/../Evil\"")]
    [InlineData("manifest", "\"https://evil.example/thixclip-update.json\"")]
    [InlineData("manifest", "\"https://github.com/Real-TTX/ThixNote/releases/download/release-channel/thixclip-update.json\"")]
    [InlineData("manifest", "\"https://github.com/Real-TTX/ThixClip/releases/download/release-channel/../x/thixclip-update.json\"")]
    [InlineData("id", "\"matlauncher\"")]
    [InlineData("id", "\"../thixclip\"")]
    [InlineData("shortName", "\"launcher\"")]
    [InlineData("name", "\"\"")]
    [InlineData("name", "\"Thix\\u0007Clip\"")]
    [InlineData("windows", "null")]
    [InlineData("windows", "{\"executable\":\"..\\\\cmd.exe\",\"uninstallKey\":\"ThixClip\"}")]
    [InlineData("windows", "{\"executable\":\"MatLauncher.exe\",\"uninstallKey\":\"ThixClip\"}")]
    [InlineData("windows", "{\"executable\":\"ThixClip.exe\",\"uninstallKey\":\"Thix\\\\Clip\"}")]
    [InlineData("windows", "{\"executable\":\"ThixClip.exe\",\"uninstallKey\":\"ThixClip\",\"quietArguments\":\"--update & calc\"}")]
    [InlineData("windows", "{\"executable\":\"ThixClip.exe\",\"uninstallKey\":\"ThixClip\",\"msiUpgradeCode\":\"none\"}")]
    [InlineData("mac", "{\"bundle\":\"../ThixClip.app\",\"bundleId\":\"info.schmoldt.thixclip\"}")]
    [InlineData("mac", "{\"bundle\":\"ThixClip.app\",\"bundleId\":\"com.evil.app\"}")]
    [InlineData("windows", "{\"executable\":\"ThixFred.exe\",\"uninstallKey\":\"ThixClip\"}")] // the program of another app of the catalog
    public void A_wrong_entry_is_left_out_alone(string field, string value)
    {
        var file = File();
        var entry = file["apps"]!.AsArray().Single(app => (string?)app!["id"] == "thixclip")!;
        file["apps"]!.AsArray().Remove(entry);
        entry[field] = JsonNode.Parse(value);
        file["apps"]!.AsArray().Add(entry);

        var catalog = CatalogFile.Read(file.ToJsonString(), out var problems);
        Assert.Single(problems);
        Assert.DoesNotContain(catalog!.Apps, app => app.ShortName == "clip" || app.Name == "ThixClip" || app.Id == "thixclip");
        Assert.Equal(file["apps"]!.AsArray().Count - 1, catalog.Apps.Count);
    }

    [Fact]
    public void A_newer_file_still_reads_and_what_is_no_catalog_is_none()
    {
        var file = File();
        file["future"] = new JsonObject { ["x"] = 1 };
        var entry = file["apps"]![0]!;
        entry["future"] = "y";
        entry["category"] = "unknown"; // a category this file does not describe: the app stands under every app only
        entry["features"]!.AsArray().Add(new JsonObject { ["id"] = "telepathy" });
        entry["accent"] = "red";
        entry["added"] = "soon";
        entry["screenshots"]!.AsArray().Add(new JsonObject { ["url"] = "https://evil.example/x.png", ["caption"] = "" });
        var catalog = CatalogFile.Read(file.ToJsonString(), out var problems)!;
        Assert.Empty(problems);
        var app = catalog.Apps.Single(app => app.Id == (string?)entry["id"]);
        Assert.Equal((null, null, null), (app.Category, app.Accent, app.Added));
        Assert.Equal(AppCatalog.Find(app.Id)!.Features, app.Features);
        Assert.Equal(AppCatalog.Find(app.Id)!.Screenshots, app.Screenshots);

        file["format"] = 2;
        Assert.Null(CatalogFile.Read(file.ToJsonString(), out _));
        Assert.Null(CatalogFile.Read("", out _));
        Assert.Null(CatalogFile.Read("<html>404</html>", out _));
        Assert.Null(CatalogFile.Read("[]", out _));
        Assert.Null(CatalogFile.Read("{\"format\":1,\"updatedAt\":\"2026-12-20T00:00:00Z\",\"apps\":[]}", out _));
        Assert.Null(CatalogFile.Read("{\"format\":1,\"updatedAt\":\"2026-12-20T00:00:00Z\",\"apps\":[1,\"x\",null,{}]}", out _));
    }
}
