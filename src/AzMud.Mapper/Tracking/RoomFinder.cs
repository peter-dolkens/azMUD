using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AzMud.Mapper.Model;

namespace AzMud.Mapper.Tracking;

/// <summary>What <see cref="RoomFinder.Find"/> found.</summary>
/// <param name="RoomId">The room, or -1 when no room of the map fits.</param>
/// <param name="Candidates">How many rooms fit equally well (the nearest one is <paramref name="RoomId"/>).</param>
public readonly record struct RoomMatch(int RoomId, int Candidates)
{
    public static RoomMatch None => new(-1, 0);
}

/// <summary>A room the MUD showed, and the exit (<see cref="RoomFinder.Key"/>) that led there from the one before (null: none known).</summary>
public readonly record struct RoomStep(string? Direction, RoomObservation Room);

/// <summary>
/// <c>#FINDLIKE</c>, Actions › Find Likely Location on MUD: finds the room most like the one the MUD shows, by its text, its
/// exits and the last rooms walked through.
/// <list type="bullet">
/// <item>The text is compared sentence by sentence, so it may differ from the stored description by the weather, the time of
/// day or a festival, and may have other output in front of it (people arriving, chat). Sentences that few rooms have count
/// most; with the same exits, the same last words count for more than all the rest.</item>
/// <item>The exits count by themselves, and so do the directions the text names ("a chasm to the north and northwest"):
/// wide open land has the same scenery dealt out anew at every visit, and only these stay.</item>
/// <item>The rooms walked through before must be on the map too, in the same directions. This is what tells the rooms of
/// open land apart.</item>
/// </list>
/// Of rooms that fit equally well, the one the fewest steps from where the map thinks we are is taken.
/// <para>
/// A big map takes too long to compare on the thread that shows the window. <see cref="Take"/> copies what is compared there
/// (references, no text), and <see cref="Find"/> does the work on any other thread. The sentences of each room are kept as
/// numbers between searches, so a later search only reads the rooms whose text has changed.
/// </para>
/// </summary>
public sealed partial class RoomFinder
{
    /// <summary>How many rooms walked through are worth remembering.</summary>
    public const int MaxSteps = 13;

    /// <summary>The least the text (with the exits) of the room we are in must resemble the map's for a room to be taken...</summary>
    public const double MinLikeness = 0.2;

    /// <summary>
    /// ...or else the least it must score, as the average over the rooms walked through. The same exits and named directions alone
    /// (<see cref="SameExits"/> + <see cref="NamedDirections"/>) are not enough: some of the text must fit.
    /// </summary>
    public const double MinScore = 0.55;

    private const double SameExits = 0.25;
    private const double NamedDirections = 0.25;

    /// <summary>What each room further back counts for, compared to the one after it.</summary>
    private const double Fade = 0.9;

    /// <summary>Rooms this close to the best one fit equally well.</summary>
    private const double Tie = 0.02;

    /// <summary>How many words the end of a description is.</summary>
    private const int EndingWords = 10;

    /// <summary>Shorter sentences say nothing ("St", "...").</summary>
    private const int MinSentence = 4;

    /// <summary>The numbers below this are the standard directions; exits with a command of their own come after.</summary>
    private const int FirstCommandId = 16;

    // Sessions that share a map share what is kept of it.
    private static readonly ConditionalWeakTable<MapDatabase, RoomFinder> Finders = new();

    /// <summary>The finder of a map: it goes when the map does.</summary>
    public static RoomFinder For(MapDatabase db) => Finders.GetValue(db, _ => new RoomFinder());

    /// <summary>The rooms and exits of a map at one moment, to be searched on another thread.</summary>
    public sealed class Snapshot
    {
        internal Snapshot(int[] ids, string[] names, string[] descriptions, int[] exitStart, List<(MapDir Direction, string Command, int ToId)> exits)
        {
            Ids = ids;
            Names = names;
            Descriptions = descriptions;
            ExitStart = exitStart;
            Exits = exits;
        }

        internal int[] Ids { get; }
        internal string[] Names { get; }
        internal string[] Descriptions { get; }

        /// <summary>Where each room's exits start in <see cref="Exits"/>; one more than there are rooms.</summary>
        internal int[] ExitStart { get; }

        /// <summary>The exits of all rooms; one that leads nowhere yet goes to -1.</summary>
        internal List<(MapDir Direction, string Command, int ToId)> Exits { get; }
    }

