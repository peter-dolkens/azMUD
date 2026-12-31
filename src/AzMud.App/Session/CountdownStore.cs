using System.Globalization;
using System.Text.Json;
using AzMud.Core.Scripting;

namespace AzMud.App.Session;

/// <summary>A countdown timer as it is kept in the session's folder.</summary>
public sealed record SavedCountdown(string Name, string Duration, string Action, CountdownPlace Place, CountdownState State, double RemainingSeconds, DateTimeOffset? EndsAt);

/// <summary>What was read from a timers file.</summary>
/// <param name="Backup">The copy made of a file that could not be read in full, or null when all of it was.</param>
public sealed record LoadedCountdowns(IReadOnlyList<SavedCountdown> Timers, string? Backup);

/// <summary>The session's timers in <c>timers.json</c> in its folder, so a running timer goes on after azMUD is restarted.</summary>
public static class CountdownStore
{
    public const string FileName = "timers.json";

    /// <summary>
    /// The timers in <paramref name="file"/>; none when there is no such file. Of a damaged file, the timers that can be
    /// read; the file is copied beside itself first, as the next change of a timer writes it anew.
    /// </summary>
    /// <exception cref="IOException">The file is there but can't be read (or copied).</exception>
    /// <exception cref="UnauthorizedAccessException">The same.</exception>
    public static LoadedCountdowns Load(string file)
    {
        if (!File.Exists(file)) return new LoadedCountdowns([], null);
        var bytes = File.ReadAllBytes(file);
        var timers = new List<SavedCountdown>();
        var whole = false;
        try
        {
            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("timers", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                whole = true;
                foreach (var item in list.EnumerateArray())
                    if (Read(item, ref whole) is { } timer) timers.Add(timer);
            }
        }
        catch (JsonException) { whole = false; }
        return new LoadedCountdowns(timers, whole ? null : BackUp(file));
    }

    /// <summary>One timer, or null for one without a name. <paramref name="whole"/> becomes false when something in it is not as azMUD writes it.</summary>
    private static SavedCountdown? Read(JsonElement item, ref bool whole)
    {
        var good = item.ValueKind == JsonValueKind.Object;
        if (!good || Text("name") is not { Length: > 0 } name)
        {
            whole = false;
            return null;
        }
        var (duration, action, window) = (Text("duration"), Text("action"), Text("window"));
        var place = window.Trim().Length > 0 ? new CountdownPlace(Window: window.Trim()) : CountdownPlace.StatusBar;
        if (item.TryGetProperty("bar", out var on))
        {
            if (on.ValueKind == JsonValueKind.Number && on.TryGetInt32(out var bar) && CountdownPlace.TryParse(bar.ToString(CultureInfo.InvariantCulture), Pixels("left"), Pixels("top"), out var read, out _)) place = read;
            else good = false;
        }
        if (!Enum.TryParse<CountdownState>(Text("state"), true, out var state) || !Enum.IsDefined(state)) (state, good) = (CountdownState.Stopped, false);
        double remaining = 0;
        if (item.TryGetProperty("remaining", out var left) && !(left.ValueKind == JsonValueKind.Number && left.TryGetDouble(out remaining) && double.IsFinite(remaining))) (remaining, good) = (0, false);
        DateTimeOffset? endsAt = null;
        if (item.TryGetProperty("endsAt", out _))
        {
            if (DateTimeOffset.TryParse(Text("endsAt"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var ends)) endsAt = ends;
            else good = false;
        }
        whole &= good;
        return new SavedCountdown(name, duration, action, place, state, remaining, endsAt);

        double? Pixels(string property)
        {
            if (!item.TryGetProperty(property, out var value)) return null;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var pixels) && double.IsFinite(pixels)) return pixels;
            good = false;
            return null;
        }

        string Text(string property)
        {
            if (!item.TryGetProperty(property, out var value)) return "";
            if (value.ValueKind == JsonValueKind.String) return value.GetString() ?? "";
            good = false;
            return "";
        }
    }

    /// <summary>Copies a damaged file to <c>timers.damaged.json</c> (or <c>-2</c>, <c>-3</c>…: an earlier copy stays).</summary>
    private static string BackUp(string file)
    {
        var stem = Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file) + ".damaged");
        var copy = stem + ".json";
        for (var i = 2; File.Exists(copy); i++) copy = $"{stem}-{i}.json";
        File.Copy(file, copy);
        return copy;
    }

    /// <summary>Writes the timers (through a temporary file, so a crash leaves the old file).</summary>
    public static void Save(string file, IEnumerable<SavedCountdown> timers)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = file + ".tmp";
        using (var stream = File.Create(temporary))
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteStartArray("timers");
            foreach (var timer in timers)
            {
                json.WriteStartObject();
                json.WriteString("name", timer.Name);
                json.WriteString("duration", timer.Duration);
                json.WriteString("action", timer.Action);
                if (timer.Place.IsWindow) json.WriteString("window", timer.Place.Window);
                if (timer.Place.Bar is { } bar) json.WriteNumber("bar", bar);
                if (timer.Place.Left is { } left) json.WriteNumber("left", left);
                if (timer.Place.Top is { } top) json.WriteNumber("top", top);
                json.WriteString("state", timer.State.ToString().ToLowerInvariant());
                json.WriteNumber("remaining", timer.RemainingSeconds);
                if (timer.EndsAt is { } ends) json.WriteString("endsAt", ends.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        File.Move(temporary, file, overwrite: true);
    }
}

/// <summary>
/// Writes a session's timers in the background, in the order they were given: a trigger may change timers with every line,
/// and the user interface must not wait for the disk.
/// </summary>
/// <param name="failed">Called with what went wrong, on any thread.</param>
public sealed class CountdownWriter(Action<string> failed)
{
    private Task _last = Task.CompletedTask;

    /// <summary>The files written so far (tests).</summary>
    public int Writes { get; private set; }

    public void Write(string file, IReadOnlyList<SavedCountdown> timers) => _last = _last.ContinueWith(_ =>
    {
        try
        {
            CountdownStore.Save(file, timers);
            Writes++;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed(ex.Message); }
    }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

    /// <summary>Waits until all of it is on the disk (the session closes).</summary>
    public void Finish() => _last.Wait();
}
