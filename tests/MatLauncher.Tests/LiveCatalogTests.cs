using System.Net;
using System.Text.Json.Nodes;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;

namespace MatLauncher.Tests;

/// <summary>
/// The catalog on GitHub while the launcher runs (<see cref="LiveCatalog"/>): a new app comes into the store without a new launcher – and
/// nothing that goes wrong on the way takes the apps the launcher has.
/// </summary>
public sealed class LiveCatalogTests
{
    /// <summary>The launcher's own catalog, an hour newer, with ThixNeu – an app no launcher was built with.</summary>
    internal static JsonObject WithNewApp()
    {
        var file = JsonNode.Parse(File.ReadAllText(Path.Combine(Repository.Root, "docs", "catalog.json")))!.AsObject();
        file["updatedAt"] = AppCatalog.Bundled.UpdatedAt.AddHours(1).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ");
        var app = file["apps"]!.AsArray().Single(entry => (string?)entry!["id"] == "thixfred")!.DeepClone();
        app["id"] = "thixneu";
        app["shortName"] = "neu";
        app["name"] = "ThixNeu";
        app["tagline"] = "Die App, die es beim Bauen noch nicht gab";
        app["keywords"] = new JsonArray("Neuheit");
        app["repository"] = "Real-TTX/ThixNeu";
        app["manifest"] = "https://github.com/Real-TTX/ThixNeu/releases/download/release-channel/thixneu-update.json";
        app["cloudApp"] = "neu"; // MatCloud knows it already, this launcher's copy of the contract does not
        app["windows"] = new JsonObject { ["executable"] = "ThixNeu.exe", ["uninstallKey"] = "ThixNeu", ["quietArguments"] = "--update" };
        app["mac"] = new JsonObject { ["bundle"] = "ThixNeu.app", ["bundleId"] = "info.schmoldt.thixneu" };
        app["iconSha256"] = PersonalAppRules.Sha256Of(Logo);
        file["apps"]!.AsArray().Add(app);
        return file;
    }

    internal static readonly byte[] Logo = SamplePicture.Logo("neu", 96);

    /// <summary>Publishes the catalog with ThixNeu, its first release and its logo on the GitHub in memory.</summary>
    internal static void Publish(TestData data, JsonObject? file = null)
    {
        var json = (file ?? WithNewApp()).ToJsonString();
        data.GitHub.Catalog = json;
        data.GitHub.Logos["thixneu"] = Logo;
        data.GitHub.Apps = CatalogFile.Read(json, out _)!.Apps;
        data.GitHub.Versions[("thixneu", AppVersion.Release)] = "0.1.3-20261220";
    }

    [Fact]
    public async Task A_new_app_comes_into_the_store_installs_starts_and_goes_without_a_new_launcher()
    {
        using var data = new TestData();
        await AppService.RefreshAsync();
        await CloudService.ConnectAsync(SampleCloud.Address, SampleCloud.UserName, SampleCloud.Password, "ANNA-PC");
        Assert.Null(AppService.Find("thixneu"));
        StoreFront.MarkSeen();
        var clip = AppCatalog.Find("thixclip");
        var listChanges = 0;
        AppService.AppsChanged += Count;
        try
        {
            Publish(data);
            await LiveCatalog.RefreshAsync();
            Assert.Equal(1, listChanges);
        }
        finally
        {
            AppService.AppsChanged -= Count;
        }

        // it is there, and every other app is the very same one (no page builds its card again)
        var app = AppService.Apps.Single(app => app.Id == "thixneu");
        Assert.Same(clip, AppCatalog.Find("thixclip"));
        Assert.Equal(AppCatalog.Bundled.Apps, AppCatalog.Apps.Where(app => app.Id != "thixneu"));
        Assert.Equal(1, StoreFront.UnseenCount());
        Assert.Equal("ThixNeu", AppService.Query(new AppQuery("neuheit"))[0].App.Name);
        StoreFront.MarkSeen();
        Assert.Equal(0, StoreFront.UnseenCount());

        // its logo is fetched, checked and kept
        var logo = await StoreService.LogoAsync(app);
        Assert.Equal(Logo, await File.ReadAllBytesAsync(logo!));
        Assert.Null(await StoreService.LogoAsync(clip!));

        // it installs, starts and is removed like every app; its cloud id is too new for this launcher: it signs in by itself
        await AppService.RefreshAsync();
        Assert.Equal("0.1.3-20261220", AppService.Get("thixneu").Latest?.Version.Text);
        Assert.Null(await AppService.InstallAsync("thixneu"));
        Assert.True(AppService.Get("thixneu").IsInstalled);
        await AppService.LaunchAsync("thixneu");
        Assert.Equal(["thixneu"], data.System.Launched);
        await AppService.UninstallAsync("thixneu");
        Assert.False(AppService.Get("thixneu").IsInstalled);

        void Count(object? sender, EventArgs e) => listChanges++;
    }

    [Fact]
    public async Task The_next_start_has_the_catalog_also_without_a_connection()
    {
        using var data = new TestData();
        Publish(data);
        await LiveCatalog.RefreshAsync();
        Assert.NotNull(AppCatalog.Find("thixneu"));

        LiveCatalog.ResetForTests(); // the launcher starts again
        data.GitHub.FailWith = HttpStatusCode.ServiceUnavailable;
        Assert.Null(AppCatalog.Find("thixneu"));
        await LiveCatalog.LoadCacheAsync();
        Assert.NotNull(AppCatalog.Find("thixneu"));
        await LiveCatalog.RefreshAsync();
        Assert.NotNull(AppCatalog.Find("thixneu"));
        Assert.Null(LiveCatalog.LastChecked);

        // a broken copy counts as none
        LiveCatalog.ResetForTests();
        await File.WriteAllTextAsync(Path.Combine(data.Folder, LiveCatalog.FileName), "{ half a fi");
        await LiveCatalog.LoadCacheAsync();
        Assert.Same(AppCatalog.Bundled, AppCatalog.Current);
    }

