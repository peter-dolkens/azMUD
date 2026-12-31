using AzMud.App.Docking;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace AzMud.App.Tests;

/// <summary>
/// The docked status strip (#GAUGE, #STATUS) is as tall as its gauges and items, like the button bars
/// (<see cref="ButtonBarSizeTests"/>), and nothing covers them under the mouse; its grip moves, floats and closes it.
/// </summary>
public sealed class StatusStripSizeTests : IDisposable
{
    private readonly MainWindowViewModel _vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
    private MainWindow? _window;

    public void Dispose()
    {
        _window?.Close();
        _vm.Dispose();
    }

    /// <summary>A session with <paramref name="gauges"/> gauges and a status item.</summary>
    private SessionViewModel Open(int gauges = 2, int width = 1000, int height = 1200)
    {
        var tab = _vm.ConnectTo(new Profile { Name = "Strip" });
        _window = new MainWindow { DataContext = _vm, Width = width, Height = height };
        _window.Show();
        for (var i = 0; i < gauges; i++) tab.StatusStrip.UpdateGauge($"g{i}", $"G{i}", 50, 100, "green");
        tab.StatusStrip.SetItem("gold", "Gold: 7");
        Ui.Drain();
        return tab;
    }

    private Rect In(Visual visual) => new(visual.TranslatePoint(default, _window!)!.Value, visual.Bounds.Size);

    private StatusStripView View(SessionViewModel tab) => Assert.IsType<StatusStripView>(_window!.ActiveView!.ToolView(tab.Layout.StatusStrip));

    /// <summary>The gauges and items the strip shows.</summary>
    private static List<Control> Parts(StatusStripView view) =>
        view.GetVisualDescendants().OfType<Control>().Where(c => c.Classes.Contains("gauge") || c.Classes.Contains("statusItem")).ToList();

    private Rect PartsRect(StatusStripView view) => Parts(view).Select(In).Aggregate((a, b) => a.Union(b));

    private Rect DockRect(StatusStripView view) => In(view.FindAncestorOfType<ToolDockControl>()!);

