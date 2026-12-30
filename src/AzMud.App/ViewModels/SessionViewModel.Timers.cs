using System.Collections.ObjectModel;
using AzMud.App.Docking;
using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The session's countdown timers: made with the toolbar's Timers button or <c>#COUNTDOWN</c>, shown at the top of the
/// named window each one names (its own window "Timers" by default, a dock tool like any other), and kept in the session's
/// folder (<see cref="CountdownStore"/>).
/// </summary>
public sealed partial class SessionViewModel
{
    private DispatcherTimer? _countdownTimer;
    private TimersViewModel? _timersEditor;

    /// <summary>The most timers a session has: a script that makes them in a loop is stopped before the window is of no use.</summary>
    internal const int MaxCountdowns = 200;

    /// <summary>
    /// A timer found to have ended longer ago than this ended while the computer was asleep: as with one that ends while
    /// azMUD is closed, its commands do not run late.
    /// </summary>
    internal static readonly TimeSpan LatestAction = TimeSpan.FromMinutes(2);

    /// <summary>Changes are written together, this long after the first.</summary>
    internal static readonly TimeSpan CountdownSaveDelay = TimeSpan.FromSeconds(1);
    private DispatcherTimer? _countdownSaveTimer;
    private CountdownWriter? _countdownWriter;

    /// <summary>The timers file is this tab's: no other tab has the session open, and it could be read.</summary>
    private bool _ownsCountdownFile;

    /// <summary>The session is closing: onExit may still change timers, but no window opens for them.</summary>
    private bool _countdownsClosing;

    /// <summary>A window is opened to show timers, though there may be none yet.</summary>
    private bool _openingTimerWindow;

    /// <summary>Tests: how often the timers were written.</summary>
    internal int CountdownWrites => _countdownWriter?.Writes ?? 0;

    /// <summary>Tests: the clock the timers run by.</summary>
    internal Func<DateTimeOffset> CountdownClock { get; set; } = () => DateTimeOffset.UtcNow;

    /// <summary>The session's timers, in the order they were made.</summary>
    public ObservableCollection<CountdownViewModel> Countdowns { get; } = [];

