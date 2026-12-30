using System.Globalization;

namespace AzMud.Core.Scripting;

/// <summary>What a countdown timer is doing.</summary>
public enum CountdownState
{
    /// <summary>Not started (or stopped): it shows its full duration.</summary>
    Stopped,
    Running,
    Paused,
    /// <summary>It reached zero.</summary>
    Done,
}

/// <summary>What a countdown's menu does, and <c>#COUNTDOWN name action</c>.</summary>
public enum CountdownAction
{
    /// <summary>Starts it from its full duration, or goes on from where it was paused.</summary>
    Start,
    Pause,
    /// <summary>Back to the full duration, not running; its completion action does not run.</summary>
    Stop,
    /// <summary>Back to the full duration; a running timer keeps running.</summary>
    Reset,
    Delete,
}

/// <summary>
/// Where a countdown is shown, as buttons and gauges are placed: the status bar (as a gauge that names no bar), button bar
/// <paramref name="Bar"/> 1 to 4 or 0 for over the output (#BUTTON's PanelNum), or the top of the named window
/// <paramref name="Window"/>. On a bar, <paramref name="Left"/> and <paramref name="Top"/> (pixels) are null for Auto Position.
/// </summary>
public sealed record CountdownPlace(int? Bar = null, string Window = "", double? Left = null, double? Top = null)
{
    public const int LastBar = 4;

    /// <summary>The largest Left or Top (as for buttons).</summary>
    public const double Farthest = 10000;

    public static CountdownPlace StatusBar { get; } = new();

    public bool IsStatusBar => Bar is null && Window.Length == 0;

    public bool IsWindow => Window.Length > 0;

    /// <summary>
    /// Reads #COUNTDOWN's place: <c>statusbar</c> (or nothing), 0 to 4, or a window's name; and the position on a bar.
    /// False, with what is wrong, for any other number and for a position anywhere but on a bar.
    /// </summary>
    public static bool TryParse(string? text, double? left, double? top, out CountdownPlace place, out string error)
    {
        var name = (text ?? "").Trim();
        (place, error) = (StatusBar, "");
        var positioned = left is not null || top is not null;
        if (int.TryParse(name, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var bar))
        {
            if (bar is < 0 or > LastBar)
            {
                error = $"there is no button bar {bar} (1 to {LastBar}, or 0 for over the output)";
                return false;
            }
            place = positioned ? new CountdownPlace(bar, "", Pixels(left), Pixels(top)) : new CountdownPlace(bar);
            return true;
        }
        if (positioned)
        {
            error = $"a position needs a button bar (1 to {LastBar}, or 0 for over the output)";
            return false;
        }
        if (name.Length > 0 && !name.Equals("statusbar", StringComparison.OrdinalIgnoreCase)) place = new CountdownPlace(Window: name);
        return true;
    }

    private static double Pixels(double? value) => value is { } v && double.IsFinite(v) ? Math.Clamp(Math.Round(v), 0, Farthest) : 0;

    /// <summary>The place in words: <c>status bar</c>, <c>button bar 2</c>, <c>over the output at 10, 200</c>, <c>window Chat</c>.</summary>
    public override string ToString()
    {
        if (IsWindow) return $"window {Window}";
        if (Bar is not { } bar) return "status bar";
        var where = bar == 0 ? "over the output" : $"button bar {bar}";
        return Left is null && Top is null ? where : string.Create(CultureInfo.InvariantCulture, $"{where} at {Left ?? 0}, {Top ?? 0}");
    }
}

/// <summary>A countdown timer as scripts see it.</summary>
public sealed record CountdownInfo(string Name, CountdownState State, TimeSpan Remaining, string Duration, CountdownPlace Place)
{
    /// <summary>The seconds left, rounded up as the timer shows them (0 when it is done or stopped).</summary>
    public long SecondsLeft => State is CountdownState.Running or CountdownState.Paused ? (long)Math.Ceiling(Remaining.TotalSeconds) : 0;
}

/// <summary>How a countdown's duration is written: <c>90</c> (seconds), <c>1:30</c>, <c>1:00:00</c>, <c>60m</c>, <c>1h 30m</c>.</summary>
public static class CountdownDuration
{
    /// <summary>The longest countdown.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromDays(365);

    /// <summary>Reads a duration. False when it is not one, or is zero, negative or longer than <see cref="Longest"/>.</summary>
    public static bool TryParse(string? text, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        var value = (text ?? "").Trim().ToLowerInvariant();
        if (value.Length == 0) return false;
        var seconds = value.Contains(':') ? Clock(value) : Units(value);
        if (seconds is not { } total || !(total > 0) || total > Longest.TotalSeconds) return false;
        duration = TimeSpan.FromSeconds(total);
        return true;
    }

    /// <summary>The time as a timer shows it: <c>59:07</c>, <c>1:00:00</c>, <c>2d 03:00:00</c>; part seconds round up.</summary>
    public static string Format(TimeSpan time)
    {
        var total = (long)Math.Ceiling(Math.Max(0, time.TotalSeconds));
        var (days, hours, minutes, seconds) = (total / 86400, total / 3600 % 24, total / 60 % 60, total % 60);
        if (days > 0) return string.Create(CultureInfo.InvariantCulture, $"{days}d {hours:00}:{minutes:00}:{seconds:00}");
        return hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hours}:{minutes:00}:{seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{minutes:00}:{seconds:00}");
    }

    private static double? Number(string text) =>
        double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static double? Clock(string value)
    {
        var parts = value.Split(':');
        if (parts.Length > 3) return null;
        double total = 0;
        foreach (var part in parts)
        {
            if (Number(part.Trim()) is not { } n) return null;
            total = total * 60 + n;
        }
        return total;
    }

    private static double? Units(string value)
    {
        if (Number(value) is { } plain) return plain;
        double total = 0;
        var i = 0;
        while (i < value.Length)
        {
            if (value[i] == ' ') { i++; continue; }
            var start = i;
            while (i < value.Length && (char.IsAsciiDigit(value[i]) || value[i] == '.')) i++;
            if (Number(value[start..i]) is not { } n) return null;
            while (i < value.Length && value[i] == ' ') i++;
            start = i;
            while (i < value.Length && char.IsAsciiLetter(value[i])) i++;
            double? unit = value[start..i] switch
            {
                "s" or "sec" or "secs" or "second" or "seconds" => 1,
                "m" or "min" or "mins" or "minute" or "minutes" => 60,
                "h" or "hr" or "hrs" or "hour" or "hours" => 3600,
                "d" or "day" or "days" => 86400,
                _ => null,
            };
            if (unit is not { } factor) return null;
            total += n * factor;
        }
        return total;
    }
}
