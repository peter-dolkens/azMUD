using AzMud.App.Controls;
using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Scripting;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>Countdowns: their gauges on the bars, over the output and in windows, the editor, #COUNTDOWN and %countdown.</summary>
public class CountdownTests
{
    [Theory]
    [InlineData("90", 90)]
    [InlineData("1:30", 90)]
    [InlineData("120", 120)]
    [InlineData("00:02:00", 120)]
    [InlineData("60:00", 3600)]
    [InlineData("1:00:00", 3600)]
    [InlineData("60m", 3600)]
    [InlineData("1h 30m", 5400)]
    [InlineData("2 minutes", 120)]
    [InlineData("0.5h", 1800)]
    public void Duration_Reads(string text, int seconds)
    {
        Assert.True(CountdownDuration.TryParse(text, out var duration));
        Assert.Equal(seconds, duration.TotalSeconds);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("soon")]
    [InlineData("1:2:3:4")]
    [InlineData("5 parsecs")]
    [InlineData("99999999999999")]
    public void Duration_Refuses(string text) => Assert.False(CountdownDuration.TryParse(text, out _));

    [Theory]
    [InlineData(59.2, "01:00")]
    [InlineData(3600, "1:00:00")]
    [InlineData(0, "00:00")]
    [InlineData(90061, "1d 01:01:01")]
    public void Duration_Formats(double seconds, string text) => Assert.Equal(text, CountdownDuration.Format(TimeSpan.FromSeconds(seconds)));

    private static async Task<(SessionViewModel Tab, Func<TimeSpan, DateTimeOffset> Advance)> Open(TransportHarness h)
    {
        var tab = await h.ConnectAsync("One");
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        tab.CountdownClock = () => now;
        return (tab, by =>
        {
            now += by;
            tab.TickCountdowns();
            Ui.Drain();
            return now;
        });
    }

    private static string Var(SessionViewModel tab, string name) => tab.ExpandCaption("@" + name);

    private static void Run(SessionViewModel tab, string script)
    {
        tab.ExecuteCommands(script);
        Ui.Drain();
    }

    [AvaloniaFact]
    public async Task Command_StartsAGaugeOnTheStatusBar_AndRunsTheActionOnce()
    {
        await using var h = TransportHarness.Create();
        var (tab, advance) = await Open(h);
        Run(tab, "#COUNTDOWN {Buff} {60:00} {#ADD fired 1}");
        Assert.Empty(tab.NamedWindows); // no window of its own
        var timer = Assert.Single(tab.StatusStrip.Countdowns);
        Assert.True(tab.HasStatusStrip);
        Assert.Equal("1:00:00", timer.TimeText);
        advance(TimeSpan.FromMinutes(59.5));
        Assert.Equal("00:30", timer.TimeText);
        Run(tab, "#VAR left %countdown(buff);#VAR none %countdown(nothing)");
        Assert.Equal("30", Var(tab, "left"));
        Assert.Equal("-1", Var(tab, "none"));
        advance(TimeSpan.FromSeconds(31));
        advance(TimeSpan.FromSeconds(31));
        Assert.True(timer.IsDone);
        Assert.Equal("Done", timer.TimeText);
        Assert.Equal("1", Var(tab, "fired"));
        Run(tab, "#COUNTDOWN Buff"); // again: from the full duration, with the same action
        Assert.Equal("1:00:00", timer.TimeText);
        Assert.Single(tab.Countdowns);
    }

    [AvaloniaFact]
    public async Task Command_ControlsThem_AndTakesVariables()
    {
        await using var h = TransportHarness.Create();
        var (tab, advance) = await Open(h);
        Run(tab, "#VAR BuffTime 2:00;#VAR mins 5");
        Run(tab, "#COUNTDOWN Buff @BuffTime");
        var timer = tab.FindCountdown("buff")!;
        Assert.Equal("02:00", timer.TimeText);
        advance(TimeSpan.FromSeconds(30));
        Run(tab, "#COUNTDOWN Buff pause");
        advance(TimeSpan.FromSeconds(30));
        Assert.Equal("01:30", timer.TimeText);
        Run(tab, "#COUNTDOWN Buff resume");
        advance(TimeSpan.FromSeconds(10));
        Assert.Equal("01:20", timer.TimeText);
        Run(tab, "#COUNTDOWN Buff reset");
        Assert.True(timer.IsRunning);
        Assert.Equal("02:00", timer.TimeText);
        Run(tab, "#CALL %countdown(Buff,45)");
        Assert.Equal("00:45", timer.TimeText);
        Run(tab, "#COUNTDOWN Buff stop");
        Assert.Equal(CountdownState.Stopped, timer.State);
        Assert.Equal("02:00", timer.TimeText);
        Run(tab, "#COUNTDOWN Food {@mins*60} {} {CHAT}");
        Assert.Equal("05:00", Assert.Single(tab.FindNamedWindow("CHAT")!.Timers).TimeText);
        Run(tab, "#COUNTDOWN Food delete");
        Assert.Null(tab.FindCountdown("Food"));
        Assert.Empty(tab.FindNamedWindow("CHAT")!.Timers);
        Run(tab, "#COUNTDOWN Food start;#COUNTDOWN Food soonish"); // errors, no timer
        Assert.Null(tab.FindCountdown("Food"));
    }