    /// <summary>Copies what <see cref="Find"/> compares. Call it on the thread the map belongs to.</summary>
    public static Snapshot Take(MapDatabase db)
    {
        // Sized once: the window waits for this.
        var ids = new int[db.Rooms.Count];
        var names = new string[ids.Length];
        var descriptions = new string[ids.Length];
        var starts = new int[ids.Length + 1];
        var exits = new List<(MapDir, string, int)>(db.Exits.Count);
        var n = 0;
        foreach (var r in db.Rooms)
        {
            if (r.IsDeleted) continue;
            ids[n] = r.Id;
            names[n] = r.Name;
            descriptions[n] = r.Description;
            foreach (var e in db.ExitsFrom(r.Id)) exits.Add((e.Direction, e.Command, e.IsStub ? -1 : e.ToId));
            starts[++n] = exits.Count;
        }
        if (n < ids.Length)
        {
            Array.Resize(ref ids, n);
            Array.Resize(ref names, n);
            Array.Resize(ref descriptions, n);
            Array.Resize(ref starts, n + 1);
        }
        return new Snapshot(ids, names, descriptions, starts, exits);
    }

    // ------------------------------------------------------------------ what is kept between searches (under _gate)

    /// <summary>A room's text as it is compared.</summary>
    private sealed class Known
    {
        public required string Name;
        public required string Description;
        public required int[] Sentences;

        /// <summary>The directions its sentences name.</summary>
        public required int[] Named;
        public required ulong Ending;
        public required int EndingCount;
        public int Search;
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<int, Known> _known = new();
    private readonly Dictionary<ulong, int> _sentenceIds = new();
    private readonly List<int> _count = new(); // how many rooms have each sentence
    private readonly Dictionary<string, int> _exitIds = new();
    private int _nextExitId = FirstCommandId;
    private int _search;
    private char[] _buffer = new char[1024];
    private readonly List<(ulong Hash, int Named)> _scanned = new();

    /// <summary>How many rooms' texts the last search had to read (for tests: the rest were kept from earlier ones).</summary>
    internal int RoomsRead { get; private set; }

    /// <summary>Finds the room most like the last of <paramref name="steps"/>. Any thread.</summary>
    /// <param name="map">The map (<see cref="Take"/>).</param>
    /// <param name="steps">The rooms walked through, the oldest first; the last one is where we are.</param>
    /// <param name="nearRoomId">Where the map thinks we are.</param>
    /// <param name="cancel">Stops the search.</param>
    public RoomMatch Find(Snapshot map, IReadOnlyList<RoomStep> steps, int nearRoomId, CancellationToken cancel = default)
    {
        if (steps.Count == 0 || map.Ids.Length == 0) return RoomMatch.None;
        lock (_gate)
        {
            var rooms = Read(map, cancel);
            var count = map.Ids.Length;
            var index = new Dictionary<int, int>(count);
            for (var i = 0; i < count; i++) index[map.Ids[i]] = i;
            var exits = new int[map.Exits.Count];
            for (var i = 0; i < exits.Length; i++)
                exits[i] = map.Exits[i].Direction.IsStandard() ? (int)map.Exits[i].Direction : ExitId(map.Exits[i].Command);
            var weights = new double[_count.Count];
            for (var i = 0; i < weights.Length; i++) weights[i] = 1 / (1 + Math.Sqrt(_count[i]));

            // Each room's score for being the last of the steps so far: its own fit, and the best of the rooms that lead to it.
            var score = new double[count];
            var next = new double[count];
            var likeness = new double[count];
            var before = new double[count];
            double full = 0; // the score of a room that fits by 1 at every step
            for (var s = 0; s < steps.Count; s++)
            {
                cancel.ThrowIfCancellationRequested();
                Fit(map, rooms, exits, weights, steps[s].Room, next, likeness);
                if (s == 0 || steps[s].Direction is not { } direction) full = 1;
                else
                {
                    var way = ExitId(direction);
                    Array.Clear(before);
                    for (var i = 0; i < count; i++)
                    {
                        if (score[i] == 0) continue;
                        for (var e = map.ExitStart[i]; e < map.ExitStart[i + 1]; e++)
                            if (exits[e] == way && index.TryGetValue(map.Exits[e].ToId, out var to)) before[to] = Math.Max(before[to], score[i]);
                    }
                    for (var i = 0; i < count; i++)
                        if (rooms[i].Sentences.Length > 0) next[i] += Fade * before[i];
                    full = 1 + Fade * full;
                }
                (score, next) = (next, score);
            }

            var best = score.Max();
            var fits = new List<int>();
            var alike = false;
            for (var i = 0; i < count; i++)
            {
                if (rooms[i].Sentences.Length == 0 || score[i] < best - Tie) continue;
                fits.Add(i);
                alike |= likeness[i] >= MinLikeness;
            }
            if (fits.Count == 0 || best < MinScore * full && !alike) return RoomMatch.None;
            return new RoomMatch(map.Ids[fits.Count == 1 ? fits[0] : Nearest(map, index, fits, nearRoomId)], fits.Count);
        }
    }