    [Fact]
    public async Task GitHub_is_asked_with_the_tag_and_not_more_often_than_it_has_something_new()
    {
        using var data = new TestData();
        Publish(data);
        await LiveCatalog.RefreshAsync();
        await LiveCatalog.RefreshAsync();
        Assert.Single(data.GitHub.Requests, url => url == LiveCatalog.Url);

        var start = DateTimeOffset.UtcNow;
        try
        {
            AppClock.Pin(start.AddMinutes(6));
            var catalog = AppCatalog.Current;
            await LiveCatalog.RefreshAsync();
            Assert.Equal(2, data.GitHub.Requests.Count(url => url == LiveCatalog.Url));
            Assert.Equal(1, data.GitHub.NotModifiedAnswers);
            Assert.Same(catalog, AppCatalog.Current);
        }
        finally
        {
            AppClock.Pin(null);
        }
    }

    [Theory]
    [InlineData("<html>maintenance</html>")]
    [InlineData("{\"format\":2,\"updatedAt\":\"2030-01-01T00:00:00Z\",\"apps\":[]}")]
    [InlineData("")]
    public async Task An_answer_that_is_no_catalog_changes_nothing_and_is_not_kept(string answer)
    {
        using var data = new TestData();
        data.GitHub.Catalog = answer;
        await LiveCatalog.RefreshAsync();
        Assert.Same(AppCatalog.Bundled, AppCatalog.Current);
        Assert.False(File.Exists(Path.Combine(data.Folder, LiveCatalog.FileName)));

        // it is asked again at once when the right one is there
        Publish(data);
        await LiveCatalog.RefreshAsync();
        Assert.NotNull(AppCatalog.Find("thixneu"));
    }

    [Fact]
    public async Task An_older_catalog_never_replaces_the_newer_copy_of_the_launcher()
    {
        using var data = new TestData();
        var file = WithNewApp();
        file["updatedAt"] = AppCatalog.Bundled.UpdatedAt.AddMinutes(-1).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ");
        Publish(data, file);
        await LiveCatalog.RefreshAsync();
        Assert.Same(AppCatalog.Bundled, AppCatalog.Current);
    }

    [Fact]
    public async Task An_app_taken_from_the_catalog_is_not_offered_but_an_installed_one_stays_and_can_be_removed()
    {
        using var data = new TestData();
        data.System.Add(AppCatalog.Find("thixclip")!, "0.1.9-20261110");
        await AppService.RefreshAsync();

        // ThixClip and ThixFred are gone from the file, ThixBar is marked "retired"
        var file = WithNewApp();
        var apps = file["apps"]!.AsArray();
        foreach (var id in new[] { "thixclip", "thixfred" })
        {
            apps.Remove(apps.Single(app => (string?)app!["id"] == id));
        }

        apps.Single(app => (string?)app!["id"] == "thixbar")!["retired"] = true;
        Publish(data, file);
        await LiveCatalog.RefreshAsync();

        Assert.Contains(AppService.Apps, app => app.Id == "thixclip");
        Assert.DoesNotContain(AppService.Apps, app => app.Id is "thixfred" or "thixbar");
        Assert.DoesNotContain(StoreFront.InCategory("everyday"), status => status.App.Id is "thixfred" or "thixbar");
        Assert.Contains("wird auf diesem System gerade nicht angeboten", (await Assert.ThrowsAsync<BusinessException>(() => AppService.InstallAsync("thixfred"))).Message);

        await AppService.UninstallAsync("thixclip");
        Assert.DoesNotContain(AppService.Apps, app => app.Id == "thixclip");

        // back in the catalog: offered again
        file = WithNewApp();
        file["updatedAt"] = AppCatalog.Bundled.UpdatedAt.AddHours(2).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ");
        Publish(data, file);
        LiveCatalog.AskAgainForTests();
        await LiveCatalog.RefreshAsync();
        Assert.Contains(AppService.Apps, app => app.Id == "thixfred");
    }

    [Fact]
    public async Task A_logo_that_is_not_the_one_the_catalog_names_is_not_shown()
    {
        using var data = new TestData();
        Publish(data);
        data.GitHub.Logos["thixneu"] = SamplePicture.Logo("other", 96);
        await LiveCatalog.RefreshAsync();
        Assert.Null(await StoreService.LogoAsync(AppCatalog.Find("thixneu")!));
        data.GitHub.Logos["thixneu"] = Logo;
        Assert.NotNull(await StoreService.LogoAsync(AppCatalog.Find("thixneu")!));
    }

    [Fact]
    public async Task A_personal_app_gives_way_to_a_new_app_of_the_store_with_the_same_name()
    {
        using var data = new TestData();
        await CloudService.ConnectAsync(SampleCloud.Address, SampleCloud.UserName, SampleCloud.Password, "ANNA-PC");
        await CatalogService.RefreshAsync(manual: true);
        Assert.Contains(AppService.Apps, app => app is { Id: "thixlab", IsPersonal: true });

        var file = WithNewApp();
        file["apps"]!.AsArray().Single(app => (string?)app!["id"] == "thixneu")!["id"] = "thixlab";
        Publish(data, file);
        await LiveCatalog.RefreshAsync();
        Assert.Contains(AppService.Apps, app => app is { Id: "thixlab", IsPersonal: false, Name: "ThixNeu" });
        Assert.DoesNotContain(AppService.Apps, app => app is { Id: "thixlab", IsPersonal: true });
    }
}
