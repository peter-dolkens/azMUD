using System.Runtime.InteropServices;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.UI;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AzMud.Mapper.Tests;

/// <summary>
/// The map in cMUD's look and in azMUD's: the neighbouring levels, the dark theme, and the lines and rooms of a big zone
/// that are kept while it is panned, which must show every change as a map drawn from scratch does.
/// </summary>
[Collection(ReferenceMapCollection.Name)]
public sealed class CmudLookTests
{
    private static Task Ui(Action action) => HeadlessRenderApp.Session.Dispatch(action, CancellationToken.None);

    private static readonly Color Silver = Color.FromRgb(192, 192, 192);

    // ------------------------------------------------------------------ neighbouring levels

    /// <summary>Room A on level 0 far away; on level <paramref name="z"/> two linked rooms at (0, 0) and (240, 0), one with a stub south.</summary>
    private static MapViewModel OtherLevel(int z, MapPreferences prefs, MapTheme? theme = null)
    {
        var db = new MapDatabase();
        var editor = new MapEditor(db) { RecordUndo = false };
        var zone = db.CreateZone("Tower").Id;
        editor.AddRoom(zone, 0, 2400, 0);
        var west = editor.AddRoom(zone, 0, 0, z);
        var east = editor.AddRoom(zone, 240, 0, z);
        editor.LinkRooms(west.Id, MapDir.East, east.Id);
        editor.AddStub(west.Id, MapDir.South);
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false, Settings = MapRenderSettings.FromPreferences(prefs, theme) };
        vm.ShowZone(zone);
        vm.Level = 0;
        vm.Scale = 0.2; // 24-pixel rooms: a quarter of a room is 6 pixels
        vm.Center = default;
        return vm;
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(-1, false)]
    [InlineData(-1, true)]
    public Task The_levels_above_and_below_are_beside_their_place_solid_or_outlined_with_their_links(int z, bool solid) => Ui(() =>
    {
        var vm = OtherLevel(z, new MapPreferences { FillAbove = z > 0 && solid, FillBelow = z < 0 && solid });
        using var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400));
        // Above: to the upper left (182..205). Below: to the lower right (194..217).
        var at = 200 - z * 6;
        Assert.Equal(solid ? Silver : Colors.White, Pixel(bmp, at, at));
        foreach (var (dx, dy) in new[] { (0, -12), (-12, 0), (0, 11), (11, 0) }) Assert.Equal(Silver, Pixel(bmp, at + dx, at + dy));
        foreach (var (dx, dy) in new[] { (0, -13), (-13, 0), (12, 5) }) Assert.Equal(Colors.White, Pixel(bmp, at + dx, at + dy));
        // Their link is there, moved with them and one pixel wide; the unexplored exit south is not.
        Assert.Equal(1, Enumerable.Range(at - 8, 17).Count(y => Pixel(bmp, at + 24, y) != Colors.White));
        Assert.Equal(Silver, Pixel(bmp, at + 24, at));
        Assert.Equal(Colors.White, Pixel(bmp, at, at + 15));
    });

    [Fact]
    public Task A_level_further_away_is_not_drawn() => Ui(() =>
    {
        foreach (var z in new[] { 2, -2 })
        {
            using var bmp = MapImageExporter.Render(OtherLevel(z, new MapPreferences { FillAbove = true, FillBelow = true }), new PixelSize(400, 400));
            foreach (var at in new[] { 194, 200, 206 }) Assert.Equal(Colors.White, Pixel(bmp, at, at));
        }
    });

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(-1, false)]
    [InlineData(-1, true)]
    public Task In_the_azMUD_style_the_other_levels_are_shaded_in_place_only_when_chosen(int z, bool fill) => Ui(() =>
    {
        using var bmp = MapImageExporter.Render(OtherLevel(z, new MapPreferences { ClassicLook = false, FillAbove = fill, FillBelow = fill }), new PixelSize(400, 400));
        foreach (var (x, y) in new[] { (190, 190), (200, 200), (209, 209) })
            Assert.Equal(fill, Pixel(bmp, x, y) != Colors.White);
        foreach (var (x, y) in new[] { (184, 184), (215, 215) }) Assert.Equal(Colors.White, Pixel(bmp, x, y)); // where cMUD's look has them
    });

    [Fact]
    public Task In_the_dark_theme_rooms_keep_their_raised_edge_and_the_maps_own_edge_colours() => Ui(() =>
    {
        var vm = OtherLevel(0, new MapPreferences(), MapTheme.Dark);
        void Edges(Color light, Color dark)
        {
            using var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400));
            Assert.Equal((light, light), (Pixel(bmp, 200, 188), Pixel(bmp, 188, 200)));
            Assert.Equal((dark, dark), (Pixel(bmp, 200, 211), Pixel(bmp, 211, 200)));
            Assert.Equal(MapTheme.Dark.RoomFill, Pixel(bmp, 200, 200));
            Assert.Equal(MapTheme.Dark.Background, Pixel(bmp, 180, 180));
        }
        Edges(Colors.White, Color.FromRgb(160, 160, 160));
        vm.Settings = MapRenderSettings.FromPreferences(MapPreferences.Parse("[Colors]\r\nHighlightColor=255\r\nDimColor=65280\r\n"), MapTheme.Dark);
        Edges(Color.FromRgb(255, 0, 0), Color.FromRgb(0, 255, 0));
    });

    // ------------------------------------------------------------------ the kept lines and rooms of a big zone

    private static readonly PixelSize ViewSize = new(500, 400);

    /// <summary>The view drawn by a renderer.</summary>
    private static byte[] Draw(MapRenderer renderer, MapViewModel vm)
    {
        var size = new Size(ViewSize.Width, ViewSize.Height);
        using var bmp = new RenderTargetBitmap(ViewSize);
        using (var ctx = bmp.CreateDrawingContext()) renderer.Render(ctx, vm.State(size)!, size);
        var pixels = new byte[ViewSize.Width * ViewSize.Height * 4];
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try { bmp.CopyPixels(new PixelRect(ViewSize), pin.AddrOfPinnedObject(), pixels.Length, ViewSize.Width * 4); }
        finally { pin.Free(); }
        return pixels;
    }

    private static int Differences(byte[] a, byte[] b) =>
        Enumerable.Range(0, a.Length / 4).Count(p => !a.AsSpan(p * 4, 4).SequenceEqual(b.AsSpan(p * 4, 4)));

    /// <summary>
    /// A zone of 20 x 20 linked rooms (big enough for its lines to be kept) with a road of another colour, a dashed and a
    /// double one, and untested links; all rooms and links have the keys of their place: room = y * 20 + x + 1.
    /// </summary>
    private static (MapViewModel Vm, MapEditor Editor) BigZone()
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var editor = new MapEditor(db);
        var zone = editor.AddZone("Moor").Id;
        var rooms = new int[20, 20];
        for (var y = 0; y < 20; y++)
            for (var x = 0; x < 20; x++)
                rooms[x, y] = editor.AddRoom(zone, x * 240, y * 240, 0).Id;
        void Kind(int id, int color, LinkLineStyle style, int inner)
        {
            var kind = db.ExitKinds.Get(id)!;
            editor.SetProperty(kind, nameof(MapExitKind.Color), new CmudColor(color));
            editor.SetProperty(kind, nameof(MapExitKind.Style), (int)style);
            editor.SetProperty(kind, nameof(MapExitKind.InnerWidth), inner);
            editor.SetProperty(kind, nameof(MapExitKind.Flags), 0); // a road, not a door
        }
        Kind(1, 0x0000FF, LinkLineStyle.Dash, 0);
        Kind(2, 0xFF0000, LinkLineStyle.Solid, 2);
        for (var y = 0; y < 20; y++)
            for (var x = 0; x < 20; x++)
                foreach (var dir in new[] { MapDir.East, MapDir.South })
                {
                    var (dx, dy, _) = dir.Delta();
                    if (x + dx >= 20 || y + dy >= 20) continue;
                    var (there, back) = editor.LinkRooms(rooms[x, y], dir, rooms[x + dx, y + dy]);
                    foreach (var half in new[] { there, back! })
                    {
                        if (dir == MapDir.East && y % 5 is 1 or 2) editor.SetProperty(half, nameof(MapExit.KindId), y % 5);
                        if (y % 5 == 3) editor.SetProperty(half, nameof(MapExit.Tested), false);
                    }
                }
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false, Settings = MapRenderSettings.FromPreferences(new MapPreferences()) };
        vm.ShowZone(zone);
        vm.Scale = 0.1;
        vm.Center = new Point(2280, 2280);
        return (vm, editor);
    }

    [Theory]
    [InlineData("zoom")]
    [InlineData("move a room")]
    [InlineData("delete a room")]
    [InlineData("colour a room")]
    [InlineData("colour a road")]
    [InlineData("link and room edge colours")]
    [InlineData("dark theme")]
    [InlineData("untested links as others")]
    [InlineData("select rooms")]
    [InlineData("select a link")]
    [InlineData("select a dashed link")]
    [InlineData("walk path")]
    public Task Panning_a_big_zone_shows_a_change_as_a_map_drawn_afresh(string change) => Ui(() =>
    {
        var (vm, editor) = BigZone();
        var db = editor.Database;
        var middle = db.RoomsAt(vm.ZoneId, 2400, 2400, 0).Single(); // in view
        var dashed = db.RoomsAt(vm.ZoneId, 2400, 11 * 240, 0).Single();
        var kept = new MapRenderer();
        for (var i = 0; i < 3; i++) // the second frame at a zoom makes the lines and rooms that are kept
        {
            vm.PanBy(new Vector(3, 2));
            Draw(kept, vm);
        }
        var before = Draw(kept, vm);
        Assert.Equal(0, Differences(Draw(new MapRenderer(), vm), before));

        MapRenderSettings From(MapPreferences p, MapTheme? theme = null) => MapRenderSettings.FromPreferences(p, theme);
        switch (change)
        {
            case "zoom": vm.Scale = 0.13; break;
            case "move a room": editor.MoveRooms([middle.Id], 120, 120); break;
            case "delete a room": editor.DeleteRoom(middle.Id); break;
            case "colour a room": editor.SetProperty(middle, nameof(MapRoom.Color), new CmudColor(0x00FF00)); break;
            case "colour a road": editor.SetProperty(db.ExitKinds.Get(1)!, nameof(MapExitKind.Color), new CmudColor(0x00FF00)); break;
            case "link and room edge colours":
                vm.Settings = From(new MapPreferences { LineColor = new(0x0000FF), HighlightColor = new(0x00FFFF), DimColor = new(0xFF0000) });
                break;
            case "dark theme": vm.Settings = From(new MapPreferences(), MapTheme.Dark); break;
            case "untested links as others": vm.Settings = From(new MapPreferences { ShowTested = !new MapPreferences().ShowTested }); break;
            case "select rooms": vm.SelectRooms([middle.Id, dashed.Id]); break;
            case "select a link": vm.SelectExit(db.FindExit(middle.Id, MapDir.East)!.Id); break;
            case "select a dashed link": vm.SelectExit(db.FindExit(dashed.Id, MapDir.East)!.Id); break;
            case "walk path": vm.PathRoomIds = db.RoomsInZone(vm.ZoneId).Where(r => r.Y == 2400).Select(r => r.Id).ToList(); break;
        }
        // The frame after the change, the next ones (kept again), and while panning.
        for (var i = 0; i < 4; i++)
        {
            if (i > 1) vm.PanBy(new Vector(-5.4, 3.7));
            var now = Draw(kept, vm);
            Assert.Equal(0, Differences(Draw(new MapRenderer(), vm), now));
            if (i == 0) Assert.NotEqual(0, Differences(before, now));
        }

        // And back: nothing of the change stays behind.
        if (!change.StartsWith("select", StringComparison.Ordinal) && change != "walk path") return;
        vm.ClearSelection();
        vm.PathRoomIds = [];
        Assert.Equal(0, Differences(Draw(new MapRenderer(), vm), Draw(kept, vm)));
    });

    private static Color Pixel(RenderTargetBitmap bmp, int x, int y)
    {
        var buffer = new byte[4];
        unsafe
        {
            fixed (byte* p = buffer)
                bmp.CopyPixels(new PixelRect(x, y, 1, 1), (nint)p, 4, 4);
        }
        return bmp.Format == PixelFormat.Rgba8888
            ? Color.FromRgb(buffer[0], buffer[1], buffer[2])
            : Color.FromRgb(buffer[2], buffer[1], buffer[0]);
    }
}
