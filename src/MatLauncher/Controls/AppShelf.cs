using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using MatDesktop;

namespace MatLauncher.Controls;

/// <summary>
/// A shelf of the store: a heading and tiles side by side that run out of the page at its right; ‹ › at the heading move it by what is
/// visible (shown only while there is more). The tiles are the page's cards (<see cref="AppCard"/>), the list is one Tab stop like every
/// list of tiles.
/// </summary>
public sealed class AppShelf : StackPanel
{
    /// <summary>The margin of the page the tiles run through, and the room for the shadow of a tile under the pointer.</summary>
    private const double PageMargin = 28;
    private const double ShadowRoom = 14;

    private readonly Button _back;
    private readonly Button _forward;
    private ScrollViewer? _scroller;

    public AppShelf(string title, string text, ControlTheme tile)
    {
        Spacing = 10;
        _back = Arrow("chevron-left", T("Zurückblättern", "Page back"), -1);
        _forward = Arrow("chevron-right", T("Weiterblättern", "Page on"), 1);
        var arrows = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Bottom, Children = { _back, _forward } };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { StoreHeading.Texts(title, text), arrows } };
        Grid.SetColumn(arrows, 1);
        List = new ListBox
        {
            SelectionMode = SelectionMode.Single,
            ItemContainerTheme = tile,
            ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(PageMargin, ShadowRoom, PageMargin - 16, ShadowRoom) }),
            Margin = new Thickness(-PageMargin, -ShadowRoom, -PageMargin, -ShadowRoom - 16),
        }.Themed("MatList");
        ScrollViewer.SetHorizontalScrollBarVisibility(List, ScrollBarVisibility.Hidden);
        ScrollViewer.SetVerticalScrollBarVisibility(List, ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(List, title);
        List.TemplateApplied += (_, e) =>
        {
            _scroller = e.NameScope.Find<ScrollViewer>("PART_ScrollViewer") ?? List.FindDescendantOfType<ScrollViewer>();
            if (_scroller is not null)
            {
                _scroller.ScrollChanged += (_, _) => ShowArrows();
                _scroller.SizeChanged += (_, _) => ShowArrows();
            }
        };
        Children.AddRange([head, List]);
        ShowArrows();
    }

    /// <summary>The tiles.</summary>
    public ListBox List { get; }

    /// <summary>The cards in their order.</summary>
    public IReadOnlyList<AppCard> Cards => List.ItemsSource?.OfType<AppCard>().ToList() ?? [];

    /// <summary>Puts <paramref name="cards"/> on the shelf (nothing happens when they stand there already).</summary>
    public void Show(IReadOnlyList<AppCard> cards)
    {
        IsVisible = cards.Count > 0;
        if (!cards.SequenceEqual(Cards))
        {
            List.ItemsSource = cards;
        }
    }

    private Button Arrow(string icon, string name, int direction)
    {
        var button = new Button { Content = new MatIcon { Icon = icon, Size = 18 } }.Themed("MatButton.Icon");
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        button.Click += (_, _) =>
        {
            if (_scroller is { } scroller)
            {
                var step = Math.Max(280, Math.Floor((scroller.Viewport.Width - PageMargin) / 280) * 280); // whole tiles
                scroller.Offset = new Vector(Math.Clamp(scroller.Offset.X + direction * step, 0, Math.Max(0, scroller.Extent.Width - scroller.Viewport.Width)), 0);
            }
        };
        return button;
    }

    private void ShowArrows()
    {
        var room = _scroller is null ? 0 : _scroller.Extent.Width - _scroller.Viewport.Width;
        _back.IsVisible = _forward.IsVisible = room > 1;
        _back.IsEnabled = _scroller?.Offset.X > 1;
        _forward.IsEnabled = _scroller?.Offset.X < room - 1;
    }
}

/// <summary>The heading of a section of the store: the name big, what it holds under it.</summary>
internal static class StoreHeading
{
    public static StackPanel Texts(string title, string text)
    {
        var line = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, IsVisible = text.Length > 0 }.Themed("MatText.Muted");
        return new StackPanel { Spacing = 1, Children = { new TextBlock { Text = title, FontSize = MatTokens.Type.FsXl, FontWeight = FontWeight.SemiBold }, line } };
    }
}