    /// <summary>The rooms of <paramref name="map"/> as they are compared: only those whose text is new are read.</summary>
    private Known[] Read(Snapshot map, CancellationToken cancel)
    {
        _search++;
        RoomsRead = 0;
        var rooms = new Known[map.Ids.Length];
        for (var i = 0; i < rooms.Length; i++)
        {
            if ((i & 1023) == 0) cancel.ThrowIfCancellationRequested();
            if (_known.TryGetValue(map.Ids[i], out var room))
            {
                if (ReferenceEquals(room.Name, map.Names[i]) && ReferenceEquals(room.Description, map.Descriptions[i]))
                {
                    room.Search = _search;
                    rooms[i] = room;
                    continue;
                }
                Forget(room);
            }
            rooms[i] = _known[map.Ids[i]] = ReadRoom(map.Names[i], map.Descriptions[i]);
            RoomsRead++;
        }
        if (_known.Count > rooms.Length)
            foreach (var (id, gone) in _known.Where(k => k.Value.Search != _search).ToList())
            {
                Forget(gone);
                _known.Remove(id);
            }
        return rooms;
    }

    private Known ReadRoom(string name, string description)
    {
        _scanned.Clear();
        Scan(description);
        Scan(name);
        var sentences = new List<int>();
        var named = new List<int>();
        foreach (var (hash, directions) in _scanned)
        {
            if (!_sentenceIds.TryGetValue(hash, out var id))
            {
                _sentenceIds[hash] = id = _count.Count;
                _count.Add(0);
            }
            if (!sentences.Contains(id)) sentences.Add(id);
            if (directions != 0 && !named.Contains(directions)) named.Add(directions);
        }
        foreach (var id in sentences) _count[id]++;
        var ending = Ending(description, EndingWords, out var words);
        return new Known
        {
            Name = name, Description = description, Sentences = [.. sentences], Named = [.. named],
            Ending = ending, EndingCount = words, Search = _search,
        };
    }

    private void Forget(Known room)
    {
        foreach (var id in room.Sentences) _count[id]--;
    }

    // ------------------------------------------------------------------ comparing

    /// <summary>How well each room by itself fits what the MUD showed, and how much of that is the text.</summary>
    private void Fit(Snapshot map, Known[] rooms, int[] exits, double[] weights, RoomObservation obs, double[] fit, double[] likenesses)
    {
        Array.Clear(fit);
        Array.Clear(likenesses);
        var text = obs.Description is { Length: > 0 } d ? d : obs.Name;
        if (text is null) return;

        _scanned.Clear();
        Scan(text);
        var named = _scanned.Select(s => s.Named).Where(n => n != 0).Distinct().ToArray();
        // The room may start on any line of the text, after a line that does not end a sentence, so the sentence starting at
        // each line counts too.
        for (var line = text.IndexOf('\n'); line >= 0; line = text.IndexOf('\n', line + 1)) Scan(text.AsSpan(line + 1), 1);
        if (obs.Name is { Length: > 0 } name) Scan(name);
        var seen = new bool[weights.Length];
        double known = 0; // other output is in no room, and does not count
        foreach (var (hash, _) in _scanned)
        {
            if (!_sentenceIds.TryGetValue(hash, out var id) || _count[id] == 0 || seen[id]) continue;
            seen[id] = true;
            known += weights[id];
        }
        var endings = new ulong?[EndingWords + 1]; // the last 1, 2, ... words
        for (var n = 1; n <= EndingWords; n++)
        {
            var hash = Ending(text, n, out var words);
            if (words == n) endings[n] = hash;
        }
        var ways = obs.Exits?.Select(e => ExitId(e.Direction)).Distinct().ToArray() ?? [];

        for (var i = 0; i < fit.Length; i++)
        {
            var room = rooms[i];
            if (room.Sentences.Length == 0) continue; // nothing is known of it
            double shared = 0, own = 0;
            foreach (var s in room.Sentences)
            {
                own += weights[s];
                if (seen[s]) shared += weights[s];
            }
            var likeness = shared / (known + own - shared);
            if (ways.Length == 0) // the MUD showed no exits: the text alone decides
            {
                fit[i] = shared > 0 ? likeness + SameExits + NamedDirections : 0;
                likenesses[i] = likeness;
                continue;
            }
            var agreement = Agreement(ways, exits.AsSpan(map.ExitStart[i]..map.ExitStart[i + 1]));
            likenesses[i] = agreement * likeness;
            fit[i] = agreement * (likeness + NamedDirections * Agreement(named, room.Named));
            if (agreement == 1) fit[i] += SameExits + (shared > 0 && room.EndingCount > 0 && endings[room.EndingCount] == room.Ending ? 1 : 0);
        }
    }

