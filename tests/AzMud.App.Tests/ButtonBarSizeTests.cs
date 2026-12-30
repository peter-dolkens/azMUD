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
using Dock.Controls.ProportionalStackPanel;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;
using Button = AzMud.Core.Model.Button;
using ButtonControl = Avalonia.Controls.Button;

namespace AzMud.App.Tests;

/// <summary>
/// Docked button bars are as thick as their buttons (cMUD's bars), whatever the window's size or an older layout's share,
/// and nothing covers the buttons under the mouse; a grip at the bar's start moves, floats and closes it.
/// </summary>
public sealed class ButtonBarSizeTests : IDisposable
{
    private readonly MainWindowViewModel _vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
    private MainWindow? _window;

    public void Dispose()
    {
        _window?.Close();
        _vm.Dispose();
    }

    /// <summary>A session with <paramref name="count"/> buttons on bar <paramref name="bar"/>, in a window of the given size.</summary>
    private SessionViewModel Open(int count = 3, int bar = 1, int width = 1000, int height = 1200)
    {
        var profile = new Profile { Name = "Bars" };
        for (var i = 0; i < count; i++)
            profile.Root.Add(new Button { Caption = $"Button {i}", Script = "look" }).SetExtension("button.toolbar", bar.ToString());
        var tab = _vm.ConnectTo(profile);
        _window = new MainWindow { DataContext = _vm, Width = width, Height = height };
        _window.Show();
        Ui.Drain();
        return tab;
    }

    private Rect In(Visual visual, Visual? of = null) =>
        new(visual.TranslatePoint(default, of ?? _window!)!.Value, visual.Bounds.Size);

    private ButtonBarView View(SessionViewModel tab, int bar = 1) =>
        Assert.IsType<ButtonBarView>(_window!.ActiveView!.ToolView(tab.Layout.ButtonBars[bar - 1]));

    private static List<ButtonControl> Buttons(ButtonBarView view) =>
        view.GetVisualDescendants().OfType<ButtonControl>().Where(b => b.IsEffectivelyVisible && b.Bounds.Height > 0).ToList();

    /// <summary>The bar's whole dock, its grip and header included.</summary>
    private Rect DockRect(ButtonBarView view) => In(view.FindAncestorOfType<ToolDockControl>()!);

    private Rect ButtonsRect(ButtonBarView view) => Buttons(view).Select(b => In(b)).Aggregate((a, b) => a.Union(b));