    [AvaloniaFact]
    public async Task CmudsOwnCommands_HoldAndRemoveThem_AndTheTickTimerStays()
    {
        await using var h = TransportHarness.Create();
        var (tab, advance) = await Open(h);
        Run(tab, "#COUNTDOWN {Ice Shield} 00:02:00 {#ADD fired 1}");
        Run(tab, "#COUNTDOWN Food 120");
        var shield = tab.FindCountdown("Ice Shield")!;
        Assert.Equal("02:00", shield.TimeText);
        Assert.Equal("02:00", tab.FindCountdown("Food")!.TimeText);
        advance(TimeSpan.FromSeconds(20));
        Run(tab, "#SUSPEND {Ice Shield}");
        Assert.True(shield.IsPaused);
        Assert.Equal("01:40", shield.TimeText);
        Run(tab, "#RESUME {Ice Shield}");
        Assert.True(shield.IsRunning);
        Run(tab, "#COUNTDOWN {ice shield} reset");
        Assert.Equal("02:00", shield.TimeText);
        Run(tab, "#COUNTDOWN {Ice Shield} stop");
        Assert.Equal(CountdownState.Stopped, shield.State);
        Run(tab, "#RESUME {Ice Shield}"); // only goes on with a held one
        Assert.Equal(CountdownState.Stopped, shield.State);
        Run(tab, "#UNCOUNTDOWN Food;#UNCOUNTDOWN Food;#COUNTDOWN Bad never;#COUNTDOWN Nobody pause");
        Assert.Same(shield, Assert.Single(tab.Countdowns));
        Run(tab, "#TIMER 1");
        Assert.Single(tab.Countdowns);
        Run(tab, "#COUNTDOWN {Ice Shield} start");
        advance(TimeSpan.FromSeconds(121));
        Assert.Equal("1", Var(tab, "fired"));
    }

    [AvaloniaFact]
    public async Task HelpExamples_Work()
    {
        await using var h = TransportHarness.Create();
        var (tab, advance) = await Open(h);
        Run(tab, "#ALIAS bash {#IF (%countdown(Bash) > 0) {#ADD waits 1} {~bash;#COUNTDOWN Bash 30}}");
        Run(tab, "bash");
        await h.WaitSent(tab, "bash\r\n");
        Assert.Equal("00:30", tab.FindCountdown("Bash")!.TimeText);
        Run(tab, "bash");
        Assert.Equal("1", Var(tab, "waits"));
        Run(tab, "#CALL %countdown(Bash, %eval(%countdown(Bash) + 30))");
        Assert.Equal("01:00", tab.FindCountdown("Bash")!.TimeText);
        Run(tab, "#TRIGGER {^A shimmering shield surrounds you} {#COUNTDOWN {Shield} {00:02:00} {#ADD down 1}}");
        Run(tab, "#TRIGGER {^Your shield shatters} {#UNCOUNTDOWN Shield}");
        h.ServerSend(tab, "A shimmering shield surrounds you.\r\n");
        await Ui.WaitUntil(() => tab.FindCountdown("Shield") is not null);
        h.ServerSend(tab, "Your shield shatters!\r\n");
        await Ui.WaitUntil(() => tab.FindCountdown("Shield") is null);
        Run(tab, "#VAR ShieldTime 2:30;#COUNTDOWN Shield @ShieldTime");
        Assert.Equal("02:30", tab.FindCountdown("Shield")!.TimeText);
        Run(tab, "#COUNTDOWN {Potion} {5m} {#ADD worn 1;#UNCOUNTDOWN Potion}");
        advance(TimeSpan.FromMinutes(5));
        Assert.Equal("1", Var(tab, "worn"));
        Assert.Null(tab.FindCountdown("Potion"));
    }

