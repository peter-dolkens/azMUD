using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AzMud.App.Controls;

/// <summary>The filled part of a countdown's gauge: from the left, <see cref="Share"/> of the width it has.</summary>
public sealed class CountdownFill : Control
{
    public static readonly StyledProperty<double> ShareProperty = AvaloniaProperty.Register<CountdownFill, double>(nameof(Share));

    public static readonly StyledProperty<IBrush?> BrushProperty = AvaloniaProperty.Register<CountdownFill, IBrush?>(nameof(Brush));

    static CountdownFill() => AffectsRender<CountdownFill>(ShareProperty, BrushProperty);

    public double Share
    {
        get => GetValue(ShareProperty);
        set => SetValue(ShareProperty, value);
    }

    public IBrush? Brush
    {
        get => GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width * Math.Clamp(Share, 0, 1);
        if (Brush is { } brush && width > 0) context.DrawRectangle(brush, null, new Rect(0, 0, width, Bounds.Height), 3, 3);
    }
}
