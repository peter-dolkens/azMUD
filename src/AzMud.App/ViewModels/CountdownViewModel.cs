using AzMud.App.Session;
using AzMud.Core.Scripting;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// One countdown: a gauge that empties as its time runs out, on the status bar, a button bar, over the output or at the top
/// of a named window (<see cref="Place"/>). A click starts or pauses it, its menu does the rest. Made in the Countdowns
/// editor or by <c>#COUNTDOWN</c>; the session ticks it (<see cref="Tick"/>) and runs its action when it is done.
/// </summary>
public sealed partial class CountdownViewModel : ViewModelBase, IBarPlaced
{
    private readonly Func<DateTimeOffset> _now;
    private readonly Func<string, TimeSpan?> _resolve;
    private DateTimeOffset _endsAt;
    private TimeSpan _remaining;

    /// <summary>The time a full gauge stands for: the duration it was last started with.</summary>
    private TimeSpan _full;

    /// <param name="resolve">Reads a duration as it is written (which may name a variable).</param>
    public CountdownViewModel(string name, string duration, string action, CountdownPlace place, Func<string, TimeSpan?> resolve, Func<DateTimeOffset> now)
    {
        _now = now;
        _resolve = resolve;
        Name = name;
        Duration = duration;
        Action = action;
        Place = place;
        ShowFull();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hint))]
    public partial string Name { get; set; }

    /// <summary>The duration as written: <c>60:00</c>, <c>60m</c>, <c>3600</c> or a variable (<c>@BuffTime</c>), read when it starts.</summary>
    [ObservableProperty] public partial string Duration { get; set; }

    /// <summary>The script that runs when it reaches zero.</summary>
    [ObservableProperty] public partial string Action { get; set; }

    /// <summary>Where it is shown.</summary>
    [ObservableProperty] public partial CountdownPlace Place { get; set; }

    string IBarPlaced.Caption => Name;

    /// <summary>On a bar: after the buttons before it, rather than at its <see cref="Left"/> and <see cref="Top"/>.</summary>
    public bool IsAutoPosition => Place.Left is null && Place.Top is null;

    public double Left => Place.Left ?? 0;

    public double Top => Place.Top ?? 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning), nameof(IsPaused), nameof(IsDone), nameof(IsIdle), nameof(StartTip), nameof(Hint))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(PauseCommand), nameof(StopCommand))]
    public partial CountdownState State { get; private set; }

    /// <summary>What the row shows: the time left, or Done.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeShape))]
    public partial string TimeText { get; private set; } = "";

    /// <summary>The time with every digit the same: the row keeps its size as the digits change, in any font.</summary>
    public string TimeShape => string.Concat(TimeText.Select(c => char.IsAsciiDigit(c) ? '0' : c));

    public bool IsRunning => State == CountdownState.Running;
    public bool IsPaused => State == CountdownState.Paused;
    public bool IsDone => State == CountdownState.Done;
    /// <summary>It waits, stopped or paused: its gauge is dimmed.</summary>
    public bool IsIdle => State is CountdownState.Stopped or CountdownState.Paused;

    /// <summary>What Start does now.</summary>
    public string StartTip => IsPaused ? "Resume" : "Start";

    /// <summary>The tooltip: what a click does.</summary>
    public string Hint => $"{Name}: click to {(IsRunning ? "pause" : IsPaused ? "resume" : IsDone ? "start again" : "start")}, right-click for more";

    /// <summary>How much of the gauge is filled, 0 to 1, in steps too small to see (so it is not drawn again for nothing).</summary>
    [ObservableProperty] public partial double Share { get; private set; }

    public TimeSpan Remaining => IsRunning ? Later(_endsAt - _now()) : _remaining;

    /// <summary>How long ago a timer still running should have ended (<see cref="Tick"/> ends it).</summary>
    public TimeSpan Overdue => IsRunning ? Later(_now() - _endsAt) : TimeSpan.Zero;

    /// <summary>A click, its menu or a script changed the timer: the session keeps it, shows its window and ticks it.</summary>
    public event Action<CountdownViewModel>? Changed;

    /// <summary>Edit…: the session opens the editor on this timer.</summary>
    public event Action<CountdownViewModel>? EditRequested;

    /// <summary>Delete: the session removes the timer.</summary>
    public event Action<CountdownViewModel>? DeleteRequested;

    public CountdownInfo Info => new(Name, State, Remaining, Duration, Place);

    private static TimeSpan Later(TimeSpan time) => time > TimeSpan.Zero ? time : TimeSpan.Zero;

    /// <summary>Starts it from its full duration, or goes on from where it was paused. False when the duration can't be read.</summary>
    public bool TryStart()
    {
        if (IsRunning) return true;
        if (IsPaused && _remaining > TimeSpan.Zero) RunFor(_remaining);
        else if (_resolve(Duration) is { } full) RunFor(_full = full);
        else
        {
            TimeText = "?";
            return false;
        }
        Changed?.Invoke(this);
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Start() => TryStart();

    private bool CanStart => !IsRunning;

    /// <summary>A click on it.</summary>
    [RelayCommand]
    private void Toggle()
    {
        if (IsRunning) Pause();
        else TryStart();
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    public void Pause()
    {
        if (!IsRunning) return;
        _remaining = Remaining;
        State = CountdownState.Paused;
        Show();
        Changed?.Invoke(this);
    }

    private bool CanStop => State != CountdownState.Stopped;

    /// <summary>Back to the full duration, not running. The completion action does not run.</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    public void Stop()
    {
        ShowFull();
        Changed?.Invoke(this);
    }

    /// <summary>Back to the full duration: a running timer runs on from there, a paused one stays paused.</summary>
    [RelayCommand]
    public void Reset()
    {
        if (IsRunning && _resolve(Duration) is { } full) RunFor(_full = full);
        else if (IsPaused && _resolve(Duration) is { } paused)
        {
            _remaining = _full = paused;
            Show();
        }
        else ShowFull();
        Changed?.Invoke(this);
    }

    [RelayCommand]
    private void Edit() => EditRequested?.Invoke(this);

    [RelayCommand]
    private void Delete() => DeleteRequested?.Invoke(this);

    /// <summary>Starts it again from <paramref name="full"/>, whatever it was doing.</summary>
    public void Restart(TimeSpan full)
    {
        RunFor(_full = full);
        Changed?.Invoke(this);
    }

    /// <summary>Sets the time left (<c>%countdown(name, seconds)</c>): a stopped or finished timer starts with it.</summary>
    public void SetRemaining(TimeSpan remaining)
    {
        if (IsPaused)
        {
            _remaining = Later(remaining);
            Show();
        }
        else RunFor(Later(remaining));
        Changed?.Invoke(this);
    }

    private void RunFor(TimeSpan time)
    {
        _endsAt = _now() + time;
        State = CountdownState.Running;
        Show();
    }

    /// <summary>Stopped, at its full duration (as far as that can be read yet).</summary>
    public void ShowFull()
    {
        _remaining = _full = _resolve(Duration) ?? TimeSpan.Zero;
        State = CountdownState.Stopped;
        Show();
    }

    /// <summary>Brings the shown time up to date. True when it has just reached zero (the session then runs its action).</summary>
    public bool Tick()
    {
        if (!IsRunning) return false;
        if (Remaining > TimeSpan.Zero)
        {
            Show();
            return false;
        }
        Finish();
        return true;
    }

    private void Finish()
    {
        _remaining = TimeSpan.Zero;
        State = CountdownState.Done;
        Show();
    }

    private void Show()
    {
        var left = Remaining;
        TimeText = IsDone ? "Done"
            : State == CountdownState.Stopped && _remaining <= TimeSpan.Zero ? Duration // a variable without a value yet
            : CountdownDuration.Format(left);
        // One given more time than its duration (%countdown(name, seconds)) is full until that much is left.
        Share = left <= TimeSpan.Zero ? 0 : left >= _full ? 1 : Math.Ceiling(left / _full * 500) / 500;
    }

    public SavedCountdown Save() =>
        new(Name, Duration, Action, Place, State, IsRunning ? 0 : _remaining.TotalSeconds, IsRunning ? _endsAt : null);

    /// <summary>The state it was saved in. One that ran out while azMUD was closed is done (its action does not run late).</summary>
    public void Restore(SavedCountdown saved)
    {
        switch (saved.State)
        {
            case CountdownState.Running when saved.EndsAt is { } ends && ends > _now():
                // The computer's clock may have been wrong when it was saved.
                _endsAt = ends - _now() > CountdownDuration.Longest ? _now() + CountdownDuration.Longest : ends;
                State = CountdownState.Running;
                Show();
                break;
            case CountdownState.Running or CountdownState.Done:
                Finish();
                break;
            case CountdownState.Paused when saved.RemainingSeconds > 0 && saved.RemainingSeconds <= CountdownDuration.Longest.TotalSeconds:
                _remaining = TimeSpan.FromSeconds(saved.RemainingSeconds);
                State = CountdownState.Paused;
                Show();
                break;
        }
    }
}
