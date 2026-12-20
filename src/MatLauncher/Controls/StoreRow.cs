using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatLauncher.Core.Business;
using MatLauncher.Core.Models;

namespace MatLauncher.Controls;

/// <summary>
/// One app of the store as a compact row: logo, name with "Neu" while it is, the line, and its action as a round button (Installieren,
/// Aktualisieren, Öffnen). The row itself is a button: a click or Enter opens the app's page (<see cref="DetailsRequested"/>), Tab goes on
/// to the action. While the app is busy the line says what happens over a thin progress. With <see cref="Explain"/> it is a result of the
/// search: the words found are marked and a third line says why the app was found. Built once, it shows each new state (<see cref="Show"/>).
/// The look is in Pages/StoreStyles.axaml.
/// </summary>
public sealed class StoreRow : Button
{
    private const double LogoSize = 46;

    private readonly TextBlock _name = new() { FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _line = new() { FontSize = MatTokens.Type.FsSm, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.WordEllipsis };
    private readonly TextBlock _reason = new() { FontSize = MatTokens.Type.FsXs, TextTrimming = TextTrimming.CharacterEllipsis, IsVisible = false };
    private readonly ProgressBar _progress = new() { Maximum = 1, IsVisible = false, Margin = new Thickness(0, 5, 0, 0) };
    private readonly Button _action = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private readonly MatIcon _actionIcon = new() { Size = 17, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private IReadOnlyList<string> _terms = [];

    public StoreRow(ThixApp app)
    {
        App = app;
        Classes.Add("store-row");
        _line.Use(TextBlock.ForegroundProperty, "Mat.TextMuted");
        _reason.Use(TextBlock.ForegroundProperty, "Mat.TextFaint");
        _progress.Themed("MatProgress");
        _action.Classes.Add("store-action");
        _action.Content = _actionIcon;
        _action.Click += (_, e) =>
        {
            e.Handled = true; // not the row's own click: that one opens the page
            if (Status is { } status && AppActions.Primary(status).Action is { } action)
            {
                ActionRequested?.Invoke(this, action);
            }
        };
        Click += (_, e) =>
        {
            if (ReferenceEquals(e.Source, this))
            {
                DetailsRequested?.Invoke(this, EventArgs.Empty);
            }
        };

        NewBadge = new Border { Child = new TextBlock { Text = T("Neu", "New") }, IsVisible = StoreFront.IsNew(app), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        NewBadge.Classes.Add("new-badge");
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), HorizontalAlignment = HorizontalAlignment.Left, Children = { _name, NewBadge } };
        Grid.SetColumn(NewBadge, 1);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1, Margin = new Thickness(12, 0, 0, 0), Children = { head, _line, _reason, _progress } };
        var logo = new AppLogo { AppId = app.Id, FallbackIcon = app.Icon, Size = LogoSize };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { logo, texts, _action } };
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(_action, 2);
        Content = row;
        AutomationProperties.SetName(this, app.Name);
        ToolTip.SetTip(texts, $"{app.Name}{Environment.NewLine}{app.Tagline}");
        ShowTexts();
    }

    /// <summary>The row was clicked: the app's page.</summary>
    public event EventHandler? DetailsRequested;

    /// <summary>The round button was clicked: install, update or open.</summary>
    public event EventHandler<AppAction>? ActionRequested;

    public ThixApp App { get; }

    public AppStatus? Status { get; private set; }

    /// <summary>The round button with the app's main action.</summary>
    public Button ActionButton => _action;

    /// <summary>"Neu" beside the name.</summary>
    public Border NewBadge { get; }

    /// <summary>Why the search found the app (null: its name or line says it; tests).</summary>
    public string? Reason => _reason.IsVisible ? _reason.Text : null;

    /// <summary>The words of the second line (tests).</summary>
    public string Line { get; private set; } = "";

    /// <summary>The look of a button comes from its classes, not from a theme of its own.</summary>
    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>The row is a result of the search: marks the words of <paramref name="terms"/> and says why (<paramref name="reason"/>).</summary>
    public void Explain(IReadOnlyList<string> terms, string? reason)
    {
        _terms = terms;
        _reason.Text = reason;
        _reason.IsVisible = reason is { Length: > 0 };
        ShowTexts();
    }

    public void Show(AppStatus status)
    {
        Status = status;
        var primary = AppActions.Primary(status);
        _actionIcon.Icon = primary.Icon;
        _action.IsEnabled = primary.Action is not null;
        _action.IsVisible = !status.IsBusy;
        _action.Classes.Set("primary", primary.Action is AppAction.Install or AppAction.Update);
        ToolTip.SetTip(_action, primary.Tip is { Length: > 0 } tip ? $"{primary.Text}{Environment.NewLine}{tip}" : primary.Text);
        AutomationProperties.SetName(_action, $"{primary.Text}: {status.App.Name}");
        AutomationProperties.SetHelpText(this, $"{Ui.StateText(status)} · {Ui.VersionLine(status)}");
        _progress.IsVisible = status.IsBusy;
        _progress.IsIndeterminate = status.Progress?.Fraction is null;
        _progress.Value = status.Progress?.Fraction ?? 0;
        NewBadge.IsVisible = StoreFront.IsNew(App) && !status.IsInstalled;
        ShowTexts();
    }

    private void ShowTexts()
    {
        Fill(_name, App.Name);
        var busy = Status is { IsBusy: true };
        Line = busy ? Ui.BusyLine(Status!) : App.Tagline;
        Fill(_line, Line);
        _line.Use(TextBlock.ForegroundProperty, busy ? "Mat.AccentText" : "Mat.TextMuted");
    }

    /// <summary>The text with the words of the search marked.</summary>
    private void Fill(TextBlock block, string text)
    {
        if (_terms.Count == 0)
        {
            block.Inlines?.Clear();
            block.Text = text;
            return;
        }

        block.Text = null;
        block.Inlines = [];
        foreach (var (piece, isMatch) in StoreSearch.Mark(text, _terms))
        {
            var run = new Run(piece);
            if (isMatch)
            {
                run.FontWeight = FontWeight.SemiBold;
                run[!TextElement.ForegroundProperty] = this.GetResourceObservable("Mat.AccentText").ToBinding();
            }

            block.Inlines.Add(run);
        }
    }
}