    /// <summary>What two sets have in common, 0 to 1. <paramref name="b"/> may have a member more than once.</summary>
    private static double Agreement(int[] a, ReadOnlySpan<int> b)
    {
        int size = 0, both = 0;
        for (var i = 0; i < b.Length; i++)
        {
            if (b[..i].Contains(b[i])) continue;
            size++;
            if (Array.IndexOf(a, b[i]) >= 0) both++;
        }
        return a.Length + size == 0 ? 1 : (double)both / (a.Length + size - both);
    }

    /// <summary>The room the fewest links from <paramref name="from"/>, or the first when none can be reached.</summary>
    private static int Nearest(Snapshot map, Dictionary<int, int> index, List<int> rooms, int from)
    {
        if (!index.TryGetValue(from, out var start)) return rooms[0];
        var wanted = rooms.ToHashSet();
        var visited = new HashSet<int> { start };
        var queue = new Queue<int>(visited);
        while (queue.TryDequeue(out var i))
        {
            if (wanted.Contains(i)) return i;
            for (var e = map.ExitStart[i]; e < map.ExitStart[i + 1]; e++)
                if (index.TryGetValue(map.Exits[e].ToId, out var to) && visited.Add(to)) queue.Enqueue(to);
        }
        return rooms[0];
    }

    // ------------------------------------------------------------------ text and directions as numbers

    /// <summary>The name exits and moves are compared by: <c>northeast</c>, or an exit's own command.</summary>
    public static string Key(string direction) =>
        MapDirs.TryParse(direction, out var dir) && dir.IsStandard() ? dir.ToString().ToLowerInvariant() : direction.Trim().ToLowerInvariant();

    private int ExitId(string direction)
    {
        if (_exitIds.TryGetValue(direction, out var id)) return id;
        if (MapDirs.TryParse(direction, out var dir) && dir.IsStandard()) id = (int)dir;
        else
        {
            var key = Key(direction);
            if (!_exitIds.TryGetValue(key, out id)) _exitIds[key] = id = _nextExitId++;
        }
        return _exitIds[direction] = id;
    }

    /// <summary>
    /// Adds the sentences of a text to <see cref="_scanned"/>, at most <paramref name="limit"/>: without regard to case or how
    /// the text was wrapped, each as a hash and the directions it names.
    /// </summary>
    private void Scan(ReadOnlySpan<char> text, int limit = int.MaxValue)
    {
        if (_buffer.Length < text.Length) _buffer = new char[text.Length * 2];
        var length = 0;
        var space = false;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i == text.Length || text[i] is '.' or '!' or '?')
            {
                if (length >= MinSentence)
                {
                    var sentence = _buffer.AsSpan(0, length);
                    _scanned.Add((Hash(HashStart, sentence), Directions(sentence)));
                    if (--limit == 0) return;
                }
                length = 0;
                space = false;
            }
            else if (char.IsWhiteSpace(text[i])) space = length > 0;
            else
            {
                if (space) _buffer[length++] = ' ';
                space = false;
                _buffer[length++] = char.ToLowerInvariant(text[i]);
            }
        }
    }

    [GeneratedRegex(@"\b(?:north|south)(?:east|west)?\b|\beast\b|\bwest\b")]
    private static partial Regex DirectionWord();

    /// <summary>The directions a sentence names, a bit for each.</summary>
    private static int Directions(ReadOnlySpan<char> sentence)
    {
        var set = 0;
        foreach (var m in DirectionWord().EnumerateMatches(sentence))
            set |= 1 << (int)(sentence.Slice(m.Index, m.Length) switch
            {
                "north" => MapDir.North,
                "northeast" => MapDir.NorthEast,
                "east" => MapDir.East,
                "southeast" => MapDir.SouthEast,
                "south" => MapDir.South,
                "southwest" => MapDir.SouthWest,
                "west" => MapDir.West,
                _ => MapDir.NorthWest,
            });
        return set;
    }

    /// <summary>A hash of the last <paramref name="count"/> words, which hardly ever change; <paramref name="words"/> is how many there were.</summary>
    private static ulong Ending(ReadOnlySpan<char> text, int count, out int words)
    {
        words = 0;
        var hash = HashStart;
        var end = text.Length;
        while (words < count)
        {
            while (end > 0 && char.IsWhiteSpace(text[end - 1])) end--;
            if (end == 0) break;
            var start = end;
            while (start > 0 && !char.IsWhiteSpace(text[start - 1])) start--;
            hash = Hash(hash, text[start..end]);
            hash = Hash(hash, " ");
            words++;
            end = start;
        }
        return hash;
    }

    private const ulong HashStart = 14695981039346656037;

    /// <summary>FNV-1a over 64 bits: two different sentences of one map will not have the same one.</summary>
    private static ulong Hash(ulong hash, ReadOnlySpan<char> text)
    {
        foreach (var c in text) hash = (hash ^ char.ToLowerInvariant(c)) * 1099511628211;
        return hash;
    }
}
