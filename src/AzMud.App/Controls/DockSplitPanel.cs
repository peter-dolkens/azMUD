using AzMud.App.Docking;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Controls.ProportionalStackPanel;
using Dock.Model.Controls;

namespace AzMud.App.Controls;

/// <summary>
/// The panel of a dock split (<c>Styles/Dock.axaml</c>'s <c>ProportionalDockControl</c>): Dock's own, whose panes take
/// shares of the split, except that a bar (a button bar or the status strip) on its own in a pane is as thick as its
/// content (<see cref="BarView"/>), as cMUD's bars are. The other panes share the rest in the proportions they had, and a splitter beside a bar moves the border between the panes
/// around the bar. Such a pane has the <see cref="FitClass"/> class (a grip in place of the tool header). A bar tabbed
/// with another tool, lying across its split or floating is an ordinary pane.
/// </summary>
public sealed class DockSplitPanel : ProportionalStackPanel
{
    /// <summary>The class of a tool dock that fits its bar (with <see cref="VerticalClass"/> for a bar down a side).</summary>
    public const string FitClass = "fitBar";

    public const string VerticalClass = "vertical";

    /// <summary>The class of a splitter beside a fitted bar with no pane to resize on one of its sides.</summary>
    private const string FixedClass = "fixed";

    /// <summary>The most of the split a bar takes, however much it shows.</summary>
    private const double MaxShare = 0.5;

    /// <summary>The least share a pane gets when it stops being a fitted bar (another tool was tabbed with it).</summary>
    private const double PaneShare = 0.25;

    private static readonly Cursor RowCursor = new(StandardCursorType.SizeNorthSouth);
    private static readonly Cursor ColumnCursor = new(StandardCursorType.SizeWestEast);

    /// <summary>The number of tools a tool dock shows (bound by its theme): a change lays its split out again.</summary>
    public static readonly AttachedProperty<int> ToolCountProperty =
        AvaloniaProperty.RegisterAttached<DockSplitPanel, ToolDockControl, int>("ToolCount");

    private readonly HashSet<ProportionalStackPanelSplitter> _besideBar = [];
    private bool _fitting;
    private Drag? _drag;

    /// <summary>A splitter beside a bar being dragged: the panes it resizes with their shares when it began.</summary>
    private sealed record Drag(ProportionalStackPanelSplitter Splitter, Control Before, Control After, Point Start, double BeforeShare, double AfterShare);

    static DockSplitPanel() =>
        ToolCountProperty.Changed.AddClassHandler<ToolDockControl>((dock, _) => dock.FindAncestorOfType<DockSplitPanel>()?.InvalidateMeasure());