    private static Border Grip(ButtonBarView view) =>
        view.FindAncestorOfType<ToolDockControl>()!.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("barGrip"));

    /// <summary>The tool header of the bar's dock (its title, ▾, pin and ×).</summary>
    private static Border Header(ButtonBarView view)
    {
        var chrome = view.FindAncestorOfType<ToolChromeControl>()!;
        return chrome.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Border" && b.TemplatedParent == chrome);
    }

    [AvaloniaFact]
    public void AHorizontalBar_IsAsTallAsItsButtons_WhateverTheWindowsHeight()
    {
        var tab = Open(height: 1200);
        var view = View(tab);
        var tall = DockRect(view).Height;
        Assert.InRange(tall, Buttons(view)[0].Bounds.Height, Buttons(view)[0].Bounds.Height + 10);
        Assert.True(DockRect(view).Contains(ButtonsRect(view)));

        // The output has the rest: nothing is left between them but the splitter, nor under the output.
        var output = In(_window!.ActiveView!.Document!);
        Assert.InRange(output.Top - DockRect(view).Bottom, 0, 5);
        Assert.InRange(In(_window.ActiveView).Bottom - output.Bottom, -1, 1);

        _window.Height = 500;
        Ui.Drain();
        Assert.Equal(tall, DockRect(view).Height, 1.0);
        output = In(_window.ActiveView!.Document!);
        Assert.InRange(In(_window.ActiveView).Bottom - output.Bottom, -1, 1);
        using var frame = _window.CaptureRenderedFrame();
        TestShots.Save(frame!, "button-bar-fits.png");
    }

    [AvaloniaTheory]
    [InlineData(3)]
    [InlineData(4)]
    public void AVerticalBar_IsAsWideAsItsButtons(int bar)
    {
        var tab = Open(bar: bar, width: 1600, height: 700);
        var view = View(tab, bar);
        var widest = Buttons(view).Max(b => b.Bounds.Width);
        Assert.InRange(DockRect(view).Width, widest, widest + 20);
        Assert.True(DockRect(view).Contains(ButtonsRect(view)));
        using var frame = _window!.CaptureRenderedFrame();
        TestShots.Save(frame!, $"button-bar-vertical-{bar}.png");
    }

    [AvaloniaFact]
    public void ABar_GrowsAndShrinksWithItsRowsOfButtons()
    {
        var tab = Open(count: 16, width: 1800, height: 900);
        var view = View(tab);
        var one = DockRect(view).Height;
        _window!.Width = 800; // the buttons wrap
        Ui.Drain();
        Assert.True(Buttons(view).Select(b => In(b).Top).Distinct().Count() > 1);
        Assert.True(DockRect(view).Height > one + 15, $"{one} → {DockRect(view).Height}");
        Assert.True(DockRect(view).Contains(ButtonsRect(view)));
        _window.Width = 1800;
        Ui.Drain();
        Assert.Equal(one, DockRect(view).Height, 1.0);

        // Taller buttons make the bar taller while they are.
        _vm.Prefs.Set("DefButtonHeight", tab.Session!.Profile, "60");
        Ui.Drain();
        Assert.Equal(60, Buttons(view)[0].Bounds.Height);
        Assert.InRange(DockRect(view).Height, 60, 70);
        Assert.True(DockRect(view).Contains(ButtonsRect(view)));
        _vm.Prefs.Set("DefButtonHeight", tab.Session.Profile, "0");
        Ui.Drain();
        Assert.Equal(one, DockRect(view).Height, 1.0);
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(3)]
    public void PointingAtABar_CoversNoneOfItsButtons(int bar)
    {
        var tab = Open(bar: bar);
        var view = View(tab, bar);
        var before = DockRect(view);
        foreach (var button in Buttons(view))
        {
            var rect = In(button);
            foreach (var at in new[] { rect.Center, rect.TopLeft + new Point(3, 3), rect.BottomRight - new Point(3, 3) })
            {
                _window!.MouseMove(at);
                Ui.Drain();
                var hit = Assert.IsAssignableFrom<Visual>(_window!.InputHitTest(at));
                Assert.Same(button, hit.FindAncestorOfType<ButtonControl>(includeSelf: true));
            }
        }
        Assert.Equal(before, DockRect(view));
        using var frame = _window!.CaptureRenderedFrame();
        TestShots.Save(frame!, $"button-bar-hover-{bar}.png");
    }

    [AvaloniaFact]
    public void ALayoutSavedWithATallBar_LoadsWithTheBarFittingItsButtons()
    {
        var tab = Open();
        const string saved = """
            { "version": 1, "root": { "type": "split", "id": "main", "orientation": "horizontal", "children": [
              { "type": "split", "id": "center", "orientation": "vertical", "children": [
                { "type": "tools", "id": "dock.top", "alignment": "top", "proportion": 0.25, "items": [ { "id": "window:chat", "name": "chat" } ] },
                { "type": "tools", "id": "dock.buttons", "alignment": "top", "proportion": 0.15, "items": [ { "id": "buttons" } ] },
                { "type": "documents", "id": "documents", "proportion": 0.6, "items": [ { "id": "output" } ] } ] } ] } }
            """;
        var state = LayoutSerializer.Deserialize(saved)!;
        tab.Layout.Restore(state, mapOpen: false);
        Ui.Drain();
        Assert.True(tab.Layout.IsOpen(tab.Layout.ButtonBar));
        var view = View(tab);
        Assert.InRange(DockRect(view).Height, 1, Buttons(view)[0].Bounds.Height + 10);

        // The panes around it share what it gave up, as they were shared (0.25 : 0.6), with no gap.
        var chat = In(_window!.ActiveView!.ToolView(tab.Layout.WindowTool(tab.FindNamedWindow("chat")!)!)!.FindAncestorOfType<ToolDockControl>()!);
        var output = In(_window.ActiveView.Document!);
        Assert.InRange(chat.Height / output.Height, 0.40, 0.44);
        Assert.InRange(DockRect(view).Top - chat.Bottom, 0, 5);
        Assert.InRange(output.Top - DockRect(view).Bottom, 0, 5);
        Assert.InRange(In(_window.ActiveView).Bottom - output.Bottom, -1, 1);

        // Either splitter beside the bar moves the border between the panes around it; the bar keeps its height.
        var height = DockRect(view).Height;
        foreach (var splitter in _window.GetVisualDescendants().OfType<ProportionalStackPanelSplitter>().Where(s => s.IsEffectivelyVisible).ToList())
        {
            chat = In(_window.ActiveView.ToolView(tab.Layout.WindowTool(tab.FindNamedWindow("chat")!)!)!.FindAncestorOfType<ToolDockControl>()!);
            var at = In(splitter).Center;
            _window.MouseDown(at, MouseButton.Left);
            _window.MouseMove(at + new Point(0, 20));
            _window.MouseMove(at + new Point(0, 60));
            _window.MouseUp(at + new Point(0, 60), MouseButton.Left);
            Ui.Drain();
            var moved = In(_window.ActiveView.ToolView(tab.Layout.WindowTool(tab.FindNamedWindow("chat")!)!)!.FindAncestorOfType<ToolDockControl>()!);
            Assert.Equal(chat.Height + 60, moved.Height, 2.0);
            Assert.Equal(height, DockRect(view).Height, 1.0);
            Assert.InRange(In(_window.ActiveView).Bottom - In(_window.ActiveView.Document!).Bottom, -1, 1);
        }
        using var frame = _window.CaptureRenderedFrame();
        TestShots.Save(frame!, "button-bar-between-panes.png");
    }

    [AvaloniaFact]
    public void TheGrip_HasTheToolsMenu_AndFloatingDockingAndClosingWork()
    {
        var tab = Open();
        var layout = tab.Layout;
        var view = View(tab);
        var grip = Grip(view);
        Assert.True(grip.IsEffectivelyVisible);
        Assert.True(In(grip).Right <= ButtonsRect(view).Left);
        var menu = Assert.IsType<MenuFlyout>(grip.ContextFlyout);
        Assert.Equal(["Float", "Dock", "Dock At", "Auto Hide", "Transparency", "Close"],
            menu.Items.OfType<Avalonia.Controls.MenuItem>().Select(i => (string)i.Header!));
        var fits = DockRect(view).Height;

        // Floating: the window has the tool's header, not the grip.
        layout.Float(layout.ButtonBar);
        Ui.Drain();
        Assert.True(layout.IsFloating(layout.ButtonBar));
        var host = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.ButtonBar)!.Host);
        var floating = host.GetVisualDescendants().OfType<ButtonBarView>().Single();
        Assert.False(Grip(floating).IsEffectivelyVisible);
        Assert.True(Header(floating).IsEffectivelyVisible);

        layout.DockAll();
        Ui.Drain();
        Assert.False(layout.IsFloating(layout.ButtonBar));
        Assert.Equal(fits, DockRect(View(tab)).Height, 1.0);
        Assert.True(Grip(View(tab)).IsEffectivelyVisible);

        layout.Factory.CloseDockable(layout.ButtonBar);
        Ui.Drain();
        Assert.False(layout.IsOpen(layout.ButtonBar));
        layout.Show(layout.ButtonBar);
        Ui.Drain();
        Assert.Equal(fits, DockRect(View(tab)).Height, 1.0);
    }

    /// <summary>
    /// Dock starts a drag from the topmost drag area under the press, with the dock it belongs to (its drags cannot be
    /// played headlessly): the grip is one, as the headers of the other tools are.
    /// </summary>
    [AvaloniaFact]
    public void TheGrip_IsWhereDockDragsTheBarFrom()
    {
        var tab = Open();
        var grip = Grip(View(tab));
        _window!.CaptureRenderedFrame()?.Dispose(); // hit testing goes by what was last rendered
        var area = _window!.GetVisualsAt(In(grip).Center).OfType<Control>().First(DockProperties.GetIsDragArea);
        Assert.Same(grip, area);
        Assert.True(DockProperties.GetIsDragEnabled(area));
        Assert.Same(tab.Layout.ButtonBar.Owner, area.DataContext);
    }

    [AvaloniaFact]
    public void ABarTabbedWithAnotherTool_IsAnOrdinaryPane()
    {
        var tab = Open();
        tab.WindowText("chat", null);
        Ui.Drain();
        var layout = tab.Layout;
        var chat = layout.WindowTool(tab.FindNamedWindow("chat")!)!;
        var bars = Assert.IsAssignableFrom<IToolDock>(layout.ButtonBar.Owner);
        var fits = DockRect(View(tab)).Height;
        layout.Factory.MoveDockable((IDock)chat.Owner!, bars, chat, null);
        layout.Activate(layout.ButtonBar);
        Ui.Drain();
        var view = View(tab);
        Assert.True(DockRect(view).Height > fits + 50, $"{fits} → {DockRect(view).Height}");
        Assert.False(Grip(view).IsEffectivelyVisible);
        // Its header is above the buttons, pointed at or not.
        _window!.MouseMove(In(Buttons(view)[0]).Center);
        Ui.Drain();
        var header = Header(view);
        Assert.True(header.IsEffectivelyVisible);
        Assert.True(In(header).Bottom <= ButtonsRect(view).Top);

        // On its own again it fits its buttons.
        layout.Factory.CloseDockable(chat);
        Ui.Drain();
        Assert.Equal(fits, DockRect(View(tab)).Height, 1.0);
    }

    /// <summary>However many buttons there are, half of the split stays for the output.</summary>
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(3)]
    public void ABarOfHugeButtons_LeavesTheOutputHalfOfTheRoom(int bar)
    {
        var tab = Open(count: bar == 1 ? 60 : 3, bar: bar, width: 900, height: 600);
        _vm.Prefs.Set(bar == 1 ? "DefButtonHeight" : "DefButtonWidth", tab.Session!.Profile, bar == 1 ? "80" : "1500");
        Ui.Drain();
        var dock = DockRect(View(tab, bar));
        var output = In(_window!.ActiveView!.Document!);
        var (bars, rest) = bar == 1 ? (dock.Height, output.Height) : (dock.Width, output.Width);
        Assert.InRange(bars / (bars + rest), 0.48, 0.505);
    }

    [AvaloniaFact]
    public void TheSplitterOfABarAtTheEdge_ResizesNothing()
    {
        var tab = Open();
        var view = View(tab);
        var (bar, output) = (DockRect(view), In(_window!.ActiveView!.Document!));
        var splitter = _window.GetVisualDescendants().OfType<ProportionalStackPanelSplitter>()
            .Single(s => s.IsEffectivelyVisible && In(s).Top >= bar.Bottom - 1 && In(s).Bottom <= output.Top + 1);
        Assert.Same(Cursor.Default, splitter.Cursor); // nor says it would
        Drag(In(splitter).Center, new Point(0, 80));
        Assert.Equal(bar, DockRect(view));
        Assert.Equal(output, In(_window.ActiveView.Document!));
    }

    [AvaloniaFact]
    public void ABarDownASideBetweenPanes_KeepsItsWidthWhenEitherSplitterMovesThem()
    {
        var tab = Open(bar: 3, width: 1400, height: 700);
        tab.Layout.Restore(LayoutSerializer.Deserialize("""
            { "version": 1, "root": { "type": "split", "id": "main", "orientation": "horizontal", "children": [
              { "type": "tools", "id": "dock.left", "alignment": "left", "proportion": 0.25, "items": [ { "id": "window:chat", "name": "chat" } ] },
              { "type": "tools", "id": "dock.buttons3", "alignment": "left", "proportion": 0.3, "items": [ { "id": "buttons3" } ] },
              { "type": "documents", "id": "documents", "proportion": 0.45, "items": [ { "id": "output" } ] } ] } }
            """)!, mapOpen: false);
        Ui.Drain();
        var view = View(tab, 3);
        var width = DockRect(view).Width;
        var widest = Buttons(view).Max(b => b.Bounds.Width);
        Assert.InRange(width, widest, widest + 20);
        var splitters = _window!.GetVisualDescendants().OfType<ProportionalStackPanelSplitter>().Where(s => s.IsEffectivelyVisible).ToList();
        Assert.Equal(2, splitters.Count);
        Assert.All(splitters, s => Assert.NotSame(Cursor.Default, s.Cursor));
        foreach (var splitter in splitters)
        {
            var (chat, output) = (ChatRect(tab), In(_window!.ActiveView!.Document!));
            Drag(In(splitter).Center, new Point(70, 0));
            Assert.Equal(chat.Width + 70, ChatRect(tab).Width, 2.0);
            Assert.Equal(output.Width - 70, In(_window.ActiveView.Document!).Width, 2.0);
            Assert.Equal(width, DockRect(view).Width, 1.0);
        }
    }

    /// <summary>The panes around a bar are found again as they were left, in a window of the same size and of another.</summary>
    [AvaloniaFact]
    public void ALayoutSavedWithBars_LoadsAsItWas()
    {
        var tab = Open();
        tab.WindowText("chat", null);
        Ui.Drain();
        tab.Layout.DockAt(tab.Layout.WindowTool(tab.FindNamedWindow("chat")!)!, DockIds.Bottom);
        Ui.Drain();
        var gap = new Rect(ChatRect(tab).TopLeft - new Point(0, 4), new Size(200, 4));
        Drag(gap.Center, new Point(0, -90));
        var (bar, chat, output) = (DockRect(View(tab)), ChatRect(tab), In(_window!.ActiveView!.Document!));
        var saved = LayoutSerializer.Serialize(tab.Layout.Capture());

        // Something else in between.
        Drag(new Rect(ChatRect(tab).TopLeft - new Point(0, 4), new Size(200, 4)).Center, new Point(0, 150));
        Assert.NotEqual(chat, ChatRect(tab));
        tab.Layout.Factory.CloseDockable(tab.Layout.ButtonBar);
        Ui.Drain();

        for (var again = 0; again < 3; again++) // saved and loaded over and over, nothing creeps
        {
            tab.Layout.Restore(LayoutSerializer.Deserialize(saved)!, mapOpen: false);
            Ui.Drain();
            Same(bar, DockRect(View(tab)));
            Same(chat, ChatRect(tab));
            Same(output, In(_window.ActiveView!.Document!));
            saved = LayoutSerializer.Serialize(tab.Layout.Capture());
        }

        _window.Height = 700;
        Ui.Drain();
        Assert.Equal(bar.Height, DockRect(View(tab)).Height, 1.0);
        Assert.Equal(chat.Height / output.Height, ChatRect(tab).Height / In(_window.ActiveView!.Document!).Height, 0.02);

        static void Same(Rect expected, Rect actual)
        {
            Assert.Equal(expected.Top, actual.Top, 1.5);
            Assert.Equal(expected.Bottom, actual.Bottom, 1.5);
        }
    }

    [AvaloniaFact]
    public void ABarMovedToAnotherEdge_FitsItsButtonsThere()
    {
        var tab = Open(bar: 2, width: 1400, height: 900);
        var view = View(tab, 2);
        var height = DockRect(view).Height;
        Assert.InRange(height, Buttons(view)[0].Bounds.Height, Buttons(view)[0].Bounds.Height + 10);
        _vm.Prefs.Set("Toolbar2", tab.Session!.Profile, "right");
        Ui.Drain();
        view = View(tab, 2);
        var widest = Buttons(view).Max(b => b.Bounds.Width);
        Assert.InRange(DockRect(view).Width, widest, widest + 20);
        Assert.True(DockRect(view).Height > 400);
        Assert.InRange(In(_window!.ActiveView!).Right - DockRect(view).Right, -1, 1);
        _vm.Prefs.Set("Toolbar2", tab.Session.Profile, "bottom");
        Ui.Drain();
        Assert.Equal(height, DockRect(View(tab, 2)).Height, 1.0);
    }

    private Rect ChatRect(SessionViewModel tab) =>
        In(_window!.ActiveView!.ToolView(tab.Layout.WindowTool(tab.FindNamedWindow("chat")!)!)!.FindAncestorOfType<ToolDockControl>()!);

    private void Drag(Point from, Point by)
    {
        using (_window!.CaptureRenderedFrame()) { } // hit testing goes by what was last rendered
        _window!.MouseDown(from, MouseButton.Left);
        _window!.MouseMove(from + by / 4);
        _window!.MouseMove(from + by);
        _window!.MouseUp(from + by, MouseButton.Left);
        Ui.Drain();
    }
}
