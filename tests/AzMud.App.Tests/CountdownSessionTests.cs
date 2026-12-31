using AzMud.App.Controls;
using AzMud.App.Docking;
using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>The timers of a saved session: their file, closing and opening again, and what must not go wrong with them.</summary>
public class CountdownSessionTests
{
    private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static Profile Saved(TransportHarness h, string? file = null)
    {
        var name = "Timed" + Guid.NewGuid().ToString("N")[..8];
        var profile = h.ViewModel.Library.Add(new Profile { Name = name, Host = name.ToLowerInvariant() + ".invalid", Port = 4000 });
        SessionFolders.Register(profile, Path.Combine(h.Dir.Path, name)); // as the profile store does
        if (file is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileOf(profile))!);
            File.WriteAllText(FileOf(profile), file);
        }
        return profile;
    }

    private static string FileOf(Profile profile) => Path.Combine(SessionFolders.PathsFor(profile).Directory, CountdownStore.FileName);

    /// <summary>Opens the session; its timers were loaded by the computer's clock, so times in files are far ahead or past.</summary>
    private async Task<SessionViewModel> Open(TransportHarness h, Profile profile)
    {
        var tab = await h.ConnectAsync(profile);
        tab.CountdownClock = () => _now;
        return tab;
    }

    private void Advance(SessionViewModel tab, TimeSpan by)
    {
        _now += by;
        tab.TickCountdowns();
        Ui.Drain();
    }

    private static void Run(SessionViewModel tab, string script)
    {
        tab.ExecuteCommands(script);
        Ui.Drain();
    }

    /// <summary>A long loop lets the user interface go on in between: waits until the script has ended.</summary>
    private static async Task RunToEnd(SessionViewModel tab, string script)
    {
        var end = "end" + Guid.NewGuid().ToString("N")[..6];
        Run(tab, $"{script};#VAR {end} 1");
        await Ui.WaitUntil(() => Var(tab, end) == "1", 20000);
        Ui.Drain();
    }

    private static void Close(TransportHarness h, SessionViewModel tab)
    {
        h.ViewModel.CloseSessionCommand.Execute(tab);
        Ui.Drain();
    }

    private static string Var(SessionViewModel tab, string name) => tab.ExpandCaption("@" + name);

    [AvaloniaFact]
    public async Task Timers_ComeBackWithTheirState_WhenTheSessionIsOpenedAgain()
    {
        await using var h = TransportHarness.Create();
        var profile = Saved(h);
        _now = DateTimeOffset.UtcNow;
        var tab = await Open(h, profile);
        Run(tab, "#COUNTDOWN Running 2h {#ECHO over} {Chat};#COUNTDOWN Paused 10:00 {} 1 30 2;#COUNTDOWN Stopped 5:00;#COUNTDOWN Stopped stop;#COUNTDOWN Finished 1");
        Advance(tab, TimeSpan.FromSeconds(60));
        Run(tab, "#COUNTDOWN Paused pause");
        Close(h, tab);
        var again = await h.ConnectAsync(profile);
        Ui.Drain();
        Assert.Equal(["Running", "Paused", "Stopped", "Finished"], again.Countdowns.Select(t => t.Name));
        Assert.Equal([CountdownState.Running, CountdownState.Paused, CountdownState.Stopped, CountdownState.Done], again.Countdowns.Select(t => t.State));
        Assert.InRange(again.Countdowns[0].Remaining.TotalSeconds, 7100, 7200);
        Assert.Equal("#ECHO over", again.Countdowns[0].Action);
        Assert.Equal(["09:00", "05:00", "Done"], again.Countdowns.Skip(1).Select(t => t.TimeText));
        Assert.Same(again.Countdowns[0], Assert.Single(again.FindNamedWindow("Chat")!.Timers)); // its window is open again
        Assert.Equal(new CountdownPlace(1, "", 30, 2), again.Countdowns[1].Place);
        Assert.Same(again.Countdowns[1], Assert.Single(again.ButtonBars[0].Positioned));
        Assert.Equal(["Stopped", "Finished"], again.StatusStrip.Countdowns.Select(t => t.Name)); // those not running too
    }

    [AvaloniaFact]
    public async Task OnExit_CanChangeTheTimers_AndLosesNone()
    {
        await using var h = TransportHarness.Create();
        var profile = Saved(h);
        var tab = await Open(h, profile);
        Run(tab, "#EVENT onExit {#COUNTDOWN Shield pause;#COUNTDOWN Last 5m;#UNCOUNTDOWN Gone}");
        Run(tab, "#COUNTDOWN Shield 10:00;#COUNTDOWN Food 30m;#COUNTDOWN Gone 1m");
        Advance(tab, TimeSpan.FromSeconds(30));
        Close(h, tab);
        var saved = CountdownStore.Load(FileOf(profile)).Timers;
        Assert.Equal(["Shield", "Food", "Last"], saved.Select(t => t.Name));
        Assert.Equal((CountdownState.Paused, 570), (saved[0].State, saved[0].RemainingSeconds));
        Assert.Equal(CountdownState.Running, saved[1].State);
        Assert.Empty(tab.Countdowns);
    }

    [AvaloniaFact]
    public async Task AnotherSessionInTheSameTab_HasItsOwnTimers()
    {
        await using var h = TransportHarness.Create();
        var (first, second) = (Saved(h), Saved(h));
        var tab = await Open(h, first);
        Run(tab, "#EVENT onExit {#COUNTDOWN Last 5m};#COUNTDOWN Shield 10:00");
        tab.ConnectTo(second, connect: false);
        Ui.Drain();
        Assert.Empty(tab.Countdowns);
        Run(tab, "#COUNTDOWN Other 60");
        Close(h, tab);
        Assert.Equal(["Shield", "Last"], CountdownStore.Load(FileOf(first)).Timers.Select(t => t.Name));
        Assert.Equal(["Other"], CountdownStore.Load(FileOf(second)).Timers.Select(t => t.Name));
    }

    [Fact]
    public void DeletingASession_DeletesItsTimers()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        var profile = new Profile { Name = "Old", Host = "old.invalid", Port = 4000 };
        store.Save(profile);
        CountdownStore.Save(FileOf(profile), [new SavedCountdown("Shield", "60", "", CountdownPlace.StatusBar, CountdownState.Stopped, 0, null)]);
        store.Delete(profile);
        Assert.False(File.Exists(FileOf(profile))); // or a new session of that name would have them
    }

    [AvaloniaFact]
    public async Task ManyChanges_AreWrittenTogether()
    {
        await using var h = TransportHarness.Create();
        var profile = Saved(h);
        var tab = await Open(h, profile);
        await RunToEnd(tab, "#LOOP 100 {#COUNTDOWN t%i 60};#LOOP 100 {#COUNTDOWN t1 90}");
        await Ui.WaitUntil(() => File.Exists(FileOf(profile)) && CountdownStore.Load(FileOf(profile)) is { Timers: { Count: 100 } saved } && saved[0].Duration == "01:30"); // by itself, soon after
        Assert.InRange(tab.CountdownWrites, 1, 10); // for 200 changes (a busy computer may take seconds to run them)
        var writes = tab.CountdownWrites;
        Close(h, tab);
        Assert.Equal(writes, tab.CountdownWrites); // nothing has changed since
        Assert.Equal("01:30", CountdownStore.Load(FileOf(profile)).Timers[0].Duration);
    }

    [AvaloniaFact]
    public async Task ARunawayScript_StopsAtTheMostTimers()
    {
        await using var h = TransportHarness.Create();
        var tab = await Open(h, Saved(h));
        await RunToEnd(tab, $"#LOOP {SessionViewModel.MaxCountdowns + 5} {{#COUNTDOWN t%i 60}}");
        Assert.Equal(SessionViewModel.MaxCountdowns, tab.Countdowns.Count);
        Assert.Contains(TransportHarness.Lines(tab), l => l.Contains("too many countdowns"));
        Run(tab, "#COUNTDOWN t1 5:00"); // one that is there still changes
        Assert.Equal("05:00", tab.FindCountdown("t1")!.TimeText);
        tab.EditTimer(null);
        var editor = h.Windows.TimersEditors[^1];
        editor.NewCommand.Execute(null);
        (editor.Name, editor.Duration) = ("One more", "60");
        editor.SaveCommand.Execute(null);
        Assert.Contains("at most", editor.Message);
        Assert.Null(tab.FindCountdown("One more"));
    }

    [AvaloniaTheory]
    [InlineData("not json at all", "")]
    [InlineData("{\"timers\":[{\"name\":\"A\",\"duration\":\"60\"", "")] // cut off
    [InlineData("[]", "")]
    [InlineData("{\"timers\":[{\"name\":\"A\",\"duration\":\"60\",\"state\":\"paused\",\"remaining\":\"soon\"},{\"name\":\"B\",\"duration\":\"60\",\"state\":\"stopped\"}]}", "A,B")]
    [InlineData("{\"timers\":[7,{\"duration\":\"60\"},{\"name\":\"B\",\"duration\":60,\"state\":\"dancing\",\"endsAt\":\"never\"}]}", "B")]
    public async Task ADamagedFile_KeepsWhatCanBeRead_AndACopy(string contents, string names)
    {
        await using var h = TransportHarness.Create();
        var profile = Saved(h, contents);
        var folder = Path.GetDirectoryName(FileOf(profile))!;
        File.WriteAllText(Path.Combine(folder, "timers.damaged.json"), "an earlier one");
        var tab = await Open(h, profile);
        Assert.Equal(names, string.Join(',', tab.Countdowns.Select(t => t.Name)));
        Assert.Contains(TransportHarness.Lines(tab), l => l.Contains("is damaged"));
        Run(tab, "#COUNTDOWN New 60");
        Close(h, tab);
        Assert.Equal(contents, File.ReadAllText(Path.Combine(folder, "timers.damaged-2.json")));
        Assert.Equal("an earlier one", File.ReadAllText(Path.Combine(folder, "timers.damaged.json")));
        var now = CountdownStore.Load(FileOf(profile));
        Assert.Null(now.Backup);
        Assert.Equal("New", now.Timers[^1].Name);
    }

    [AvaloniaFact]
    public async Task AFileThatCannotBeOpened_IsNotOverwritten()
    {
        await using var h = TransportHarness.Create();
        const string contents = "{\"timers\":[{\"name\":\"Precious\",\"duration\":\"60\",\"state\":\"stopped\"}]}";
        var profile = Saved(h, contents);
        SessionViewModel tab;
        using (new FileStream(FileOf(profile), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) tab = await Open(h, profile);
        Assert.Contains(TransportHarness.Lines(tab), l => l.Contains("could not read"));
        Run(tab, "#COUNTDOWN New 60");
        Assert.Single(tab.Countdowns);
        Close(h, tab);
        Assert.Equal(contents, File.ReadAllText(FileOf(profile)));
    }

    [AvaloniaFact]
    public async Task TheSessionInASecondTab_DoesNotRunOrOverwriteTheFirstOnesTimers()
    {
        await using var h = TransportHarness.Create();
        var profile = Saved(h);
        var first = await Open(h, profile);
        Run(first, "#COUNTDOWN Shield 10:00");
        await Ui.WaitUntil(() => first.CountdownWrites == 1);
        var second = await Open(h, profile);
        Assert.NotSame(first, second);
        Assert.Empty(second.Countdowns);
        Assert.Contains(TransportHarness.Lines(second), l => l.Contains("open in another tab"));
        Run(second, "#COUNTDOWN Mine 60");
        Assert.Equal("01:00", second.FindCountdown("Mine")!.TimeText);
        Close(h, second);
        Assert.Equal(["Shield"], CountdownStore.Load(FileOf(profile)).Timers.Select(t => t.Name));
        Close(h, first);
        var again = await Open(h, profile); // the first one has gone: this tab has them
        Assert.Equal("Shield", Assert.Single(again.Countdowns).Name);
    }

    [AvaloniaFact]
    public async Task ATimerThatEndsWhileTheComputerSleeps_DoesNotRunItsCommandsLate()
    {
        await using var h = TransportHarness.Create();
        var tab = await Open(h, Saved(h));
        Run(tab, "#COUNTDOWN Slept 5:00 {#ADD late 1};#COUNTDOWN Awake 3h {#ADD fired 1};#COUNTDOWN Quiet 5:00");
        Advance(tab, TimeSpan.FromHours(2));
        Assert.True(tab.FindCountdown("Slept")!.IsDone);
        Assert.NotEqual("1", Var(tab, "late"));
        Assert.Single(TransportHarness.Lines(tab), l => l.Contains("while the computer was asleep")); // not for one without commands
        Advance(tab, TimeSpan.FromHours(1));
        Assert.Equal("1", Var(tab, "fired"));
        Run(tab, "#COUNTDOWN Slept 60;#CALL %countdown(Slept, 0)"); // ended on purpose
        Advance(tab, TimeSpan.Zero);
        Assert.Equal("1", Var(tab, "late"));
    }

    [AvaloniaFact]
    public async Task AnActionMayStartChangeAndDeleteTimers()
    {
        await using var h = TransportHarness.Create();
        var tab = await Open(h, Saved(h));
        Run(tab, "#COUNTDOWN Again 10 {#ADD rounds 1;#COUNTDOWN Again start};#COUNTDOWN Once 10 {#UNCOUNTDOWN Once;#COUNTDOWN Next 5}");
        Advance(tab, TimeSpan.FromSeconds(10));
        Assert.Equal(["Again", "Next"], tab.Countdowns.Select(t => t.Name));
        Assert.All(tab.Countdowns, t => Assert.True(t.IsRunning));
        Advance(tab, TimeSpan.FromSeconds(10));
        Assert.Equal("2", Var(tab, "rounds"));
    }

    [AvaloniaFact]
    public async Task Timers_GoOnWhileDisconnected()
    {
        await using var h = TransportHarness.Create();
        var tab = await Open(h, Saved(h));
        Run(tab, "#COUNTDOWN Shield 60 {#ADD fired 1}");
        tab.Client!.Client.Disconnect();
        await Ui.WaitUntil(() => !tab.IsConnected);
        Advance(tab, TimeSpan.FromSeconds(60));
        Assert.Equal("1", Var(tab, "fired"));
    }

    [AvaloniaFact]
    public async Task ADurationWithAVariable_IsReadWhenTheCommandRuns_OrInTheEditorEachTimeItStarts()
    {
        await using var h = TransportHarness.Create();
        var tab = await Open(h, Saved(h));
        Run(tab, "#VAR len 60;#COUNTDOWN Script @len");
        tab.AddCountdown("Editor", "@len", "", CountdownPlace.StatusBar);
        Run(tab, "#COUNTDOWN Editor start;#VAR len 90;#COUNTDOWN Script stop;#COUNTDOWN Script start;#COUNTDOWN Editor stop;#COUNTDOWN Editor start");
        Assert.Equal("01:00", tab.FindCountdown("Script")!.TimeText);
        Assert.Equal("01:30", tab.FindCountdown("Editor")!.TimeText);
        Run(tab, "#COUNTDOWN Editor stop;#VAR len nonsense;#COUNTDOWN Editor start");
        Assert.False(tab.FindCountdown("Editor")!.IsRunning);
        Assert.Contains(TransportHarness.Lines(tab), l => l.Contains("can't be read"));
    }

    [AvaloniaFact]
    public async Task ACountdownsWindow_IsAWindowAsAnyOther_AndOpensWhereItWas()
    {
        await using var h = TransportHarness.Create();
        var main = new MainWindow { DataContext = h.ViewModel, Width = 1300, Height = 800 };
        main.Show();
        var profile = Saved(h);
        _now = DateTimeOffset.UtcNow;
        var tab = await Open(h, profile);
        var id = ToolIds.Window("Buffs");
        Run(tab, "#COUNTDOWN Shield 2h {} {Buffs}");
        Assert.False(tab.Layout.IsFloating(tab.Layout.FindTool(id)!)); // docked, as #WINDOW does
        h.ViewModel.ToggleFloatPanelCommand.Execute(id);
        Ui.Drain();
        var host = (Window)tab.Layout.WindowOf(tab.Layout.FindTool(id)!)!.Host!;
        host.Position = new PixelPoint(210, 190);
        (host.Width, host.Height) = (400, 260);
        Ui.Drain();
        tab.CloseNamedWindow("Buffs");
        Ui.Drain();
        Assert.Equal(["Buffs"], tab.ClosedTimerWindows()); // Layout › Panels opens it again
        Run(tab, "#COUNTDOWN Shield 2h");
        host = (Window)tab.Layout.WindowOf(tab.Layout.FindTool(id)!)!.Host!;
        Assert.False(host.ShowActivated); // the keyboard stays in the command line
        Assert.Empty(tab.ClosedTimerWindows());
        Close(h, tab);
        var again = await h.ConnectAsync(profile);
        Ui.Drain();
        var restored = (Window)again.Layout.WindowOf(again.Layout.FindTool(id)!)!.Host!;
        Assert.Equal(new PixelPoint(210, 190), restored.Position);
        Assert.Equal((400, 260), (restored.Width, restored.Height));
        Assert.Single(again.FindNamedWindow("Buffs")!.Timers);
        main.Close();
    }

    [AvaloniaFact]
    public async Task ManyTimers_StayReadable_AndScroll()
    {
        await using var h = TransportHarness.Create();
        var tab = await Open(h, Saved(h));
        await RunToEnd(tab, "#LOOP 20 {#COUNTDOWN {Spell %i} 60 {} {Buffs}}");
        var view = new NamedWindowView { DataContext = tab.FindNamedWindow("Buffs") };
        var window = new Window { Width = 306, Height = 222, Content = view };
        window.Show();
        Ui.Drain();
        var rows = view.GetVisualDescendants().OfType<TimersPanel>().Single().Children;
        Assert.Equal(20, rows.Count);
        Assert.All(rows, r => Assert.Equal(TimersPanel.LeastRowHeight, r.Bounds.Height));
        var scroller = view.GetVisualDescendants().OfType<TimersScroller>().Single();
        Assert.Equal(20 * TimersPanel.LeastRowHeight, scroller.Extent.Height);
        Assert.Equal(222, scroller.Viewport.Height);
        using (var shot = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)) TestShots.Save(shot!, "countdowns-20.png");
        await RunToEnd(tab, "#LOOP 18 {#UNCOUNTDOWN {Spell %i}}"); // room again: they fill the window
        Assert.Equal([111, 111], view.GetVisualDescendants().OfType<TimersPanel>().Single().Children.Select(r => r.Bounds.Height));
        window.Close();
    }

    [AvaloniaFact]
    public async Task AFontThisComputerDoesNotHave_IsKeptByBothEditors()
    {
        await using var h = TransportHarness.Create();
        var tab = await Open(h, Saved(h));
        Run(tab, "#COUNTDOWN Shield 60 {} {Buffs}");
        tab.SetNamedWindowFont("Buffs", "No Such Font", 14);
        tab.EditTimer(tab.Countdowns[0]);
        var editor = h.Windows.TimersEditors[^1];
        Assert.Contains(editor.Font, editor.Fonts); // a list box would show nothing, and Save drop it
        editor.SaveCommand.Execute(null);
        Assert.Equal(("No Such Font", 14), tab.NamedWindowFont("Buffs"));
        var options = new WindowOptionsViewModel(tab.FindNamedWindow("Buffs")!, 500, ["Arial"]);
        Assert.Contains(options.Font, options.Fonts);
        options.SaveCommand.Execute(null);
        Assert.Equal(("No Such Font", 14), tab.NamedWindowFont("Buffs"));
    }

    [AvaloniaFact]
    public async Task Editor_RenamesMovesAndRefusesASecondOfTheSameName()
    {
        await using var h = TransportHarness.Create();
        var profile = Saved(h);
        var tab = await Open(h, profile);
        Run(tab, "#COUNTDOWN Shield 60;#COUNTDOWN Food 90");
        tab.EditTimer(tab.FindCountdown("Food"));
        var editor = h.Windows.TimersEditors[^1];
        editor.Name = "SHIELD";
        editor.SaveCommand.Execute(null);
        Assert.Contains("already", editor.Message);
        Assert.NotNull(tab.FindCountdown("Food"));
        (editor.Name, editor.Place) = ("Lunch", editor.Places.Count - 1);
        editor.SaveCommand.Execute(null);
        Assert.Contains("window", editor.Message); // which one?
        editor.Window = "Chat";
        editor.SaveCommand.Execute(null);
        Assert.True(tab.FindCountdown("Lunch")!.IsRunning); // it runs on
        Assert.Equal("Lunch", Assert.Single(tab.FindNamedWindow("Chat")!.Timers).Name);
        Assert.Equal("Shield", Assert.Single(tab.StatusStrip.Countdowns).Name);
        var closed = false;
        editor.CloseRequested += (_, _) => closed = true;
        Close(h, tab);
        Assert.True(closed);
        Assert.Equal(["Shield", "Lunch"], CountdownStore.Load(FileOf(profile)).Timers.Select(t => t.Name));
    }
}
