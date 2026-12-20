using Avalonia;
using Avalonia.Media;
using MatDesktop;

namespace MatLauncher.Controls;

/// <summary>
/// The colours an app brings along (<see cref="Core.Models.ThixApp.Accent"/>, data of the catalog): the ground of the store's big banner
/// and of a collection, and the soft wash behind a logo. The accent is the lower end of the logo's gradient, so white reads on it (4.5 : 1,
/// docs/ICONS.md of Matthix.Apps); everything on it is white, in light and dark alike. All other colours are tokens of MatDesktop's theme.
/// </summary>
internal static class AppColors
{
    /// <summary>The ground of an app without a colour of its own: the launcher's logo.</summary>
    private static readonly MatRgba Launcher = MatRgba.Parse("#1c4fb4");

    /// <summary>The words of the white button on a banner: the app's own colour.</summary>
    public static IBrush Ink(string? accent) => Brush(Mix(Of(accent), MatRgba.Black, 0.12));

    /// <summary>A banner: the app's colour, deeper at the side of the text, a little lighter towards the picture.</summary>
    public static IBrush Banner(string? accent)
    {
        var color = Of(accent);
        return Gradient(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(1, 1, RelativeUnit.Relative),
            (0, Mix(color, MatRgba.Black, 0.28)), (0.55, color), (1, Mix(color, MatRgba.White, 0.22)));
    }

    /// <summary>A breath of the app's colour behind its logo, running out downwards: over the surface of the card, so it fits light and dark.</summary>
    public static IBrush Wash(string? accent, bool dark)
    {
        var color = dark ? Mix(Of(accent), MatRgba.White, 0.25) : Of(accent);
        return Gradient(new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(0.35, 1, RelativeUnit.Relative),
            (0, color.WithAlpha(dark ? 0.30 : 0.20)), (0.6, color.WithAlpha(dark ? 0.10 : 0.06)), (1, color.WithAlpha(0)));
    }

    private static MatRgba Of(string? accent)
    {
        try
        {
            return accent is { Length: > 0 } ? MatRgba.Parse(accent) : Launcher;
        }
        catch (FormatException)
        {
            return Launcher;
        }
    }

    private static MatRgba Mix(MatRgba color, MatRgba with, double share) => with.WithAlpha(share).Over(color);

    private static LinearGradientBrush Gradient(RelativePoint start, RelativePoint end, params (double At, MatRgba Color)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var (at, color) in stops)
        {
            brush.GradientStops.Add(new GradientStop(ToColor(color), at));
        }

        return brush;
    }

    private static SolidColorBrush Brush(MatRgba color) => new(ToColor(color));

    private static Color ToColor(MatRgba color) => Color.FromArgb(color.A8, color.R8, color.G8, color.B8);
}

/// <summary>White in its strengths, for what stands on an app's colour (the store's banner, the collections): the styles of Pages/StoreStyles.axaml.</summary>
public static class BannerBrushes
{
    public static IBrush White { get; } = Of(1);

    /// <summary>Second texts, and the white button under the pointer.</summary>
    public static IBrush WhiteSoft { get; } = Of(0.88);

    /// <summary>The ground of the clear button.</summary>
    public static IBrush Veil { get; } = Of(0.12);

    public static IBrush VeilStrong { get; } = Of(0.22);

    /// <summary>The line of the clear button, a dot of another app, the track of the progress.</summary>
    public static IBrush Line { get; } = Of(0.45);

    private static Avalonia.Media.Immutable.ImmutableSolidColorBrush Of(double opacity) => new(Color.FromArgb(MatRgba.White.WithAlpha(opacity).A8, MatRgba.White.R8, MatRgba.White.G8, MatRgba.White.B8));
}
