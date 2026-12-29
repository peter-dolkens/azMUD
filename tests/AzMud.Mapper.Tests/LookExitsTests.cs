using AzMud.Core.Mapping;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;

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

    private MapDir[] Stubs() => _map.Database.ExitsFrom(5).Where(e => e.IsStub).Select(e => e.Direction).ToArray();

    private void Look(params string[] exits)
    {
        _map.SetCurrentRoom(5);
        _map.Tracker.PendingLook = MapLookMode.Reload;
        _map.Tracker.OnRoomInfo(new RoomObservation { Name = "Room 5", Exits = exits.Select(e => new ObservedExit(e)).ToList() });
    }
}
