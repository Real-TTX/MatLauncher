using MatLauncher.Core.Business;
using MatLauncher.Core.Models;

namespace MatLauncher.Tests;

/// <summary>The search of the store (<see cref="StoreSearch"/>): what people type finds the app they mean first. And the sections of the store (<see cref="StoreFront"/>).</summary>
public sealed class StoreSearchTests
{
    private static readonly List<AppStatus> All = AppCatalog.Bundled.Apps.Select(app => new AppStatus(app, null, null, AppState.NotInstalled)).ToList();

    private static StoreSearchResult Find(string search) => StoreSearch.Find(search, All);

    [Theory]
    [InlineData("ThixClip", "thixclip")]
    [InlineData("clip", "thixclip")]
    [InlineData("calc", "thixcalc")]
    [InlineData("note", "matnote")]
    [InlineData("excel", "thixcalc")] // the program it replaces
    [InlineData("PowerPoint", "thixshow")]
    [InlineData("teamviewer", "matdesk")]
    [InlineData("pdf unterschreiben", "thixpdf")] // the task
    [InlineData("unterschreiben pdf", "thixpdf")]
    [InlineData("brief schreiben", "thixwrite")]
    [InlineData("festplatte voll", "thixspace")]
    [InlineData("gelöschte Dateien", "thixrescue")]
    [InlineData("sign a pdf", "thixpdf")] // English
    [InlineData("invoice", "matbill")]
    [InlineData(".docx", "thixwrite")] // a file type
    [InlineData("Rechnungen", "matbill")] // with another ending
    [InlineData("präsentation", "thixshow")]
    [InlineData("praesentation", "thixshow")] // umlauts however they are typed
    [InlineData("prasentation", "thixshow")]
    [InlineData("e-mail", "thixmail")]
    [InlineData("email", "thixmail")]
    [InlineData("to-do", "matdo")]
    [InlineData("kal", "thixcalendar")] // typed so far
    [InlineData("eine App für Rechnungen", "matbill")] // small words do not count
    public void The_app_that_is_meant_comes_first(string search, string expected)
    {
        var result = Find(search);
        Assert.Equal(expected, result.Hits[0].Status.App.Id);
        Assert.True(result.Hits[0].IsStrong);
        Assert.Null(result.Meant);
        Assert.False(result.IsPartial);
    }

    [Theory]
    [InlineData("Exel", "thixcalc", "Excel")]
    [InlineData("Kalendr", "thixcalendar", "Kalender")]
    [InlineData("Screenshoot", "thixshot", "Screenshot")]
    [InlineData("Dokcer", "thixdock", "Docker")] // two letters swapped
    public void A_word_with_a_slip_finds_the_word_that_is_meant(string search, string expected, string meant)
    {
        var result = Find(search);
        Assert.Equal(expected, result.Hits[0].Status.App.Id);
        Assert.Equal(meant, result.Meant);
    }

    [Fact]
    public void The_result_says_why_an_app_fits_when_its_name_and_line_do_not()
    {
        Assert.Equal("Passt zu „Excel“", Find("excel").Hits[0].Reason);
        Assert.Null(Find("clip").Hits[0].Reason);
        Assert.Null(Find("zwischenablage").Hits[0].Reason); // its line says it

        // an app that only mentions the word is found too, but marked as such, with the place in its description
        var tastatur = Find("tastatur");
        Assert.Equal("thixglide", tastatur.Hits[0].Status.App.Id);
        var desk = tastatur.Hits.Single(hit => hit.Status.App.Id == "matdesk");
        Assert.False(desk.IsStrong);
        Assert.Contains("Tastatur", desk.Reason);
    }

    [Fact]
    public void Nothing_fits_everything_fits_a_part_or_nothing_is_typed()
    {
        Assert.Empty(Find("Kaffeemaschine").Hits);
        Assert.Empty(Find("").Hits);
        Assert.Empty(Find("  – ! ").Hits);
        var partial = Find("Excel Datenrettung");
        Assert.True(partial.IsPartial);
        Assert.Equal(["thixcalc", "thixrescue"], partial.Hits.Where(hit => hit.IsStrong).Select(hit => hit.Status.App.Id).Order());
        Assert.NotEmpty(Find(new string('x', 5000) + " Excel").Hits);
    }

    [Fact]
    public void The_words_found_are_marked_in_the_text()
    {
        var pieces = StoreSearch.Mark("PDFs ansehen, ausfüllen und unterschreiben", Find("pdf unterschreiben").Terms);
        Assert.Equal(["PDFs", "unterschreiben"], pieces.Where(piece => piece.IsMatch).Select(piece => piece.Text));
        Assert.Equal("PDFs ansehen, ausfüllen und unterschreiben", string.Concat(pieces.Select(piece => piece.Text)));
    }

    [Fact]
    public async Task The_store_puts_the_important_apps_first_and_the_special_ones_in_a_section_of_their_own()
    {
        using var data = new TestData();
        await AppService.RefreshAsync();

        foreach (var category in StoreFront.Categories())
        {
            var relevance = StoreFront.InCategory(category.Id).Select(status => status.App.Relevance).ToList();
            Assert.Equal(relevance.OrderDescending(), relevance);
        }

        Assert.Equal(AppService.Apps.Count, StoreFront.Categories().Sum(category => StoreFront.InCategory(category.Id).Count)); // every app in exactly one
        Assert.All(StoreFront.Special(), status => Assert.Equal(AppRelevance.Special, status.App.Relevance));
        var newest = StoreFront.Newest();
        Assert.Equal(newest.Select(status => status.App.Added).OrderDescending(), newest.Select(status => status.App.Added));

        // an app the store hides is in none of them
        data.Store.PublicHidden.Add("thixclip");
        await CatalogService.RefreshAsync(manual: true);
        Assert.DoesNotContain(StoreFront.InCategory("everyday"), status => status.App.Id == "thixclip");
        Assert.DoesNotContain(StoreFront.Spotlights(), spotlight => spotlight.Status.App.Id == "thixclip");
        Assert.DoesNotContain(StoreFront.Collections().SelectMany(StoreFront.InCollection), status => status.App.Id == "thixclip");
    }

    [Fact]
    public async Task What_goes_well_with_an_app_comes_from_its_collections_and_its_category()
    {
        using var data = new TestData();
        await AppService.RefreshAsync();
        var related = StoreFront.Related(AppCatalog.Find("thixwrite")!);
        Assert.Equal(4, related.Count);
        Assert.All(related, status => Assert.Equal("office", status.App.Category));
        Assert.DoesNotContain(related, status => status.App.Id == "thixwrite");
    }
}
