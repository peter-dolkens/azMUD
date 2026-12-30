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
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>The Timers: the toolbar button and its editor, the rows in their window, #COUNTDOWN and %countdown.</summary>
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
    public async Task Command_StartsATimerInItsOwnWindow_AndRunsTheActionOnce()
    {
        await using var h = TransportHarness.Create();
        var (tab, advance) = await Open(h);
        Run(tab, "#COUNTDOWN {Buff} {60:00} {#ADD fired 1} {Timers}");
        var window = tab.FindNamedWindow("timers")!;
        var timer = Assert.Single(window.Timers);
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
    public async Task Command_PressesTheButtons_AndTakesVariables()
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
    public async Task TimerCommands_DoTheSame_AndTheTickTimerStays()
    {
        await using var h = TransportHarness.Create();
        var (tab, advance) = await Open(h);
        Run(tab, "#SETTIMER {Ice Shield} 00:02:00 {#ADD fired 1}");
        Run(tab, "#SETTIMER Food 120");
        var shield = tab.FindCountdown("Ice Shield")!;
        Assert.Equal("02:00", shield.TimeText);
        Assert.Equal("02:00", tab.FindCountdown("Food")!.TimeText);
        advance(TimeSpan.FromSeconds(20));
        Run(tab, "#PAUSETIMER Ice Shield");
        Assert.True(shield.IsPaused);
        Assert.Equal("01:40", shield.TimeText);
        Run(tab, "#STARTTIMER {Ice Shield}");
        Assert.True(shield.IsRunning);
        Run(tab, "#RESETTIMER {ice shield}");
        Assert.Equal("02:00", shield.TimeText);
        Run(tab, "#STOPTIMER {Ice Shield}");
        Assert.Equal(CountdownState.Stopped, shield.State);
        Run(tab, "#DELETETIMER Food;#DELETETIMER Food;#SETTIMER Bad never;#PAUSETIMER");
        Assert.Same(shield, Assert.Single(tab.Countdowns));
        Run(tab, "#TIMER 1");
        Assert.Single(tab.Countdowns);
        Run(tab, "#STARTTIMER {Ice Shield}");
        advance(TimeSpan.FromSeconds(121));
        Assert.Equal("1", Var(tab, "fired"));
    }

    [AvaloniaFact]
    public async Task HelpExamples_Work()
    {
        await using var h = TransportHarness.Create();
        var (tab, advance) = await Open(h);
        Run(tab, "#ALIAS bash {#IF (%countdown(Bash) > 0) {#ADD waits 1} {~bash;#SETTIMER Bash 30}}");
        Run(tab, "bash");
        await h.WaitSent(tab, "bash\r\n");
        Assert.Equal("00:30", tab.FindCountdown("Bash")!.TimeText);
        Run(tab, "bash");
        Assert.Equal("1", Var(tab, "waits"));
        Run(tab, "#CALL %countdown(Bash, %eval(%countdown(Bash) + 30))");
        Assert.Equal("01:00", tab.FindCountdown("Bash")!.TimeText);
        Run(tab, "#TRIGGER {^A shimmering shield surrounds you} {#SETTIMER {Shield} {00:02:00} {#ADD down 1}}");
        Run(tab, "#TRIGGER {^Your shield shatters} {#DELETETIMER Shield}");
        h.ServerSend(tab, "A shimmering shield surrounds you.\r\n");
        await Ui.WaitUntil(() => tab.FindCountdown("Shield") is not null);
        h.ServerSend(tab, "Your shield shatters!\r\n");
        await Ui.WaitUntil(() => tab.FindCountdown("Shield") is null);
        Run(tab, "#VAR ShieldTime 2:30;#SETTIMER Shield @ShieldTime");
        Assert.Equal("02:30", tab.FindCountdown("Shield")!.TimeText);
        Run(tab, "#SETTIMER {Potion} {5m} {#ADD worn 1;#DELETETIMER Potion}");
        advance(TimeSpan.FromMinutes(5));
        Assert.Equal("1", Var(tab, "worn"));
        Assert.Null(tab.FindCountdown("Potion"));
    }

    [AvaloniaFact]
    public async Task Editor_MakesATimer_WithTheWindowsFont_AndTheRowHasA12PixelStrip()
    {
        await using var h = TransportHarness.Create();
        var main = new MainWindow { DataContext = h.ViewModel, Width = 1300, Height = 800 };
        main.Show();
        var (tab, advance) = await Open(h);
        Ui.Drain();
        var button = main.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TimersButton");
        button.Command!.Execute(null);
        var editor = Assert.Single(h.Windows.TimersEditors);
        editor.SaveCommand.Execute(null);
        Assert.Contains("name", editor.Message);
        editor.Name = "Shield";
        editor.Duration = "nonsense";
        editor.SaveCommand.Execute(null);
        Assert.Empty(tab.Countdowns);
        editor.Duration = "60m";
        editor.Action = "#ADD fired 1";
        editor.FontSize = 26;
        editor.SaveAndStartCommand.Execute(null);
        Ui.Drain();
        var timer = Assert.Single(tab.Countdowns);
        Assert.True(timer.IsRunning);
        var window = tab.FindNamedWindow("Timers")!;
        Assert.Equal(26, window.FontSize);
        editor.NewCommand.Execute(null);
        (editor.Name, editor.Duration) = ("Stone Skin", "@BuffTime");
        editor.SaveCommand.Execute(null);
        Assert.Equal("@BuffTime", tab.FindCountdown("Stone Skin")!.TimeText);
        Run(tab, "#VAR BuffTime 90");
        tab.FindCountdown("Stone Skin")!.StartCommand.Execute(null);
        advance(TimeSpan.FromSeconds(1));

        var host = (Window)tab.Layout.WindowOf(tab.Layout.FindTool(AzMud.App.Docking.ToolIds.Window("Timers"))!)!.Host!;
        Assert.False(host.ShowActivated); // the keyboard stays in the command line
        Assert.True(host.Topmost);
        var output = main.GetVisualDescendants().OfType<OutputDocumentView>().Single().Output;
        var corner = output.PointToScreen(new Point(output.Bounds.Width, 0));
        Assert.Equal(corner.X - 2, host.Position.X + (int)host.Width);
        Assert.Equal(corner.Y + 2, host.Position.Y);
        var view = host.GetVisualDescendants().OfType<NamedWindowView>().Single(v => v.DataContext == window);
        var strips = view.GetVisualDescendants().OfType<StackPanel>().Where(p => p.Classes.Contains("timerStrip")).ToList();
        Assert.Equal(2, strips.Count);
        Assert.All(strips, s => Assert.Equal(12, s.Bounds.Height));
        Assert.Equal(6, strips[0].Children.Count);
        Assert.Equal(26, view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Shield").FontSize);
        Assert.Equal(26, view.Output.FontSize);
        using (var shot = main.CaptureRenderedFrame()) TestShots.Save(shot!, "timers-main.png");
        using (var shot = host.CaptureRenderedFrame()) TestShots.Save(shot!, "timers-float.png");
        var dialog = new TimersWindow { DataContext = editor };
        dialog.Show();
        Ui.Drain();
        using (var shot = dialog.CaptureRenderedFrame()) TestShots.Save(shot!, "timers-editor.png");
        dialog.Close();

        ((Button)strips[0].Children[1]).Command!.Execute(null);
        Assert.True(timer.IsPaused);
        ((Button)strips[0].Children[4]).Command!.Execute(null);
        Assert.Same(timer, h.Windows.TimersEditors[^1].Selected);

        window.CloseCommand.Execute(null); // the timers go on without their window; starting one opens it again
        Ui.Drain();
        Assert.Null(tab.FindNamedWindow("Timers"));
        timer.StartCommand.Execute(null);
        Assert.Equal(2, tab.FindNamedWindow("Timers")!.Timers.Count);
        Assert.Equal(26, tab.FindNamedWindow("Timers")!.FontSize);

        timer.DeleteCommand.Execute(null);
        Assert.Null(tab.FindCountdown("Shield"));
        Assert.Single(tab.FindNamedWindow("Timers")!.Timers);
        Assert.NotSame(timer, editor.Selected);
        main.Close();
    }

    [AvaloniaFact]
    public async Task PanelsMenu_ListsTheTimersWindow_OpenOrClosed()
    {
        await using var h = TransportHarness.Create();
        var main = new MainWindow { DataContext = h.ViewModel, Width = 1300, Height = 800 };
        main.Show();
        var (tab, _) = await Open(h);
        Assert.Equal(["Timers"], tab.ClosedTimerWindows());
        var id = AzMud.App.Docking.ToolIds.Window("Timers");
        h.ViewModel.TogglePanelCommand.Execute(id);
        Assert.NotNull(tab.FindNamedWindow("Timers"));
        Assert.Empty(tab.ClosedTimerWindows());
        Assert.True(tab.Layout.IsFloating(tab.Layout.FindTool(id)!)); // small and floating until it is put elsewhere
        Assert.Equal((306, 222), (tab.Layout.WindowOf(tab.Layout.FindTool(id)!)!.Width, tab.Layout.WindowOf(tab.Layout.FindTool(id)!)!.Height));
        h.ViewModel.ToggleFloatPanelCommand.Execute(id);
        Ui.Drain();
        Assert.False(tab.Layout.IsFloating(tab.Layout.FindTool(id)!));
        h.ViewModel.TogglePanelCommand.Execute(id);
        Ui.Drain();
        Assert.False(tab.Layout.FindTool(id) is { } tool && tab.Layout.IsOpen(tool));
        var saved = tab.Layout.Capture();
        Assert.True(saved.DockedWhenClosed!.ContainsKey(id));
        Run(tab, "#COUNTDOWN Food 5m"); // closed while docked: it opens docked
        Assert.False(tab.Layout.IsFloating(tab.Layout.FindTool(id)!));
        h.ViewModel.ToggleFloatPanelCommand.Execute(id);
        Ui.Drain();
        Assert.True(tab.Layout.IsFloating(tab.Layout.FindTool(id)!));
        var window = tab.Layout.WindowOf(tab.Layout.FindTool(id)!)!;
        ((Window)window.Host!).Width = 420;
        Ui.Drain();
        h.ViewModel.TogglePanelCommand.Execute(id);
        Run(tab, "#COUNTDOWN Food 5m"); // closed while floating: it floats again, as large as it was
        Assert.Equal(420, tab.Layout.WindowOf(tab.Layout.FindTool(id)!)!.Width);
        main.Close();
    }

    [AvaloniaFact]
    public async Task Timers_ShareTheWindow_UntilItHasASizeOrText()
    {
        await using var h = TransportHarness.Create();
        var (tab, _) = await Open(h);
        Run(tab, "#COUNTDOWN Shield 1:00:30");
        var model = tab.FindNamedWindow("Timers")!;
        var view = new NamedWindowView { DataContext = model };
        var window = new Window { Width = 306, Height = 200, Content = view };
        window.Show();
        double[] Rows() => view.GetVisualDescendants().OfType<TimerFace>().Select(f => f.Bounds.Height).ToArray();
        void Shot(string name) { Ui.Drain(); using var shot = window.CaptureRenderedFrame(); TestShots.Save(shot!, name); }
        Shot("timers-1.png");
        var one = Assert.Single(Rows());
        Assert.InRange(view.GetVisualDescendants().OfType<TimerFace>().Single().Bounds.Width, 200, 300); // nearly the window's width
        window.Height = 400;
        window.Width = 600;
        Shot("timers-1-large.png");
        Assert.True(Rows()[0] > one * 1.5);
        (window.Width, window.Height) = (306, 200);
        Run(tab, "#COUNTDOWN {Stone Skin} 15m");
        Shot("timers-2.png");
        var shares = view.GetVisualDescendants().OfType<TimersPanel>().Single().Children.Select(c => c.Bounds).ToArray();
        Assert.Equal([100, 100], shares.Select(b => b.Height)); // half the window each, one under the other
        Assert.Equal([0, 100], shares.Select(b => b.Y));
        Run(tab, "#COUNTDOWN Food 5m;#COUNTDOWN Invisibility 90");
        Shot("timers-4.png");
        Assert.Equal(4, Rows().Length);
        Assert.All(Rows(), r => Assert.InRange(r, 10, 37));
        Assert.All(view.GetVisualDescendants().OfType<StackPanel>().Where(p => p.Classes.Contains("timerStrip")), s => Assert.Equal(12, s.Bounds.Height));

        tab.SetNamedWindowFont("Timers", "", 13); // a size of its own: exactly that
        Shot("timers-13.png");
        Assert.All(view.GetVisualDescendants().OfType<TimerFace>(), f => Assert.Equal(1, f.Scale));
        tab.SetNamedWindowFont("Timers", "", 0);
        Run(tab, "#WINDOW Timers {some text}");
        Shot("timers-text.png");
        Assert.True(view.Output.IsVisible);
        Assert.True(view.Output.Bounds.Height > 20);
        window.Close();
    }

    [Fact]
    public void Store_KeepsARunningTimer_AndOneThatRanOutIsDone()
    {
        var file = Path.Combine(Path.GetTempPath(), "azmud-timers-" + Guid.NewGuid().ToString("N"), CountdownStore.FileName);
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        CountdownViewModel Make(SavedCountdown? saved = null)
        {
            var t = new CountdownViewModel("Shield", "60:00", "#ECHO \"Shield\" {ready.}", "Timers",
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
            Assert.Equal(timer.Action, saved.Action);
            Assert.Equal("30:00", Make(saved).TimeText);
            now += TimeSpan.FromHours(2);
            var late = Make(saved);
            Assert.True(late.IsDone);
            Assert.False(late.Tick()); // no late action
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }
}