    private static Border Grip(StatusStripView view) =>
        view.FindAncestorOfType<ToolDockControl>()!.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("barGrip"));

    private static Border Header(StatusStripView view)
    {
        var chrome = view.FindAncestorOfType<ToolChromeControl>()!;
        return chrome.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Border" && b.TemplatedParent == chrome);
    }

    [AvaloniaFact]
    public void PointingAtTheStrip_CoversNoneOfItsGaugesAndItems()
    {
        var tab = Open();
        var view = View(tab);
        var before = DockRect(view);
        Assert.Equal(3, Parts(view).Count);
        foreach (var part in Parts(view))
        {
            var rect = In(part);
            foreach (var at in new[] { rect.Center, rect.TopLeft + new Point(3, 3), rect.BottomRight - new Point(3, 3) })
            {
                _window!.MouseMove(at);
                Ui.Drain();
                using (_window!.CaptureRenderedFrame()) { } // hit testing goes by what was last rendered
                var hit = Assert.IsAssignableFrom<Visual>(_window!.InputHitTest(at));
                Assert.Contains(part, hit.GetSelfAndVisualAncestors());
            }
        }
        Assert.Equal(before, DockRect(view));
        using var frame = _window!.CaptureRenderedFrame();
        TestShots.Save(frame!, "status-strip-hover.png");
    }

    [AvaloniaFact]
    public void TheStrip_IsAsTallAsItsRows_WhateverTheWindowsHeight()
    {
        var tab = Open(gauges: 6, width: 1600);
        var view = View(tab);
        var one = DockRect(view).Height;
        Assert.InRange(one, PartsRect(view).Height, PartsRect(view).Height + 12);
        Assert.True(DockRect(view).Contains(PartsRect(view)));

        // The output has the rest.
        var output = In(_window!.ActiveView!.Document!);
        Assert.InRange(DockRect(view).Top - output.Bottom, 0, 5);
        Assert.InRange(In(_window.ActiveView).Bottom - DockRect(view).Bottom, -1, 1);
        _window.Height = 500;
        Ui.Drain();
        Assert.Equal(one, DockRect(view).Height, 1.0);

        // The gauges wrap onto another row, and back; more gauges do the same.
        _window.Width = 700;
        Ui.Drain();
        Assert.True(DockRect(view).Height > one + 15, $"{one} → {DockRect(view).Height}");
        Assert.True(DockRect(view).Contains(PartsRect(view)));
        _window.Width = 1600;
        Ui.Drain();
        Assert.Equal(one, DockRect(view).Height, 1.0);
        for (var i = 10; i < 20; i++) tab.StatusStrip.UpdateGauge($"g{i}", $"G{i}", 50, 100, "green");
        Ui.Drain();
        Assert.True(DockRect(view).Height > one + 15, $"{one} → {DockRect(view).Height}");
        Assert.True(DockRect(view).Contains(PartsRect(view)));
        foreach (var more in tab.StatusStrip.Gauges.Skip(6).ToList()) tab.StatusStrip.Gauges.Remove(more);
        Ui.Drain();
        Assert.Equal(one, DockRect(view).Height, 1.0);
    }

    [AvaloniaFact]
    public void AStripOfManyGauges_LeavesTheOutputHalfOfTheRoom()
    {
        var tab = Open(gauges: 200, width: 800, height: 600);
        var (strip, output) = (DockRect(View(tab)), In(_window!.ActiveView!.Document!));
        Assert.InRange(strip.Height / (strip.Height + output.Height), 0.48, 0.505);
    }

    [AvaloniaFact]
    public void ALayoutSavedWithATallStrip_LoadsWithTheStripFittingItsContent()
    {
        var tab = Open();
        var fits = DockRect(View(tab)).Height;
        const string saved = """
            { "version": 1, "root": { "type": "split", "id": "main", "orientation": "horizontal", "children": [
              { "type": "split", "id": "center", "orientation": "vertical", "children": [
                { "type": "documents", "id": "documents", "proportion": 0.6, "items": [ { "id": "output" } ] },
                { "type": "tools", "id": "dock.status", "alignment": "bottom", "proportion": 0.15, "items": [ { "id": "status" } ] },
                { "type": "tools", "id": "dock.bottom", "alignment": "bottom", "proportion": 0.25, "items": [ { "id": "window:chat", "name": "chat" } ] } ] } ] } }
            """;
        tab.Layout.Restore(LayoutSerializer.Deserialize(saved)!, mapOpen: false);
        Ui.Drain();
        Assert.True(tab.Layout.IsOpen(tab.Layout.StatusStrip));
        var view = View(tab);
        Assert.InRange(DockRect(view).Height, 1, PartsRect(view).Height + 12);
        Assert.Equal(fits, DockRect(view).Height, 1.0);
        var chat = In(_window!.ActiveView!.ToolView(tab.Layout.WindowTool(tab.FindNamedWindow("chat")!)!)!.FindAncestorOfType<ToolDockControl>()!);
        Assert.InRange(chat.Height / In(_window.ActiveView.Document!).Height, 0.40, 0.44); // 0.25 : 0.6
        Assert.InRange(chat.Top - DockRect(view).Bottom, 0, 5);
    }

    [AvaloniaFact]
    public void TheGrip_IsBesideTheContent_AndFloatingDockingAndClosingWork()
    {
        var tab = Open();
        var layout = tab.Layout;
        var view = View(tab);
        var grip = Grip(view);
        Assert.True(grip.IsEffectivelyVisible);
        Assert.False(Header(view).IsEffectivelyVisible);
        Assert.True(In(grip).Right <= PartsRect(view).Left);
        Assert.IsType<MenuFlyout>(grip.ContextFlyout);
        var fits = DockRect(view).Height;

        // Floating, it has the tool's header.
        layout.Float(layout.StatusStrip);
        Ui.Drain();
        Assert.True(layout.IsFloating(layout.StatusStrip));
        var host = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.StatusStrip)!.Host);
        var floating = host.GetVisualDescendants().OfType<StatusStripView>().Single();
        Assert.False(Grip(floating).IsEffectivelyVisible);
        Assert.True(Header(floating).IsEffectivelyVisible);

        layout.DockAll();
        Ui.Drain();
        Assert.Equal(fits, DockRect(View(tab)).Height, 1.0);
        Assert.True(Grip(View(tab)).IsEffectivelyVisible);

        layout.Factory.CloseDockable(layout.StatusStrip);
        Ui.Drain();
        Assert.False(layout.IsOpen(layout.StatusStrip));
        layout.Show(layout.StatusStrip);
        Ui.Drain();
        Assert.Equal(fits, DockRect(View(tab)).Height, 1.0);
    }

    [AvaloniaFact]
    public void TheStripBesideTheOutput_OrTabbedWithAnotherTool_IsAnOrdinaryPane()
    {
        var tab = Open();
        tab.WindowText("chat", null);
        Ui.Drain();
        var layout = tab.Layout;
        var fits = DockRect(View(tab)).Height;
        var chat = layout.WindowTool(tab.FindNamedWindow("chat")!)!;
        var strip = Assert.IsAssignableFrom<IToolDock>(layout.StatusStrip.Owner);
        layout.Factory.MoveDockable((IDock)chat.Owner!, strip, chat, null);
        layout.Activate(layout.StatusStrip);
        Ui.Drain();
        Assert.True(DockRect(View(tab)).Height > fits + 50);
        Header_IsAboveTheContent();

        layout.DockAt(layout.StatusStrip, DockIds.Right);
        Ui.Drain();
        Header_IsAboveTheContent();

        void Header_IsAboveTheContent()
        {
            var view = View(tab);
            Assert.False(Grip(view).IsEffectivelyVisible);
            _window!.MouseMove(In(Parts(view)[0]).Center);
            Ui.Drain();
            Assert.True(Header(view).IsEffectivelyVisible);
            Assert.True(In(Header(view)).Bottom <= PartsRect(view).Top);
        }
    }
}