    private static MainWindow Show(TransportHarness h)
    {
        var main = new MainWindow { DataContext = h.ViewModel, Width = 1300, Height = 800 };
        main.Show();
        return main;
    }

    private static CountdownView Gauge(Window window, string name) =>
        window.GetVisualDescendants().OfType<CountdownView>().Single(v => v.DataContext is CountdownViewModel t && t.Name == name && v.IsEffectivelyVisible);

    private static Point Middle(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static void Click(Window window, Control control, MouseButton button = MouseButton.Left)
    {
        var at = Middle(control, window);
        window.MouseMove(at);
        window.MouseDown(at, button);
        window.MouseUp(at, button);
        Ui.Drain();
    }

    private static void Drag(Window window, Control control, Point to)
    {
        var from = Middle(control, window);
        window.MouseMove(from);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + new Point(10, 10));
        window.MouseMove(to);
        window.MouseUp(to, MouseButton.Left);
        Ui.Drain();
    }

    [AvaloniaFact]
    public async Task Place_IsTheStatusBar_AButtonBar_OverTheOutput_OrAWindow()
    {
        await using var h = TransportHarness.Create();
        var main = Show(h);
        var (tab, advance) = await Open(h);
        Run(tab, "#BUTTON look {Look} {look}");
        Run(tab, "#COUNTDOWN Shield 2m;#COUNTDOWN Haste 90 {} 1;#COUNTDOWN Bless 5:00 {} 2 120 3;#COUNTDOWN Stone 2m {} 0 10 200;#COUNTDOWN Food 30m {} {Chat}");
        advance(TimeSpan.FromSeconds(60));
        Assert.Equal(["Shield"], tab.StatusStrip.Countdowns.Select(t => t.Name));
        Assert.Equal(["Haste"], tab.ButtonBars[0].AllItems.OfType<CountdownViewModel>().Select(t => t.Name));
        Assert.Equal("Look", tab.ButtonBars[0].AllItems.OfType<ButtonBarItemViewModel>().Single().Caption);
        Assert.Equal(["Food"], tab.FindNamedWindow("Chat")!.Timers.Select(t => t.Name));
        var output = main.GetVisualDescendants().OfType<OutputDocumentView>().Single().Output;
        Assert.Equal(new Point(10, 200), Gauge(main, "Stone").TranslatePoint(default, output)!.Value);
        var bless = Gauge(main, "Bless");
        Assert.Equal(new Point(120, 3), bless.TranslatePoint(default, bless.FindAncestorOfType<ButtonBarView>()!.PositionSurface)!.Value);
        Assert.NotNull(Gauge(main, "Shield").FindAncestorOfType<StatusStripView>());
        Assert.Equal(0.5, Gauge(main, "Shield").GetVisualDescendants().OfType<CountdownFill>().Single().Share, 0.01); // it empties
        foreach (var name in new[] { "Shield", "Haste", "Bless", "Stone" }) // as gauges are
            Assert.Equal(new Size(140, 18), Gauge(main, name).GetVisualDescendants().OfType<CountdownFill>().Single().Bounds.Size);
        using (var shot = main.CaptureRenderedFrame()) TestShots.Save(shot!, "countdowns-places.png");

        Run(tab, "#COUNTDOWN Shield pause;#COUNTDOWN Bless stop;#COUNTDOWN {Blessing of the northern winds} 1:00:00 {} 0 200 200");
        advance(TimeSpan.FromSeconds(40));
        Assert.Equal("Done", tab.FindCountdown("Haste")!.TimeText);
        var wide = Gauge(main, "Blessing of the northern winds");
        Assert.True(wide.Bounds.Width > 160); // room for all of it
        Assert.True(wide.GetVisualDescendants().OfType<TimerFace>().Single() is { } face && face.Bounds.Width >= face.Children[0].DesiredSize.Width + face.Children[2].DesiredSize.Width);
        using (var shot = main.CaptureRenderedFrame()) TestShots.Save(shot!, "countdowns-states.png");

        Run(tab, "#COUNTDOWN Shield 2m"); // no place: it stays
        Assert.Single(tab.StatusStrip.Countdowns);
        Run(tab, "#COUNTDOWN Shield 2m {} 3"); // another: it moves
        Assert.Empty(tab.StatusStrip.Countdowns);
        Assert.False(tab.HasStatusStrip);
        Assert.Single(tab.ButtonBars[2].AllItems);
        Run(tab, "#COUNTDOWN Food 30m {} statusbar");
        Assert.Empty(tab.FindNamedWindow("Chat")!.Timers);
        Assert.Equal(["Food"], tab.StatusStrip.Countdowns.Select(t => t.Name));
        Run(tab, "#BUTTON rest {Rest} {rest}"); // the bars are built again: the countdowns stay on them
        Assert.Equal(["Haste"], tab.ButtonBars[0].AllItems.OfType<CountdownViewModel>().Select(t => t.Name));
        Run(tab, "#UNCOUNTDOWN Shield;#UNCOUNTDOWN Stone;#UNCOUNTDOWN Haste;#UNCOUNTDOWN Blessing of the northern winds");
        Assert.False(tab.ButtonBars[2].HasButtons);
        Assert.False(tab.FloatingButtons.HasButtons);
        Assert.Empty(tab.ButtonBars[0].AllItems.OfType<CountdownViewModel>());
        main.Close();
    }