    public DockSplitPanel()
    {
        AddHandler(PointerPressedEvent, OnSplitterPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnSplitterMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (_, _) => _drag = null, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, (_, _) => _drag = null, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    public static int GetToolCount(ToolDockControl dock) => dock.GetValue(ToolCountProperty);

    public static void SetToolCount(ToolDockControl dock, int value) => dock.SetValue(ToolCountProperty, value);

    private bool IsRow => Orientation == Orientation.Horizontal;

    /// <summary>
    /// The bar <paramref name="bar"/> needs another thickness: if it is a fitted one, its split is laid out again. Everything
    /// between them is measured again too: limited to the old thickness, it would not have noticed.
    /// </summary>
    internal static void OnBarThicknessChanged(Control bar)
    {
        if (bar.FindAncestorOfType<DockSplitPanel>() is not { _fitting: false } panel
            || !panel.IsFittedBar(bar.FindAncestorOfType<ToolDockControl>()?.DataContext)) return;
        foreach (var visual in bar.GetVisualAncestors())
        {
            (visual as Layoutable)?.InvalidateMeasure();
            if (ReferenceEquals(visual, panel)) return;
        }
    }

    protected override Size MeasureOverride(Size constraint)
    {
        _fitting = true;
        try { FitBars(constraint); }
        finally { _fitting = false; }
        return base.MeasureOverride(constraint);
    }

    /// <summary>
    /// The shares again, for the size given here: an arrange with the old size can come between a resized window's measure
    /// and its arrange, and the base panel fits its shares to it.
    /// </summary>
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        ShareOut(Available(arrangeSize));
        return base.ArrangeOverride(arrangeSize);
    }

    // ------------------------------------------------------------------ fitting

    /// <summary>Finds the fitted bars, limits their panes to the thickness their content needs and shares the split out.</summary>
    private void FitBars(Size constraint)
    {
        var available = Available(constraint);
        if (!double.IsFinite(available) || available <= 0) return;
        foreach (var pane in Children)
        {
            if (SplitterOf(pane) is not null || (pane as ContentPresenter)?.Child is not ToolDockControl dock) continue;
            var fits = IsFittedBar(dock.DataContext);
            var fitted = dock.Classes.Contains(FitClass);
            dock.Classes.Set(FitClass, fits);
            dock.Classes.Set(VerticalClass, fits && IsRow);
            if (fits)
            {
                // What the bar asks for with all the room it wants (the pane itself is limited to the last answer).
                dock.Measure(IsRow ? constraint.WithWidth(double.PositiveInfinity) : constraint.WithHeight(double.PositiveInfinity));
                var thickness = Math.Min(Math.Ceiling(IsRow ? dock.DesiredSize.Width : dock.DesiredSize.Height), Math.Floor(available * MaxShare));
                pane.SetValue(IsRow ? MinWidthProperty : MinHeightProperty, thickness);
                pane.SetValue(IsRow ? MaxWidthProperty : MaxHeightProperty, thickness);
            }
            else if (fitted)
            {
                pane.ClearValue(IsRow ? MinWidthProperty : MinHeightProperty);
                pane.ClearValue(IsRow ? MaxWidthProperty : MaxHeightProperty);
                if (!(ShareOf(pane) >= PaneShare)) SetShare(pane, PaneShare);
            }
        }
        ShareOut(available);
        UpdateSplitters();
    }

    /// <summary>Gives each fitted bar the share its thickness is of <paramref name="available"/>, and the other panes the rest.</summary>
    private void ShareOut(double available)
    {
        if (!double.IsFinite(available) || available <= 0) return;
        double bars = 0;
        var others = new List<Control>();
        for (var i = 0; i < Children.Count; i++)
        {
            var pane = Children[i];
            if (IsBar(i))
            {
                var share = (IsRow ? pane.MinWidth : pane.MinHeight) / available;
                SetShare(pane, share);
                bars += share;
            }
            else if (SplitterOf(pane) is null && !GetIsCollapsed(pane)) others.Add(pane);
        }
        if (bars > 0) ShareRest(others, Math.Max(0, 1 - bars));
    }

    /// <summary>Scales the panes' shares to <paramref name="rest"/>; panes without one yet get theirs from the base panel.</summary>
    private static void ShareRest(List<Control> panes, double rest)
    {
        var sum = panes.Sum(ShareOf);
        if (!(sum > 0) || Math.Abs(sum - rest) < 1e-10) return; // NaN: a pane without a share
        foreach (var pane in panes) SetShare(pane, ShareOf(pane) * rest / sum);
    }

    /// <summary>The room for panes along the split, without its splitters (as the base panel counts it).</summary>
    private double Available(Size size)
    {
        var splitters = 0.0;
        var hidden = false;
        for (var i = 0; i < Children.Count; i++)
        {
            if (SplitterOf(Children[i]) is not { } splitter) hidden = GetIsCollapsed(Children[i]);
            else if (!hidden && !(i + 1 < Children.Count && GetIsCollapsed(Children[i + 1]))) splitters += splitter.Thickness;
        }
        return (IsRow ? size.Width : size.Height) - splitters;
    }

    /// <summary>A dock with a bar alone in it, lying along the edge the bar is made for (the strip: any row), in a session's window.</summary>
    private bool IsFittedBar(object? dock) =>
        dock is IToolDock { VisibleDockables: { Count: 1 } tools } && (tools[0] is ButtonBarTool bar ? bar.Bar.IsVertical == IsRow : tools[0] is StatusStripTool && !IsRow)
        && TopLevel.GetTopLevel(this) is not HostWindow;

    /// <summary>The share the base panel starts from.</summary>
    private static double ShareOf(Control pane) =>
        GetCollapsedProportion(pane) is var share and >= 0 ? share : GetProportion(pane);

    private static void SetShare(Control pane, double share)
    {
        if (GetProportion(pane) != share) SetProportion(pane, share);
        if (GetCollapsedProportion(pane) != share) SetCollapsedProportion(pane, share);
    }

    // ------------------------------------------------------------------ splitters

    private static ProportionalStackPanelSplitter? SplitterOf(Control child)
    {
        if (child is not ContentPresenter { Content: IProportionalDockSplitter } presenter) return child as ProportionalStackPanelSplitter;
        if (presenter.Child is null) presenter.UpdateChild();
        return presenter.Child as ProportionalStackPanelSplitter;
    }

    /// <summary>
    /// Turns Dock's own resizing off for the splitters beside a fitted bar (it would resize the bar) and shows which of
    /// them move: those with a pane on either side, past the bars.
    /// </summary>
    private void UpdateSplitters()
    {
        for (var i = 0; i < Children.Count; i++)
        {
            if (SplitterOf(Children[i]) is not { DataContext: IProportionalDockSplitter model } splitter) continue;
            var besideBar = IsBar(i - 1) || IsBar(i + 1);
            if (besideBar) _besideBar.Add(splitter);
            else if (!_besideBar.Remove(splitter)) continue;
            model.CanResize = !besideBar;
            var moves = !besideBar || (PaneFrom(i, -1) is not null && PaneFrom(i, 1) is not null);
            splitter.Classes.Set(FixedClass, !moves);
            splitter.Cursor = !moves ? Cursor.Default : IsRow ? ColumnCursor : RowCursor;
        }
        _besideBar.RemoveWhere(s => s.FindAncestorOfType<DockSplitPanel>() != this);
    }

    private bool IsBar(int index) =>
        index >= 0 && index < Children.Count && (Children[index] as ContentPresenter)?.Child is ToolDockControl dock && dock.Classes.Contains(FitClass);

    /// <summary>The nearest pane that is not a fitted bar, before or after (<paramref name="step"/>) the child at <paramref name="index"/>.</summary>
    private Control? PaneFrom(int index, int step)
    {
        for (var i = index + step; i >= 0 && i < Children.Count; i += step)
            if (SplitterOf(Children[i]) is null && !IsBar(i) && !GetIsCollapsed(Children[i])) return Children[i];
        return null;
    }

    private void OnSplitterPressed(object? sender, PointerPressedEventArgs e)
    {
        _drag = null;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            || (e.Source as Visual)?.FindAncestorOfType<ProportionalStackPanelSplitter>(includeSelf: true) is not { } splitter
            || !_besideBar.Contains(splitter)) return;
        var index = Children.ToList().FindIndex(c => ReferenceEquals(SplitterOf(c), splitter));
        if (index >= 0 && PaneFrom(index, -1) is { } before && PaneFrom(index, 1) is { } after)
            _drag = new Drag(splitter, before, after, e.GetPosition(this), ShareOf(before), ShareOf(after));
    }