    public CountdownViewModel? FindCountdown(string name) =>
        Countdowns.FirstOrDefault(t => string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The toolbar's Timers button (and Tools › Timers…): the timers editor.</summary>
    [RelayCommand]
    private void ShowTimers() => EditTimer(null);

    internal void EditTimer(CountdownViewModel? timer)
    {
        if (_session is null)
        {
            LocalLine("Timers: open a session first (File › Open Session…).", error: true);
            return;
        }
        if (_timersEditor is null)
        {
            var editor = _timersEditor = new TimersViewModel(this);
            editor.Closed += (_, _) => { if (ReferenceEquals(_timersEditor, editor)) _timersEditor = null; };
        }
        if (timer is not null) _timersEditor.Selected = timer;
        Shell.Windows.ShowTimers(_timersEditor);
    }

    /// <summary>Adds a timer (stopped) and shows it in its window. Null when there are <see cref="MaxCountdowns"/> already.</summary>
    internal CountdownViewModel? AddCountdown(string name, string duration, string action, string window)
    {
        if (Countdowns.Count >= MaxCountdowns) return null;
        var timer = CreateCountdown(name.Trim(), duration.Trim(), action, window);
        Countdowns.Add(timer);
        PlaceCountdown(timer);
        SaveCountdowns();
        return timer;
    }

    private CountdownViewModel CreateCountdown(string name, string duration, string action, string window)
    {
        var timer = new CountdownViewModel(name, duration, action, window, ReadDuration, () => CountdownClock());
        timer.Changed += OnCountdownChanged;
        timer.EditRequested += EditTimer;
        timer.DeleteRequested += RemoveCountdown;
        return timer;
    }

    /// <summary>A duration as written, with its variables and functions expanded; null when it is not one.</summary>
    internal TimeSpan? ReadDuration(string text) => CountdownDuration.TryParse(ExpandCaption(text), out var duration) ? duration : null;

    internal void RemoveCountdown(CountdownViewModel timer)
    {
        Countdowns.Remove(timer);
        if (_timersEditor is { } editor && ReferenceEquals(editor.Selected, timer)) editor.Selected = Countdowns.FirstOrDefault();
        foreach (var window in NamedWindows) window.Timers.Remove(timer);
        SaveCountdowns();
        RunCountdownClock();
    }

    /// <summary>Puts a timer in the window it names, opening that window when it is closed.</summary>
    internal void PlaceCountdown(CountdownViewModel timer)
    {
        if (_countdownsClosing) return;
        foreach (var window in NamedWindows)
            if (!string.Equals(window.Name, timer.Window, StringComparison.OrdinalIgnoreCase)) window.Timers.Remove(timer);
        EnsureNamedWindow(timer.Window); // a new window takes its timers itself (ConfigureNamedWindow)
        if (FindNamedWindow(timer.Window) is { } home && !home.Timers.Contains(timer)) home.Timers.Add(timer);
    }

    /// <summary>A window that opens shows the timers that name it.</summary>
    private void AttachCountdowns(NamedWindowViewModel window)
    {
        foreach (var timer in Countdowns)
            if (string.Equals(window.Name, timer.Window, StringComparison.OrdinalIgnoreCase)) window.Timers.Add(timer);
        window.OpenedForTimers = _openingTimerWindow;
        window.EditTimers = ShowTimers;
        window.WatchTimers();
    }

    /// <summary>The windows of timers that are not open (Layout › Panels lists them): Timers, and any other a timer names.</summary>
    internal IReadOnlyList<string> ClosedTimerWindows() => _session is null ? [] :
        Countdowns.Select(t => t.Window).Prepend(CountdownViewModel.DefaultWindow)
            .Distinct(StringComparer.OrdinalIgnoreCase).Where(name => FindNamedWindow(name) is null).ToList();

    /// <summary>Opens the closed timers' window whose tool id is <paramref name="toolId"/>.</summary>
    internal void OpenTimerWindow(string? toolId)
    {
        if (ClosedTimerWindows().FirstOrDefault(name => ToolIds.Window(name) == toolId) is not { } window) return;
        _openingTimerWindow = true;
        try { EnsureNamedWindow(window); }
        finally { _openingTimerWindow = false; }
    }

    private void OnCountdownChanged(CountdownViewModel timer)
    {
        if (timer.IsRunning) PlaceCountdown(timer);
        SaveCountdowns();
        RunCountdownClock();
    }

    /// <summary>The clock runs while a timer does.</summary>
    private void RunCountdownClock()
    {
        if (!_countdownsClosing && Countdowns.Any(t => t.IsRunning))
        {
            _countdownTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Normal, (_, _) => TickCountdowns());
            _countdownTimer.Start();
        }
        else _countdownTimer?.Stop();
    }

    internal void TickCountdowns()
    {
        var done = new List<(CountdownViewModel Timer, bool Late)>();
        foreach (var timer in Countdowns)
        {
            var late = timer.Overdue > LatestAction;
            if (timer.Tick()) done.Add((timer, late));
        }
        if (done.Count == 0) return;
        SaveCountdowns();
        RunCountdownClock();
        // The actions last: they may start, change or delete timers.
        foreach (var (timer, late) in done)
        {
            if (timer.Action.Trim().Length == 0) continue;
            if (late) LocalLine($"Timers: {timer.Name} ended while the computer was asleep, so its commands were not run.");
            else _session?.RunScript(timer.Action, ScriptLanguage.ZScript);
        }
    }

    // ------------------------------------------------------------------ the session's file

    /// <summary>The session's timers file, or null when this tab does not keep one (a session that is not saved, or open in another tab too).</summary>
    private string? CountdownFile => _ownsCountdownFile ? SessionCountdownFile : null;

    private string? SessionCountdownFile => _session?.Profile is { } profile && Shell.Library.Profiles.Contains(profile)
        ? Path.Combine(SessionFolders.PathsFor(profile).Directory, CountdownStore.FileName)
        : null;