    [AvaloniaTheory]
    [InlineData("#COUNTDOWN Shield 2m")]
    [InlineData("#COUNTDOWN Shield 2m {} 1")]
    [InlineData("#COUNTDOWN Shield 2m {} 0 50 60")]
    [InlineData("#COUNTDOWN Shield 2m {} {Buffs}")]
    public async Task AClick_PausesAndGoesOn_AndTheMenuDoesTheRest(string script)
    {
        await using var h = TransportHarness.Create();
        var main = Show(h);
        using var errors = new BindingErrors();
        var (tab, advance) = await Open(h);
        Run(tab, script);
        var timer = tab.Countdowns[0];
        advance(TimeSpan.FromSeconds(30));
        Click(main, Gauge(main, "Shield"));
        Assert.True(timer.IsPaused);
        Assert.Contains("resume", timer.Hint);
        Click(main, Gauge(main, "Shield"));
        Assert.True(timer.IsRunning);
        Assert.Equal("01:30", timer.TimeText);
        Click(main, Gauge(main, "Shield"), MouseButton.Right);
        Assert.True(timer.IsRunning); // only the menu
        var menu = Gauge(main, "Shield").GetVisualDescendants().OfType<Button>().Single().ContextMenu!;
        Assert.True(menu.IsOpen);
        var items = menu.Items.OfType<MenuItem>().ToDictionary(i => (string)i.Header!, i => i.Command!);
        Assert.Equal(["Start", "Pause", "Stop", "Reset", "Edit…", "Delete"], items.Keys);
        Assert.False(items["Start"].CanExecute(null));
        items["Reset"].Execute(null);
        Assert.Equal("02:00", timer.TimeText);
        items["Stop"].Execute(null);
        Assert.Equal(CountdownState.Stopped, timer.State);
        items["Edit…"].Execute(null);
        Assert.Same(timer, h.Windows.TimersEditors[^1].Selected);
        menu.Close();
        items["Delete"].Execute(null);
        Ui.Drain();
        Assert.Empty(tab.Countdowns);
        Assert.Empty(main.GetVisualDescendants().OfType<CountdownView>());
        Assert.True(errors.Errors.Count == 0, string.Join("\n", errors.Errors));
        main.Close();
    }

    [AvaloniaFact]
    public async Task Unlocked_ItIsDraggedAsAButtonIs()
    {
        await using var h = TransportHarness.Create();
        var main = Show(h);
        var (tab, _) = await Open(h);
        Run(tab, "#BUTTON look {Look} {look};#COUNTDOWN Shield 2m {} 1");
        var timer = tab.Countdowns[0];
        var output = main.GetVisualDescendants().OfType<OutputDocumentView>().Single().Output;
        var over = output.TranslatePoint(new Point(300, 150), main)!.Value;
        Drag(main, Gauge(main, "Shield"), over); // locked, as azMUD starts
        Assert.Equal(new CountdownPlace(1), timer.Place);
        h.ViewModel.ToggleLockButtonsCommand.Execute(null);
        Ui.Drain();
        var running = timer.State;
        Click(main, Gauge(main, "Shield"));
        Assert.Equal(running, timer.State); // unlocked, a click does not reach it
        Drag(main, Gauge(main, "Shield"), over);
        Assert.Equal(0, timer.Place.Bar);
        Assert.Contains("over the output", tab.StatusText);
        var gauge = Gauge(main, "Shield");
        Assert.InRange(Middle(gauge, main).X, over.X - 1, over.X + 1);
        Assert.InRange(Middle(gauge, main).Y, over.Y - 1, over.Y + 1);
        var bar = main.GetVisualDescendants().OfType<ButtonBarView>().Single(b => b.DataContext == tab.ButtonBars[0] && b.IsEffectivelyVisible);
        Drag(main, gauge, bar.TranslatePoint(new Point(300, bar.Bounds.Height / 2), main)!.Value);
        Assert.Equal(1, timer.Place.Bar);
        Assert.False(timer.IsAutoPosition);
        main.Close();
    }

