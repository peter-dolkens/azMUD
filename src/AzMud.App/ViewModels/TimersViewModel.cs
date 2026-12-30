using System.Collections.ObjectModel;
using AzMud.Core.Scripting;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The countdowns editor (the toolbar's Countdowns button, a countdown's Edit…): the session's countdowns, each with its
/// name, duration, what runs when it is done and where it is shown: the status bar, a button bar, over the output, or a
/// named window (with that window's font). The window stays open beside the session. Save keeps the countdown shown; a
/// running one runs on.
/// </summary>
public sealed partial class TimersViewModel : ViewModelBase
{
    /// <summary>The first choice of <see cref="Fonts"/>: the session's output font.</summary>
    public const string SessionFont = "As the session's output";

    /// <summary>The first and last choice of <see cref="Places"/>; between them, button bars 1 to 4 and over the output.</summary>
    private const int OnStatusBar = 0, OverOutput = 5, InWindow = 6;

    private readonly SessionViewModel _session;

    public TimersViewModel(SessionViewModel session)
    {
        _session = session;
        Fonts = [SessionFont, .. session.Shell.FontNames()];
        if (Timers.Count > 0) Selected = Timers[0];
        else New();
    }

    public string Title => $"Countdowns — {_session.SessionName}";

    public ObservableCollection<CountdownViewModel> Timers => _session.Countdowns;

    public ObservableCollection<string> Fonts { get; }

    /// <summary>The timer edited, or null for a new one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial CountdownViewModel? Selected { get; set; }

    public string Heading => Selected is { } timer ? $"Countdown {timer.Name}" : "New countdown";

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string Duration { get; set; } = "";
    [ObservableProperty] public partial string Action { get; set; } = "";

    public IReadOnlyList<string> Places { get; } =
        ["Status bar", "Button bar 1", "Button bar 2", "Button bar 3", "Button bar 4", "Over the output", "A window"];

    /// <summary>The choice of <see cref="Places"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInWindow), nameof(IsOnBar))]
    public partial int Place { get; set; }

    public bool IsInWindow => Place == InWindow;

    /// <summary>It can have a Left and Top.</summary>
    public bool IsOnBar => Place is > OnStatusBar and < InWindow;

    /// <summary>The place on the bar or over the output, in pixels; both empty for after the buttons there (Auto Position).</summary>
    [ObservableProperty] public partial decimal? Left { get; set; }
    [ObservableProperty] public partial decimal? Top { get; set; }

    /// <summary>The name of the window that shows it.</summary>
    [ObservableProperty] public partial string Window { get; set; } = "";

    /// <summary>The window's font: a family, or <see cref="SessionFont"/>.</summary>
    [ObservableProperty] public partial string? Font { get; set; } = SessionFont;

    /// <summary>The window's font size, or null for the session's.</summary>
    [ObservableProperty] public partial decimal? FontSize { get; set; }

    /// <summary>What is wrong with the timer (Save did nothing), or what was saved.</summary>
    [ObservableProperty] public partial string Message { get; set; } = "";

    /// <summary>Raised when the editor should close (Close, or the session closes).</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Raised when its window has closed.</summary>
    public event EventHandler? Closed;

    public void RequestClose() => CloseRequested?.Invoke(this, EventArgs.Empty);

    public void OnClosed() => Closed?.Invoke(this, EventArgs.Empty);

    partial void OnSelectedChanged(CountdownViewModel? value)
    {
        Name = value?.Name ?? "";
        Duration = value?.Duration ?? "";
        Action = value?.Action ?? "";
        var place = value?.Place ?? CountdownPlace.StatusBar;
        Place = place.IsWindow ? InWindow : place.Bar switch { null => OnStatusBar, 0 => OverOutput, { } bar => bar };
        (Left, Top) = ((decimal?)place.Left, (decimal?)place.Top);
        Window = place.Window;
        ShowFont();
        Message = "";
    }

    partial void OnWindowChanged(string value) => ShowFont();

    private void ShowFont()
    {
        var (font, size) = _session.NamedWindowFont(Window);
        var listed = font.Length == 0 ? SessionFont : Fonts.FirstOrDefault(f => string.Equals(f, font, StringComparison.OrdinalIgnoreCase));
        if (listed is null) Fonts.Add(listed = font); // not on this computer: Save keeps it
        Font = listed;
        FontSize = size > 0 ? (decimal)size : null;
    }

    [RelayCommand]
    private void New()
    {
        if (Selected is null) OnSelectedChanged(null);
        else Selected = null;
    }

    [RelayCommand]
    private void Save() => TrySave();

    [RelayCommand]
    private void SaveAndStart()
    {
        if (!TrySave() || Selected is not { } timer) return;
        timer.Stop();
        if (timer.TryStart()) Message = $"{timer.Name} started.";
    }

    private bool TrySave()
    {
        var name = Name.Trim();
        if (name.Length == 0) return Refuse("Give the countdown a name.");
        if (_session.FindCountdown(name) is { } other && !ReferenceEquals(other, Selected)) return Refuse($"There is already a countdown called {other.Name}.");
        // A variable may not have its value yet: it is read when the timer starts.
        if (_session.ReadDuration(Duration) is null && !Duration.Contains('@') && !Duration.Contains('%'))
            return Refuse("The duration is not a time: write 90 (seconds), 1:30, 1:00:00, 60m, 1h 30m or a variable such as @BuffTime.");
        if (IsInWindow && Window.Trim().Length == 0) return Refuse("Give the name of the window that shows it.");
        var place = IsInWindow ? new CountdownPlace(Window: Window.Trim())
            : !IsOnBar ? CountdownPlace.StatusBar
            : new CountdownPlace(Place == OverOutput ? 0 : Place, "", Left is null && Top is null ? null : (double)(Left ?? 0), Left is null && Top is null ? null : (double)(Top ?? 0));

        if (IsInWindow) _session.SetNamedWindowFont(place.Window, Font is null or SessionFont ? "" : Font, (double)(FontSize ?? 0));
        if (Selected is { } timer)
        {
            var newDuration = timer.Duration != Duration.Trim();
            timer.Name = name;
            timer.Duration = Duration.Trim();
            timer.Action = Action;
            timer.Place = place;
            if (newDuration && timer.State == CountdownState.Stopped) timer.ShowFull();
            _session.PlaceCountdown(timer);
            _session.SaveCountdowns();
            OnPropertyChanged(nameof(Heading));
        }
        else if (_session.AddCountdown(name, Duration, Action, place) is { } added) Selected = added;
        else return Refuse($"A session has at most {SessionViewModel.MaxCountdowns} countdowns. Delete one first.");
        Message = $"{name} saved.";
        return true;

        bool Refuse(string why)
        {
            Message = why;
            return false;
        }
    }

    private bool HasSelected => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void Delete()
    {
        if (Selected is not { } timer) return;
        _session.RemoveCountdown(timer); // which selects another
        Message = $"{timer.Name} deleted.";
    }

    [RelayCommand]
    private void Close() => RequestClose();
}
