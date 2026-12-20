using Avalonia;
using Avalonia.Controls;

namespace MatLauncher.Controls;

/// <summary>
/// Lays its children out in as many columns of equal width as fit (<see cref="MinColumnWidth"/>, at most <see cref="MaxColumns"/>), row by row;
/// the children of a row are equally high. The rows of the store: three beside each other in a wide window, one in a narrow one.
/// </summary>
public sealed class ColumnsPanel : Panel
{
    public static readonly StyledProperty<double> MinColumnWidthProperty = AvaloniaProperty.Register<ColumnsPanel, double>(nameof(MinColumnWidth), 260);

    public static readonly StyledProperty<int> MaxColumnsProperty = AvaloniaProperty.Register<ColumnsPanel, int>(nameof(MaxColumns), 4);

    public static readonly StyledProperty<double> GapProperty = AvaloniaProperty.Register<ColumnsPanel, double>(nameof(Gap), 12);

    static ColumnsPanel() => AffectsMeasure<ColumnsPanel>(MinColumnWidthProperty, MaxColumnsProperty, GapProperty);

    public double MinColumnWidth
    {
        get => GetValue(MinColumnWidthProperty);
        set => SetValue(MinColumnWidthProperty, value);
    }

    public int MaxColumns
    {
        get => GetValue(MaxColumnsProperty);
        set => SetValue(MaxColumnsProperty, value);
    }

    /// <summary>The distance between columns and rows.</summary>
    public double Gap
    {
        get => GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? MinColumnWidth * MaxColumns + Gap * (MaxColumns - 1) : availableSize.Width;
        var (columns, column) = Columns(width);
        foreach (var child in Children)
        {
            child.Measure(new Size(column, double.PositiveInfinity));
        }

        var heights = Rows(columns).Select(row => row.Max(child => child.DesiredSize.Height)).ToList();
        return new Size(width, heights.Sum() + Math.Max(0, heights.Count - 1) * Gap);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (columns, column) = Columns(finalSize.Width);
        var top = 0d;
        foreach (var row in Rows(columns))
        {
            var height = row.Max(child => child.DesiredSize.Height);
            for (var index = 0; index < row.Length; index++)
            {
                row[index].Arrange(new Rect(index * (column + Gap), top, column, height));
            }

            top += height + Gap;
        }

        return finalSize;
    }

    private (int Columns, double Width) Columns(double width)
    {
        var columns = Math.Clamp((int)Math.Floor((width + Gap) / (MinColumnWidth + Gap)), 1, Math.Max(1, MaxColumns));
        return (columns, Math.Max(0, (width - (columns - 1) * Gap) / columns));
    }

    private IEnumerable<Control[]> Rows(int columns) => Children.Where(child => child.IsVisible).Chunk(columns);
}