    [AvaloniaFact]
    public async Task Editor_MakesOne_AndMovesIt()
    {
        await using var h = TransportHarness.Create();
        var main = Show(h);
        var (tab, _) = await Open(h);
        Ui.Drain();
        main.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "CountdownsButton").Command!.Execute(null);
        var editor = Assert.Single(h.Windows.TimersEditors);
        editor.SaveCommand.Execute(null);
        Assert.Contains("name", editor.Message);
        editor.Name = "Shield";
        editor.Duration = "nonsense";
        editor.SaveCommand.Execute(null);
        Assert.Empty(tab.Countdowns);
        editor.Duration = "60m";
        editor.Action = "#ADD fired 1";
        editor.SaveAndStartCommand.Execute(null);
        Ui.Drain();
        var timer = Assert.Single(tab.StatusStrip.Countdowns);
        Assert.True(timer.IsRunning);

        using var errors = new BindingErrors();
        var dialog = new TimersWindow { DataContext = editor };
        dialog.Show();
        void Shot(string name) { Ui.Drain(); using var shot = dialog.CaptureRenderedFrame(); TestShots.Save(shot!, name); }
        Shot("countdowns-editor.png");
        Assert.False(dialog.FindControl<TextBox>("WindowBox")!.IsEffectivelyVisible);
        Assert.False(dialog.FindControl<NumericUpDown>("LeftBox")!.IsEffectivelyVisible);
        dialog.FindControl<ComboBox>("PlaceBox")!.SelectedIndex = 2;
        Shot("countdowns-editor-bar.png");
        editor.SaveCommand.Execute(null);
        Assert.Equal(new CountdownPlace(2), timer.Place); // after the buttons there
        Assert.True(timer.IsRunning); // it runs on
        editor.Place = 5;
        editor.Left = 40;
        editor.SaveCommand.Execute(null);
        Assert.Equal(new CountdownPlace(0, "", 40, 0), timer.Place);
        dialog.FindControl<ComboBox>("PlaceBox")!.SelectedIndex = 6;
        Shot("countdowns-editor-window.png");
        Assert.True(dialog.FindControl<TextBox>("WindowBox")!.IsEffectivelyVisible);
        (editor.Window, editor.FontSize) = ("Buffs", 26);
        editor.SaveCommand.Execute(null);
        Assert.Same(timer, Assert.Single(tab.FindNamedWindow("Buffs")!.Timers));
        Assert.False(tab.FloatingButtons.HasButtons);
        Assert.Equal(26, tab.FindNamedWindow("Buffs")!.FontSize);
        editor.NewCommand.Execute(null);
        Assert.Equal((0, ""), (editor.Place, editor.Window));
        editor.Selected = timer;
        Assert.Equal((6, "Buffs", 26m), (editor.Place, editor.Window, editor.FontSize));
        dialog.Close();
        Assert.True(errors.Errors.Count == 0, string.Join("\n", errors.Errors));
        main.Close();
    }

    [AvaloniaFact]
    public async Task InAWindow_TheyShareIt_UntilItHasASizeOrText()
    {
        await using var h = TransportHarness.Create();
        var (tab, _) = await Open(h);
        Run(tab, "#COUNTDOWN Shield 1:00:30 {} {Buffs}");
        var model = tab.FindNamedWindow("Buffs")!;
        var view = new NamedWindowView { DataContext = model };
        var window = new Window { Width = 306, Height = 200, Content = view };
        window.Show();
        double[] Rows() => view.GetVisualDescendants().OfType<TimerFace>().Select(f => f.Bounds.Height).ToArray();
        void Shot(string name) { Ui.Drain(); using var shot = window.CaptureRenderedFrame(); TestShots.Save(shot!, name); }
        Shot("countdowns-1.png");
        var one = Assert.Single(Rows());
        Assert.InRange(view.GetVisualDescendants().OfType<TimerFace>().Single().Bounds.Width, 200, 300); // nearly the window's width
        (window.Width, window.Height) = (600, 400);
        Shot("countdowns-1-large.png");
        Assert.True(Rows()[0] > one * 1.5);
        (window.Width, window.Height) = (306, 200);
        Run(tab, "#COUNTDOWN {Stone Skin} 15m {} {Buffs}");
        Shot("countdowns-2.png");
        var shares = view.GetVisualDescendants().OfType<TimersPanel>().Single().Children.Select(c => c.Bounds).ToArray();
        Assert.Equal([100, 100], shares.Select(b => b.Height)); // half the window each, one under the other
        Assert.Equal([0, 100], shares.Select(b => b.Y));
        Run(tab, "#COUNTDOWN Food 5m {} {Buffs};#COUNTDOWN Invisibility 90 {} {Buffs}");
        Shot("countdowns-4.png");
        Assert.Equal(4, Rows().Length);
        Assert.All(Rows(), r => Assert.InRange(r, 10, 50));

        tab.SetNamedWindowFont("Buffs", "", 13); // a size of its own: exactly that
        Shot("countdowns-13.png");
        Assert.All(view.GetVisualDescendants().OfType<TimerFace>(), f => Assert.Equal(1, f.Scale));
        tab.SetNamedWindowFont("Buffs", "", 0);
        Run(tab, "#WINDOW Buffs {some text}");
        Shot("countdowns-text.png");
        Assert.True(view.Output.IsVisible);
        Assert.True(view.Output.Bounds.Height > 20);
        window.Close();
    }

    [AvaloniaFact]
    public async Task ClosingTheSession_TakesThemOffTheBars()
    {
        await using var h = TransportHarness.Create();
        var (tab, _) = await Open(h);
        Run(tab, "#COUNTDOWN Shield 2m;#COUNTDOWN Haste 2m {} 1;#COUNTDOWN Stone 2m {} 0 10 20");
        h.ViewModel.CloseSessionCommand.Execute(tab);
        Ui.Drain();
        Assert.Empty(tab.StatusStrip.Countdowns);
        Assert.False(tab.ButtonBars[0].HasButtons);
        Assert.False(tab.FloatingButtons.HasButtons);
    }

    [Theory]
    [InlineData("", null, null, "status bar")]
    [InlineData("StatusBar", null, null, "status bar")]
    [InlineData("3", null, null, "button bar 3")]
    [InlineData("0", null, null, "over the output")]
    [InlineData("0", 10d, 200d, "over the output at 10, 200")]
    [InlineData("2", null, 5d, "button bar 2 at 0, 5")]
    [InlineData("1", -5d, 1e9, "button bar 1 at 0, 10000")]
    [InlineData(" Chat ", null, null, "window Chat")]
    [InlineData("5", null, null, null)]
    [InlineData("-1", null, null, null)]
    [InlineData("Chat", 1d, 2d, null)]
    [InlineData("", 1d, 2d, null)]
    public void Place_Reads(string text, double? left, double? top, string? place)
    {
        Assert.Equal(place is not null, CountdownPlace.TryParse(text, left, top, out var read, out var error));
        if (place is null) Assert.NotEmpty(error);
        else Assert.Equal(place, read.ToString());
    }

    [Fact]
    public void Store_KeepsARunningTimer_AndOneThatRanOutIsDone()
    {
        var file = Path.Combine(Path.GetTempPath(), "azmud-timers-" + Guid.NewGuid().ToString("N"), CountdownStore.FileName);
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        CountdownViewModel Make(SavedCountdown? saved = null)
        {
            var t = new CountdownViewModel("Shield", "60:00", "#ECHO \"Shield\" {ready.}", new CountdownPlace(0, "", 10, 200),
                s => CountdownDuration.TryParse(s, out var d) ? d : null, () => now);
            if (saved is not null) t.Restore(saved);
            return t;
        }
        try
        {
            var timer = Make();
            timer.TryStart();
            now += TimeSpan.FromMinutes(20);
            CountdownStore.Save(file, [timer.Save()]);
            now += TimeSpan.FromMinutes(10);
            var saved = Assert.Single(CountdownStore.Load(file).Timers);
            Assert.Equal((timer.Action, timer.Place), (saved.Action, saved.Place));
            Assert.Equal("30:00", Make(saved).TimeText);
            now += TimeSpan.FromHours(2);
            var late = Make(saved);
            Assert.True(late.IsDone);
            Assert.False(late.Tick()); // no late action
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }
}