    private void OnSplitterMoved(object? sender, PointerEventArgs e)
    {
        if (_drag is not { } drag) return;
        var available = Available(Bounds.Size);
        if (available <= 0) return;
        var moved = e.GetPosition(this) - drag.Start;
        // A pane is not made smaller than the splitter's least size (or it was already) nor larger than its own limit.
        var least = ProportionalStackPanelSplitter.GetMinimumProportionSize(drag.Splitter);
        var (beforeMin, beforeMax) = Limits(drag.Before, drag.BeforeShare);
        var (afterMin, afterMax) = Limits(drag.After, drag.AfterShare);
        var low = Math.Max(beforeMin - drag.BeforeShare, drag.AfterShare - afterMax);
        var high = Math.Min(beforeMax - drag.BeforeShare, drag.AfterShare - afterMin);
        var delta = Math.Clamp((IsRow ? moved.X : moved.Y) / available, low, high);
        SetShare(drag.Before, drag.BeforeShare + delta);
        SetShare(drag.After, drag.AfterShare - delta);

        (double Min, double Max) Limits(Control pane, double share)
        {
            var (min, max) = IsRow ? (pane.MinWidth, pane.MaxWidth) : (pane.MinHeight, pane.MaxHeight);
            return (Math.Min(share, Math.Max(least, double.IsNaN(min) ? 0 : min) / available),
                Math.Max(share, double.IsNaN(max) ? double.PositiveInfinity : max / available));
        }
    }
}
