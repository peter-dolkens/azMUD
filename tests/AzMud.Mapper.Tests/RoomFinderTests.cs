using AzMud.Core.Mapping;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Tests;

/// <summary><c>#FINDLIKE</c> for a MUD without room numbers, whose descriptions change with the weather.</summary>
public sealed class RoomFinderTests
{
    private const string Meadow = "This is a grassy meadow. Birds sing in the trees. ";
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);
    private readonly List<LikenessRequest> _asked = [];

    public RoomFinderTests()
    {
        foreach (var r in _map.Database.Rooms.Where(r => !r.IsDeleted)) Describe(r.Id, Meadow + "Nothing of note is in place " + r.Id + ".");
        _map.Tracker.LikenessWanted += (_, r) => _asked.Add(r);
    }

    private RoomFinder Finder => RoomFinder.For(_map.Database);

    private void Describe(int id, string text)
    {
        var room = _map.Database.GetRoom(id)!;
        room.Description = text;
        room.Name = FirstSentence(text);
    }

    private static string FirstSentence(string text) => text.Split('.')[0];

    private string[] Exits(int id) => _map.Database.ExitsFrom(id).Select(e => e.Direction.ToString()).ToArray();

    /// <summary>A room the MUD shows.</summary>
    private TrackResult Show(string text, params string[] exits) => _map.Tracker.OnRoomInfo(new RoomObservation
    {
        Name = FirstSentence(text), Description = text,
        Exits = exits.Select(e => new ObservedExit(e)).ToList(), Source = "Text",
    });

    /// <summary>The MUD's answer to <c>#FINDLIKE</c>, and the search it asks for.</summary>
    private RoomMatch FindLike(string text, params string[] exits)
    {
        _map.ExpectLook(MapLookMode.FindLike);
        Show(text, exits);
        Assert.Null(_asked[^1].Exact);
        return Search();
    }

    private RoomMatch Search() => Finder.Find(RoomFinder.Take(_map.Database), _asked[^1].Steps, _map.CurrentRoomId);

    [Fact]
    public void Finds_the_room_with_other_output_before_it_and_changed_scenery()
    {
        Describe(5, Meadow + "A stone bridge crosses the brook to the east.");
        _map.SetCurrentRoom(1);
        var match = FindLike("Two travellers are here.\r\nCHAT:Somebody: hello\r\nThis is a grassy meadow. The sun is\r\nsetting. A stone bridge crosses the brook\r\nto the east.", Exits(5));
        Assert.Equal(new RoomMatch(5, 1), match);
        Assert.Equal(1, _map.CurrentRoomId); // only the host takes the result
        Assert.True(_map.Tracker.Relocate(match.RoomId));
        Assert.Equal(5, _map.CurrentRoomId);
    }

    /// <summary><c>#FIND</c> stays cMUD's: the same answer that #FINDLIKE places is no room at all to it, and no search is made.</summary>
    [Fact]
    public void Find_still_takes_only_an_exact_match()
    {
        Describe(5, Meadow + "A stone bridge crosses the brook to the east.");
        _map.SetCurrentRoom(1);
        _map.ExpectLook(MapLookMode.Find);
        Assert.Equal(TrackOutcome.Lost, Show("This is a grassy meadow. The sun is setting. A stone bridge crosses the brook to the east.", Exits(5)).Outcome);
        Assert.Equal(1, _map.CurrentRoomId);
        Assert.Empty(_asked);
    }

    [Fact]
    public void An_exact_match_is_taken_at_once()
    {
        Describe(5, "A stone bridge. It crosses the brook.");
        _map.SetCurrentRoom(1);
        _map.ExpectLook(MapLookMode.FindLike);
        Show("A stone bridge. It crosses the brook.");
        Assert.Equal(5, Assert.Single(_asked).Exact?.Id);
        Assert.Equal(5, _map.CurrentRoomId);
    }

    [Fact]
    public void Of_rooms_that_look_the_same_takes_the_nearest_and_says_how_many()
    {
        foreach (var id in new[] { 2, 5 }) Describe(id, "A dark wood.");
        _map.SetCurrentRoom(2);
        Assert.Equal(new RoomMatch(2, 2), FindLike("A traveller waves.\r\nA dark wood."));
        _map.SetCurrentRoom(5);
        Assert.Equal(new RoomMatch(5, 2), FindLike("A traveller waves.\r\nA dark wood."));
        _map.SetCurrentRoom(-1); // no idea where we are: one of them
        Assert.Equal(2, FindLike("A traveller waves.\r\nA dark wood.").Candidates);
    }

    [Fact]
    public void The_same_exits_and_last_words_come_first()
    {
        const string end = "The last few words of this long description of a room never change.";
        Describe(5, "It is a sunny day. Birds sing loudly. " + end);
        Describe(2, "It is raining hard. Thunder rolls above. The path is a river of mud.");
        _map.SetCurrentRoom(1);
        Assert.Equal(5, FindLike("It is raining hard. Thunder rolls above. " + end, Exits(5)).RoomId);
    }

    [Fact]
    public void A_place_that_is_not_on_the_map_is_no_room()
    {
        _map.SetCurrentRoom(1);
        Assert.Equal(RoomMatch.None, FindLike("You float in the void. There is nothing here.", "north"));
        Assert.Equal(1, _map.CurrentRoomId);
    }

    /// <summary>The same exits do not make a room without any text the likely one.</summary>
    [Fact]
    public void Rooms_the_map_knows_no_text_of_are_never_found()
    {
        foreach (var r in _map.Database.Rooms.Where(r => !r.IsDeleted)) Describe(r.Id, "");
        _map.SetCurrentRoom(1);
        Assert.Equal(RoomMatch.None, FindLike("You float in the void. There is nothing here.", Exits(5)));
    }

    /// <summary>Open land: every room has the same exits, and scenery that says nothing about where we are.</summary>
    [Fact]
    public void The_rooms_walked_through_tell_rooms_with_the_same_exits_apart()
    {
        var (from, way) = OpenLand();
        Show("A lone palm tree stands here.", Exits(from.Id));
        var blocked = MapDirs.Standard.First(d => !Exits(from.Id).Contains(d.ToString()));
        _map.Tracker.NotifyMove(blocked.ToString().ToLowerInvariant()); // no such exit: it shows no room
        _map.Tracker.NotifyMove(way.Direction.ToString().ToLowerInvariant());
        Show("Sand lies all around. The wind howls.", Exits(way.ToId));
        Assert.Equal(new RoomMatch(way.ToId, 1), FindLike("Sand lies all around. The wind howls.", Exits(way.ToId)));
        Assert.Equal(2, _asked[^1].Steps.Count);
    }

    /// <summary>A step nobody saw the room of (#OK in the dark), or the mapper off: the way from room to room is not known any more.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_way_is_forgotten_where_it_is_broken(bool dark)
    {
        var (from, way) = OpenLand();
        Show("A lone palm tree stands here.", Exits(from.Id));
        if (dark) _map.Tracker.ConfirmMove();
        else
        {
            _map.Tracker.Mode = MapperMode.Off;
            _map.Tracker.Mode = MapperMode.Follow;
        }
        Show("Sand lies all around. The wind howls.", Exits(way.ToId));
        FindLike("Sand lies all around. The wind howls.", Exits(way.ToId));
        Assert.Single(_asked[^1].Steps);
    }

    [Fact]
    public void Only_the_last_rooms_are_remembered()
    {
        _map.SetCurrentRoom(1);
        for (var i = 0; i < 40; i++)
        {
            Show($"Sand lies all around. Dune {i} is here.", i % 2 == 0 ? ["north"] : ["south"]);
            if (i < 39) _map.Tracker.NotifyMove(i % 2 == 0 ? "north" : "south");
        }
        FindLike("Sand lies all around. The end.", "south");
        Assert.Equal(RoomFinder.MaxSteps, _asked[^1].Steps.Count);
        Assert.Contains("Dune 38", _asked[^1].Steps[^2].Room.Description);
    }

    private (MapRoom From, MapExit Way) OpenLand()
    {
        var db = _map.Database;
        var from = db.Rooms.First(r => !r.IsDeleted && db.ExitsFrom(r.Id).Count(e => !e.IsStub && e.Direction.IsStandard()) > 1);
        var way = db.ExitsFrom(from.Id).First(e => !e.IsStub && e.Direction.IsStandard());
        foreach (var r in db.Rooms.Where(r => !r.IsDeleted)) Describe(r.Id, "Sand lies all around. The sun burns.");
        Describe(from.Id, "A lone palm tree stands here.");
        _map.SetCurrentRoom(-1);
        return (from, way);
    }

    [Fact]
    public void The_directions_the_text_names_count_when_the_scenery_is_dealt_out_anew()
    {
        foreach (var r in _map.Database.Rooms.Where(r => !r.IsDeleted)) Describe(r.Id, "Sand lies all around. A road leads to the east.");
        Describe(5, "Cacti grow here. A chasm opens to the north and northwest.");
        _map.SetCurrentRoom(1);
        Assert.Equal(5, FindLike("Cacti grow here. The heat is unbearable. Sheer drops bar the way to the north and northwest.", Exits(5)).RoomId);
    }

    [Fact]
    public void Moves_still_waiting_for_their_room_do_not_take_the_answer()
    {
        Describe(5, "A stone bridge crosses the brook.");
        _map.SetCurrentRoom(1);
        Assert.True(_map.Tracker.NotifyMove("e"));
        FindLikeExact("A stone bridge crosses the brook.", Exits(5));
        Assert.Empty(_map.Tracker.Queue);
        Assert.Equal(5, _map.CurrentRoomId);
    }

    private void FindLikeExact(string text, string[] exits)
    {
        _map.ExpectLook(MapLookMode.FindLike);
        Show(text, exits);
        Assert.NotNull(_asked[^1].Exact);
    }

    // ------------------------------------------------------------------ what is kept between searches

    [Fact]
    public void A_later_search_reads_only_the_rooms_that_changed()
    {
        Describe(5, Meadow + "A stone bridge crosses the brook.");
        _map.SetCurrentRoom(1);
        const string text = "It rains. A stone bridge crosses the brook.";
        Assert.Equal(5, FindLike(text, Exits(5)).RoomId);
        Assert.Equal(_map.Database.Rooms.Count(r => !r.IsDeleted), Finder.RoomsRead);
        Assert.Equal(5, Search().RoomId);
        Assert.Equal(0, Finder.RoomsRead);

        // The bridge is moved: the new text is found and the old one is gone.
        Describe(5, Meadow + "The bridge is out.");
        Describe(2, Meadow + "A stone bridge crosses the brook.");
        Assert.Equal(2, Finder.Find(RoomFinder.Take(_map.Database), [new RoomStep(null, new RoomObservation { Name = "It rains", Description = text })], 1).RoomId);
        Assert.Equal(2, Finder.RoomsRead);

        // A deleted room is not found any more.
        _map.Editor.DeleteRoom(2);
        Assert.NotEqual(2, Finder.Find(RoomFinder.Take(_map.Database), [new RoomStep(null, new RoomObservation { Name = "It rains", Description = text })], 1).RoomId);
        Assert.Equal(0, Finder.RoomsRead);
    }

    /// <summary>What is kept gives the same answers as reading the whole map anew.</summary>
    [Fact]
    public void A_search_after_many_changes_finds_what_a_first_one_does()
    {
        var random = new Random(3);
        string[] parts = ["Sand lies all around.", "A road leads east.", "Cacti grow here.", "The sun burns!", "A chasm opens to the north and northwest.", "Is that a tent?"];
        string Text() => string.Join(' ', Enumerable.Range(0, 4).Select(_ => parts[random.Next(parts.Length)]));
        var ids = _map.Database.Rooms.Where(r => !r.IsDeleted).Select(r => r.Id).ToArray();
        for (var i = 0; i < 60; i++)
        {
            Describe(ids[random.Next(ids.Length)], Text());
            RoomStep[] steps = [new(null, new RoomObservation { Description = Text(), Exits = Exits(ids[random.Next(ids.Length)]).Select(e => new ObservedExit(e)).ToList() })];
            var map = RoomFinder.Take(_map.Database);
            Assert.Equal(new RoomFinder().Find(map, steps, 1), Finder.Find(map, steps, 1));
        }
    }

    [Fact]
    public void Case_and_line_ends_do_not_matter_and_exits_go_by_any_name()
    {
        Describe(5, "A Stone Bridge\r\ncrosses the brook. All is quiet.");
        _map.SetCurrentRoom(1);
        Assert.Equal(new RoomMatch(5, 1), FindLike("Rain. a stone bridge crosses\r\nthe  BROOK. The end.", Exits(5).Select(e => MapDirs.TryParse(e, out var d) ? d.ShortName() : e).ToArray()));
    }

    [Fact]
    public void A_search_can_be_stopped()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        var map = RoomFinder.Take(_map.Database);
        RoomStep[] steps = [new(null, new RoomObservation { Description = "A dark wood." })];
        Assert.Throws<OperationCanceledException>(() => Finder.Find(map, steps, 1, stop.Token));
        Finder.Find(map, steps, 1); // and the next one works
    }

    [Fact]
    public void Relocate_takes_no_room_that_is_gone()
    {
        _map.SetCurrentRoom(1);
        Assert.False(_map.Tracker.Relocate(987654));
        _map.Editor.DeleteRoom(5);
        Assert.False(_map.Tracker.Relocate(5));
        Assert.Equal(1, _map.CurrentRoomId);
    }

    [Fact]
    public void The_stamp_changes_with_moves_and_changes_of_room()
    {
        _map.SetCurrentRoom(1);
        var stamp = _map.Tracker.LocationStamp;
        _map.ExpectLook(MapLookMode.FindLike);
        Show("Somewhere else. It rains.", "north");
        Assert.Equal(stamp, _map.Tracker.LocationStamp);
        _map.Tracker.NotifyMove("e");
        Assert.NotEqual(stamp, stamp = _map.Tracker.LocationStamp);
        _map.SetCurrentRoom(5);
        Assert.NotEqual(stamp, _map.Tracker.LocationStamp);
    }
}
