using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatLauncher.Core.Models;

namespace MatLauncher.Controls;

/// <summary>
/// A collection of the store ("Grundausstattung") as a card in its colour: name and line, under them the logos of its first apps, one over
/// the other, and how many more there are. A click opens it. The look is in Pages/StoreStyles.axaml.
/// </summary>
public sealed class CollectionCard : Button
{
    private const int Logos = 4;
    private const double LogoSize = 38;

    public CollectionCard(StoreCollection collection, IReadOnlyList<AppStatus> apps)
    {
        Collection = collection;
        Apps = apps.Select(status => status.App.Id).ToList();
        Classes.Add("collection-card");
        Background = AppColors.Banner(collection.Accent);

        var logos = new StackPanel { Orientation = Orientation.Horizontal, Spacing = -8 };
        foreach (var app in apps.Take(Logos).Select(status => status.App))
        {
            logos.Children.Add(new AppLogo { AppId = app.Id, FallbackIcon = app.Icon, Size = LogoSize });
        }

        var rest = apps.Count - Logos;
        var more = new TextBlock { Text = $"+{rest}", FontWeight = FontWeight.SemiBold, Foreground = BannerBrushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), IsVisible = rest > 0 };
        var name = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                new MatIcon { Icon = collection.Icon, Size = 18, Foreground = BannerBrushes.White },
                new TextBlock { Text = collection.Name.ToString(), FontSize = MatTokens.Type.FsLg, FontWeight = FontWeight.SemiBold, Foreground = BannerBrushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        var text = new TextBlock
        {
            Text = collection.Text.ToString(), FontSize = MatTokens.Type.FsSm, Foreground = BannerBrushes.WhiteSoft, TextWrapping = TextWrapping.Wrap, MaxLines = 2,
            TextTrimming = TextTrimming.WordEllipsis, Margin = new Thickness(0, 2, 0, 0),
        };
        var foot = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Children = { logos, more } };
        var content = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*"), Children = { name, text, foot } };
        Grid.SetRow(text, 1);
        Grid.SetRow(foot, 2);
        Content = content;
        AutomationProperties.SetName(this, F("Sammlung {0}: {1}", "Collection {0}: {1}", collection.Name, string.Join(", ", apps.Select(status => status.App.Name))));
        ToolTip.SetTip(this, string.Join(", ", apps.Select(status => status.App.Name)));
    }

    public StoreCollection Collection { get; }

    /// <summary>The ids of its apps shown here.</summary>
    public IReadOnlyList<string> Apps { get; }

    protected override Type StyleKeyOverride => typeof(Button);
}
