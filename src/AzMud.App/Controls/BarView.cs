using Avalonia;
using Avalonia.Controls;

namespace AzMud.App.Controls;

/// <summary>
/// The view of a bar (a button bar, the status strip): it asks for the thickness its content needs, not for what it is
/// given, and a docked bar's pane is made that thick (<see cref="DockSplitPanel"/>, told here when it changes).
/// </summary>
public abstract class BarView : UserControl
{
    /// <summary>The thickness the content needs and its direction, as last measured where the view is now.</summary>
    private (double Thickness, bool Vertical) _needs = (double.NaN, false);

    /// <summary>The bar goes down a side: its thickness is its width.</summary>
    protected virtual bool IsVerticalBar => false;

    /// <summary>The view is a bar now (a button bar's view also shows the buttons floating over the output).</summary>
    protected virtual bool IsBar => true;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!IsBar) return base.MeasureOverride(availableSize);
        var vertical = IsVerticalBar;
        var size = base.MeasureOverride(vertical ? availableSize.WithWidth(double.PositiveInfinity) : availableSize.WithHeight(double.PositiveInfinity));
        var needs = (vertical ? size.Width : size.Height, vertical);
        if (needs != _needs)
        {
            _needs = needs;
            DockSplitPanel.OnBarThicknessChanged(this);
        }
        return size;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // Dock keeps the view when the bar moves: its new pane has not been fitted to it.
        _needs = (double.NaN, false);
        InvalidateMeasure();
    }
}
