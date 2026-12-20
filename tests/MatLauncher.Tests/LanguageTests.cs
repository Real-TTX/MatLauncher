using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MatDesktop;
using MatLauncher.Core.Business;
using MatLauncher.Core.Infrastructure;
using MatLauncher.Core.Models;
using MatLauncher.Pages;

namespace MatLauncher.Tests;

/// <summary>
/// MatLauncher in English (MatDesign docs/LANGUAGES.md, section 6): every page, view, tab and dialog of the main window, opened with the sample apps (ThixClip with a waiting update and
/// a favourite, ThixFred installed) and, signed in, the personal apps of the sample store, shows no German text: no ä, ö, ü or ß and none of the German words of <see cref="GermanWord"/>.
/// The texts read are what a person reads or hears: the text of a text block, the content and header of a control, a watermark, a tooltip, the name for a screen reader, the title and
/// description of MatDesktop's rows and the label and hint of its fields. The catalog of the apps (names, taglines, descriptions, captions of the pictures – German, the same as on
/// thixapps.de), the personal apps of the store and the commit messages of GitHub are data and stay as they are: <see cref="IsData"/>.
/// </summary>
public sealed partial class LanguageTests : IDisposable
{
    /// <summary>Texts that are German on purpose: the name of a language in itself.</summary>
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal) { "Deutsch" };

    private readonly TestData _data;

    public LanguageTests()
    {
        // English before the test data, so what the fresh data folder makes is made in the language of the program
        App.ApplyLanguage("en");
        _data = new TestData();
    }

    public void Dispose()
    {
        App.ApplyLanguage("de");
        _data.Dispose();
    }

    [GeneratedRegex(@"[äöüÄÖÜß]|\b(?:und|oder|nicht|kein|keine|keinen|mit|ohne|für|bei|auf|von|vom|zum|zur|der|die|das|den|dem|des|ist|sind|wird|werden|alle|Alle|Installieren|Deinstallieren|Aktualisieren|Öffnen|Starten|starten|installiert|Installiert|Bibliothek|Einstellungen|Allgemein|Erweitert|Speichern|Zurück|Abbrechen|Schließen|Suchen|Suche|Ordner|Datei|Dateien|Neu|Kanal|Favorit|Favoriten|Teilen|Persönlich|Änderungen|Übersicht|Quelle|Strg|Uhr|Heute|Gestern|Anmelden|Abmelden|Trennen|Verbindungen?|Mehr|erfahren|geprüft|Nutzen|Kacheln|Liste)\b")]
    private static partial Regex GermanWord();

    [AvaloniaFact]
    public async Task Every_page_and_dialog_speak_english()
    {
        Assert.False(MatLanguage.IsGerman);
        _data.System.Add(AppCatalog.Find("thixclip")!, "0.1.9-20261110");
        _data.System.Add(AppCatalog.Find("thixfred")!, "0.1.1-20261117");
        await AppService.RefreshAsync();
        // the result of the launcher's own update check is kept as it was said (a test before this one checked in German): checked again, in English
        await UpdateService.CheckAsync();
        SettingsService.SetFavorite("thixclip", true);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var window = new MainWindow();
        window.ShowWindow();

        async Task Look(Window on, string where)
        {
            await SettleAsync(on);
            var data = DataTexts();
            foreach (var text in TextsOf(on))
            {
                seen.Add(text);
                if (!Allowed.Contains(text) && !IsData(text, data) && GermanWord().IsMatch(text))
                {
                    found.Add($"{where}: {text}");
                }
            }
        }

        async Task Pages(string signedIn)
        {
            foreach (var view in Enum.GetValues<AppsView>())
            {
                window.ShowApps();
                window.Apps.ShowView(view, remember: false);
                window.Apps.Select("thixclip");
                await Look(window, $"Library, {view}, {signedIn}");
            }

            window.Apps.ShowView(AppsView.Tiles, remember: false);
            window.ShowApps(AppFilter.Updates);
            await Look(window, $"Updates, {signedIn}");
            window.ShowStore();
            window.Store.ShowHome();
            await Look(window, $"Store, {signedIn}");
            foreach (var category in StoreFront.Categories())
            {
                window.Store.ShowCategory(category.Id);
                await Look(window, $"Store, {category.Id}, {signedIn}");
            }

            foreach (var collection in StoreFront.Collections())
            {
                window.Store.ShowCollection(collection.Id);
                await Look(window, $"Store, {collection.Id}, {signedIn}");
            }

            window.Store.ShowAll();
            window.Store.Select("matnote");
            await Look(window, $"Store, all apps, {signedIn}");
            foreach (var search in new[] { "Excel", "Exel", "invoice Excel", "zzzz" })
            {
                window.Store.SearchBox.Text = search;
                await Look(window, $"Store, search for {search}, {signedIn}");
            }

            window.Store.ShowHome();
            foreach (var app in new[] { "thixclip", "matnote", "thixlab" }.Where(id => AppService.Find(id) is not null))
            {
                window.ShowDetails(app);
                await Look(window, $"Details of {app}, {signedIn}");
                foreach (var tab in new[] { "ChangesTab", "DetailsTab", "OverviewTab" })
                {
                    window.Detail.FindControl<TabControl>("Tabs")!.SelectedItem = window.Detail.FindControl<TabItem>(tab);
                    await Look(window, $"Details of {app}, {tab}, {signedIn}");
                }
            }

            foreach (var tab in new[] { "GeneralTabItem", "AppsTabItem", "CloudTabItem", "UpdatesTabItem", "AdvancedTabItem" })
            {
                window.ShowSettings();
                var settings = Assert.IsType<SettingsPage>(window.PageHost.Content);
                settings.FindControl<TabControl>("Tabs")!.SelectedItem = settings.FindControl<TabItem>(tab);
                await Look(window, $"Settings, {tab}, {signedIn}");
            }

            window.ShowAbout();
            await Look(window, $"About, {signedIn}");
        }

        await Pages("signed out");

        // the dialogs: the install options of MatNote, the question before starting ThixClip (its update waits), removing ThixFred
        var install = AppActions.RunAsync(AppAction.Install, AppService.Get("matnote"), window);
        var options = await DialogAsync<Dialogs.InstallOptionsDialog>(window);
        await Look(options, "Install options");
        options.Close();
        await install;

        var start = AppActions.StartAsync(AppService.Get("thixclip"), window);
        var question = await DialogAsync<Dialogs.UpdateBeforeStartDialog>(window);
        await Look(question, "Update before start");
        question.Choose(Dialogs.UpdateBeforeStartChoice.Cancel);
        await start;

        _data.System.Running.Add("thixclip");
        var update = AppActions.RunAsync(AppAction.Update, AppService.Get("thixclip"), window);
        var open = await DialogAsync<Dialogs.AppOpenDialog>(window);
        await Look(open, "App is open");
        open.Choose(Dialogs.AppOpenChoice.Cancel);
        await update;
        _data.System.Running.Clear();

        var uninstall = AppActions.RunAsync(AppAction.Uninstall, AppService.Get("thixfred"), window);
        var confirm = await DialogAsync<Dialogs.ConfirmDialog>(window);
        await Look(confirm, "Uninstall");
        confirm.Close();
        await uninstall;

        // signed in: the account in the cloud tab, the personal apps of the store (ThixLab granted, ThixBeta)
        await CloudService.ConnectAsync(SampleCloud.Address, SampleCloud.UserName, SampleCloud.Password, "ANNA-PC");
        await CatalogService.RefreshAsync(manual: true);
        await AppService.RefreshAsync();
        await Pages("signed in");

        window.Close();
        // the check read the windows in English (a sample of the words it must have seen)
        Assert.Superset(new HashSet<string>(["Library", "Settings", "Install", "Uninstall", "Cancel", "Overview", "Changes"]), seen);
        Assert.True(found.Count == 0, "German texts in the English program:\n" + string.Join("\n", found));
    }

    [AvaloniaFact]
    public void The_setting_row_offers_the_system_deutsch_and_english_in_english()
    {
        var page = new SettingsPage();
        var row = page.FindControl<MatLanguageRow>("LanguageRow")!;
        Assert.Equal(["Deutsch", "English"], row.Choice.Items.OfType<MatLanguageChoice>().Skip(1).Select(choice => choice.Label));
        Assert.StartsWith("Like the system", row.Choice.Items.OfType<MatLanguageChoice>().First().Label, StringComparison.Ordinal);
    }

    private static async Task<T> DialogAsync<T>(Window owner) where T : Window
    {
        for (var round = 0; round < 300 && !owner.OwnedWindows.OfType<T>().Any(); round++)
        {
            await SettleAsync(owner);
            await Task.Delay(10);
        }

        return owner.OwnedWindows.OfType<T>().Single();
    }

    private static async Task SettleAsync(Window window)
    {
        for (var round = 0; round < 6; round++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            await Task.Delay(5);
        }

        window.UpdateLayout();
    }

    /// <summary>
    /// The data of the catalog (built-in and personal apps: names, taglines, descriptions and their paragraphs, captions), the commit messages of the sample GitHub, the sample account
    /// and computer: not texts of the program. Whole texts only – a tagline is data, its words alone are not.
    /// </summary>
    private HashSet<string> DataTexts()
    {
        var texts = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            texts.Add(text.Trim());
            foreach (var part in text.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                texts.Add(part);
            }
        }

        foreach (var app in AppCatalog.Apps.Concat(CatalogService.KnownApps))
        {
            Add(app.Name);
            Add(app.Tagline);
            Add(app.Description);
            foreach (var screenshot in app.Screenshots)
            {
                Add(screenshot.Caption);
            }
        }

        foreach (var (message, _) in _data.GitHub.Commits)
        {
            Add(message);
        }

        Add(SampleCloud.UserName);
        Add("ANNA-PC");
        return texts;
    }

    /// <summary>A text is data when every German word in it lies in a data text it contains (or in the start of one it shows cut off with "…").</summary>
    private static bool IsData(string text, HashSet<string> data)
    {
        if (data.Contains(text))
        {
            return true;
        }

        var cut = text.TrimEnd('…', ' ');
        return GermanWord().Matches(text).All(match => data.Any(word => word.Contains(match.Value, StringComparison.Ordinal)
            && (text.Contains(word, StringComparison.Ordinal) || (text.EndsWith('…') && word.StartsWith(cut, StringComparison.Ordinal)))));
    }

    /// <summary>What a person reads or hears in a window, as it is drawn now.</summary>
    private static IEnumerable<string> TextsOf(Window window)
    {
        var controls = window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible)
            .Concat(window.GetLogicalDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible))
            .Distinct();
        foreach (var control in controls)
        {
            foreach (var text in TextsOf(control))
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    yield return text.Trim();
                }
            }
        }
    }

    private static IEnumerable<string?> TextsOf(Control control)
    {
        yield return AutomationProperties.GetName(control);
        yield return AutomationProperties.GetHelpText(control);
        yield return ToolTip.GetTip(control) as string;
        switch (control)
        {
            case TextBlock block:
                yield return block.Text;
                break;
            case TextBox box:
                yield return box.Watermark;
                break;
            case MatSettingRow row:
                yield return row.Title;
                yield return row.Description;
                break;
            case MatFormField field:
                yield return field.Label;
                yield return field.Hint;
                break;
            case Avalonia.Controls.Primitives.HeaderedContentControl headered:
                yield return headered.Header as string;
                yield return headered.Content as string;
                break;
            case ContentControl content:
                yield return content.Content as string;
                break;
        }
    }
}