    /// <summary>The session opens: its timers, before its windows (which show them).</summary>
    private void LoadCountdowns()
    {
        _countdownsClosing = false;
        _ownsCountdownFile = true;
        if (CountdownFile is not { } file) return; // not saved (yet): when it is, its timers are
        if (Shell.Sessions.Any(tab => !ReferenceEquals(tab, this) && string.Equals(tab.CountdownFile, file, StringComparison.Ordinal)))
        {
            // Two tabs would both run the timers' commands, and each overwrite the other's file.
            _ownsCountdownFile = false;
            if (File.Exists(file)) LocalLine("Timers: this session is open in another tab, which has its saved timers. Timers made in this tab are not saved.");
            return;
        }
        try
        {
            var (timers, backup) = CountdownStore.Load(file);
            if (backup is not null) LocalLine($"Timers: {file} is damaged. What could be read was, and a copy of it is in {backup}.", error: true);
            foreach (var saved in timers)
            {
                if (FindCountdown(saved.Name) is not null) continue;
                var timer = CreateCountdown(saved.Name, saved.Duration, saved.Action, saved.Window);
                timer.Restore(saved);
                Countdowns.Add(timer);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _ownsCountdownFile = false; // or the next change would overwrite timers nobody has seen
            LocalLine($"Timers: could not read {file}, so changes to timers are not saved: {ex.Message}", error: true);
        }
    }

    /// <summary>After the layout is restored: the windows of the timers still going are open, and the clock runs.</summary>
    private void ShowRunningCountdowns()
    {
        foreach (var timer in Countdowns.Where(t => t.IsRunning || t.IsPaused).ToList()) PlaceCountdown(timer);
        RunCountdownClock();
    }

    /// <summary>The timers changed: they are written in the background, shortly.</summary>
    internal void SaveCountdowns()
    {
        if (CountdownFile is null) return;
        _countdownSaveTimer ??= new DispatcherTimer(CountdownSaveDelay, DispatcherPriority.Background, (_, _) => WriteCountdowns()) { IsEnabled = false };
        if (!_countdownSaveTimer.IsEnabled) _countdownSaveTimer.Start();
    }

    private void WriteCountdowns()
    {
        _countdownSaveTimer?.Stop();
        if (CountdownFile is not { } file) return;
        _countdownWriter ??= new CountdownWriter(problem => Dispatcher.UIThread.Post(() => StatusText = $"Could not save the timers: {problem}"));
        _countdownWriter.Write(file, Countdowns.Select(t => t.Save()).ToList());
    }

    /// <summary>The session starts to close: no timer ends any more. Its timers stay until onExit has run.</summary>
    private void StopCountdowns()
    {
        _countdownsClosing = true;
        _timersEditor?.RequestClose();
        _countdownTimer?.Stop();
    }

    /// <summary>The session has closed: its timers are written, and go with it (a running one is in the file with the time it ends).</summary>
    private void CloseCountdowns()
    {
        if (_countdownSaveTimer is { IsEnabled: true }) WriteCountdowns();
        _countdownWriter?.Finish();
        _ownsCountdownFile = false;
        foreach (var window in NamedWindows) window.Timers.Clear();
        Countdowns.Clear();
    }

    // ------------------------------------------------------------------ scripts (#COUNTDOWN, %countdown)

    /// <summary>False when it would be one timer too many.</summary>
    internal bool StartCountdown(string name, TimeSpan duration, string? action, string? window)
    {
        var written = CountdownDuration.Format(duration);
        if (FindCountdown(name) is { } timer)
        {
            if (ReadDuration(timer.Duration) != duration) timer.Duration = written; // keeps "@BuffTime" while it says the same
            if (action is not null) timer.Action = action;
            if (window is not null) timer.Window = window;
        }
        else timer = AddCountdown(name, written, action ?? "", window ?? "");
        timer?.Restart(duration);
        return timer is not null;
    }

    internal bool ControlCountdown(string name, CountdownAction action)
    {
        if (FindCountdown(name) is not { } timer) return false;
        switch (action)
        {
            case CountdownAction.Start: return timer.TryStart();
            case CountdownAction.Pause: timer.Pause(); break;
            case CountdownAction.Stop: timer.Stop(); break;
            case CountdownAction.Reset: timer.Reset(); break;
            case CountdownAction.Delete: RemoveCountdown(timer); break;
        }
        return true;
    }

    internal bool SetCountdownRemaining(string name, TimeSpan remaining)
    {
        if (FindCountdown(name) is not { } timer) return false;
        timer.SetRemaining(remaining);
        return true;
    }
}
