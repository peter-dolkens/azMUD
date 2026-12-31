using AzMud.Core.Mapping;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.Walking;

namespace AzMud.Mapper.Tests;

/// <summary><c>#LOOK</c> (Refresh current room) loads the exits the MUD lists: it adds the missing ones and takes the unexplored ones that are not there off the map.</summary>
public sealed class LookExitsTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);

    [Fact]
    public void Look_removes_unexplored_exits_the_MUD_does_not_list_and_keeps_links()
    {
        _map.Editor.AddStub(5, MapDir.NorthEast);
        _map.Editor.AddStub(5, MapDir.Other, "climb");
        var links = _map.Database.ExitsFrom(5).Where(e => !e.IsStub).Select(e => e.Id).ToArray();
        Assert.NotEmpty(links);
        Look("north", "southwest");
        Assert.Equal([MapDir.SouthWest], Stubs());
        Assert.Equal(links, _map.Database.ExitsFrom(5).Where(e => !e.IsStub).Select(e => e.Id));
        _map.Editor.Undo();
        Assert.Contains(MapDir.NorthEast, Stubs());
    }

    /// <summary>A MUD that shows no exits (a dark room, "Exits: none") says nothing about the unexplored ones: cMUD keeps them.</summary>
    [Fact]
    public void Look_that_lists_no_exits_takes_none_away()
    {
        _map.Editor.AddStub(5, MapDir.NorthEast);
        Look();
        Assert.Equal([MapDir.NorthEast], Stubs());
        Look(null);
        Assert.Equal([MapDir.NorthEast], Stubs());
        Assert.Equal("Room 5", _map.CurrentRoomId == 5 ? _map.Database.GetRoom(5)!.Name : "");
    }

    /// <summary>Refresh is the same in Follow and in Map mode; just walking into a room takes nothing away in either.</summary>
    [Theory]
    [InlineData(MapperMode.Follow)]
    [InlineData(MapperMode.Map)]
    public void Only_a_look_removes_exits_in_either_mode(MapperMode mode)
    {
        _map.WalkMode = (int)WalkMode.Safe; // rooms are followed as they arrive
        _map.Tracker.Mode = mode;
        _map.Editor.AddStub(5, MapDir.NorthEast);
        var links = _map.Database.ExitsFrom(5).Count(e => !e.IsStub);
        _map.SetCurrentRoom(4);
        _map.NotifyMove("e");
        _map.Tracker.OnRoomInfo(Seen("north", "west"));
        Assert.Equal(5, _map.CurrentRoomId);
        Assert.Equal([MapDir.NorthEast], Stubs());

        Look("north", "west");
        Assert.Empty(Stubs());
        Assert.Equal(links, _map.Database.ExitsFrom(5).Count(e => !e.IsStub));
    }

    /// <summary>An unexplored exit that is a command of its own stays while the MUD lists it.</summary>
    [Fact]
    public void Look_keeps_the_unexplored_commands_the_MUD_lists()
    {
        _map.Editor.AddStub(5, MapDir.Other, "climb");
        _map.Editor.AddStub(5, MapDir.Other, "dive");
        Look("north", "Climb");
        Assert.Equal(["climb"], _map.Database.ExitsFrom(5).Where(e => e.IsStub).Select(e => e.Command));
    }

    private MapDir[] Stubs() => _map.Database.ExitsFrom(5).Where(e => e.IsStub).Select(e => e.Direction).ToArray();

    private static RoomObservation Seen(params string[]? exits) =>
        new() { Name = "Room 5", Exits = exits?.Select(e => new ObservedExit(e)).ToList() };

    private void Look(params string[]? exits)
    {
        _map.SetCurrentRoom(5);
        _map.Tracker.PendingLook = MapLookMode.Reload;
        _map.Tracker.OnRoomInfo(Seen(exits));
    }
}
