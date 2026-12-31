using AzMud.App.Tests.Support;
using AzMud.Core.Mapping;
using AzMud.Mapper.Tracking;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>Actions › Find Likely Location on MUD (<c>#FINDLIKE</c>): the search runs beside the window, and in Map mode the user has the last word.</summary>
public class FindLikelyLocationTests
{
    private const string Weather = "Rain falls from a leaden sky. ";

    /// <summary>The MUD's answer to the look, without a room number: the Market (1004) as it is on the map, but for the weather.</summary>
    private static List<string> Ask(LoopbackHarness h, string? text = null)
    {
        var said = new List<string>();
        h.Mapper.StatusChanged += (_, s) => said.Add(s);
        Answer(h, text);
        return said;
    }

    private static void Answer(LoopbackHarness h, string? text = null)
    {
        var map = h.Mapper.Map!;
        map.ExpectLook(MapLookMode.FindLike);
        map.OnRoomInfo(new RoomObservation
        {
            Name = "Under the rain", Description = text ?? Weather + map.Database.GetRoom(h.Key(1004))!.Description, Source = "Text",
        });
    }

    private static async Task<LoopbackHarness> StartAsync(MapperMode mode)
    {
        var h = await LoopbackHarness.StartAsync();
        h.Mapper.Map!.Database.GetRoom(h.Key(1004))!.Description = "Stalls of every colour fill the market. A fountain stands in the middle.";
        h.Mapper.Mode = mode;
        return h;
    }

    [AvaloniaFact]
    public async Task Follow_mode_moves_to_the_room_when_the_search_is_done()
    {
        await using var h = await StartAsync(MapperMode.Follow);
        var said = Ask(h);
        Assert.Equal(1001, h.CurrentVnum); // the search is not done here, on the window's thread
        Assert.Equal(["Looking for the room most like this one."], said);
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "the market found");
        Assert.StartsWith("Most likely you are at " + h.Mapper.Map!.Database.GetRoom(h.Key(1004))!.Name, said[^1]);
        Assert.Empty(h.Windows.Confirmations);
    }

    [AvaloniaTheory]
    [InlineData(true, 1004)]
    [InlineData(false, 1001)]
    public async Task Map_mode_asks_first(bool yes, int vnum)
    {
        await using var h = await StartAsync(MapperMode.Map);
        h.Windows.ConfirmAnswers.Enqueue(yes);
        var rooms = h.Mapper.Map!.NumRooms;
        var said = Ask(h);
        await Ui.WaitUntil(() => said.Count == 2, what: "the search's result");
        Assert.Contains("Move your position there?", Assert.Single(h.Windows.Confirmations));
        Assert.Equal(vnum, h.CurrentVnum);
        Assert.Equal(!yes, said[^1].Contains("Your position was not changed."));
        Assert.Equal(rooms, h.Mapper.Map!.NumRooms);
    }

    [AvaloniaFact]
    public async Task Map_mode_without_anybody_to_ask_only_says_which_room()
    {
        await using var h = await StartAsync(MapperMode.Map);
        h.Mapper.ConfirmLikelyRoom = null;
        var said = Ask(h);
        await Ui.WaitUntil(() => said.Count == 2, what: "the search's result");
        Assert.Contains("Your position was not changed.", said[^1]);
        Assert.Equal(1001, h.CurrentVnum);
    }

    [AvaloniaFact]
    public async Task A_move_made_before_the_answer_to_the_question_is_not_undone()
    {
        await using var h = await StartAsync(MapperMode.Map);
        var question = new TaskCompletionSource<bool>();
        var asked = false;
        h.Mapper.ConfirmLikelyRoom = _ =>
        {
            asked = true;
            return question.Task;
        };
        var said = Ask(h);
        await Ui.WaitUntil(() => asked, what: "the question");
        h.Mapper.Map!.SetCurrentRoom(h.Key(1007));
        question.SetResult(true);
        await Ui.WaitUntil(() => said.Count == 2, what: "the search's end");
        Assert.Equal("You moved before you answered, so your position was not changed. Try again.", said[^1]);
        Assert.Equal(1007, h.CurrentVnum);
    }

    [AvaloniaFact]
    public async Task A_move_made_during_the_search_makes_its_result_out_of_date()
    {
        await using var h = await StartAsync(MapperMode.Follow);
        var said = Ask(h);
        h.Mapper.Map!.SetCurrentRoom(h.Key(1007));
        await Ui.WaitUntil(() => said.Count == 2, what: "the search's end");
        Assert.Equal("You moved during the search, so its result was not used. Try again.", said[^1]);
        Assert.Equal(1007, h.CurrentVnum);
    }

    [AvaloniaFact]
    public async Task A_second_search_takes_the_place_of_the_first()
    {
        await using var h = await StartAsync(MapperMode.Follow);
        var said = Ask(h);
        Answer(h, "You float in the void. There is nothing here.");
        await Ui.WaitUntil(() => said.Count == 3, what: "the second search's end");
        await Ui.WaitUntil(() => h.Mapper.Map is not null);
        await Task.Delay(100);
        Assert.Equal("No room on the map is like this one.", said[^1]);
        Assert.Equal(3, said.Count); // nothing from the first
        Assert.Equal(1001, h.CurrentVnum);
    }

    [AvaloniaFact]
    public async Task Closing_the_map_ends_the_search()
    {
        await using var h = await StartAsync(MapperMode.Follow);
        var said = Ask(h);
        h.Mapper.Close();
        await Task.Delay(150);
        Assert.DoesNotContain(said, s => s.StartsWith("Most likely") || s.Contains("failed"));
    }

    [AvaloniaFact]
    public async Task Rooms_that_are_as_much_like_it_are_counted()
    {
        await using var h = await StartAsync(MapperMode.Follow);
        var db = h.Mapper.Map!.Database;
        var twin = db.GetRoom(h.Key(1007))!;
        twin.Name = db.GetRoom(h.Key(1004))!.Name;
        twin.Description = db.GetRoom(h.Key(1004))!.Description;
        var said = Ask(h);
        await Ui.WaitUntil(() => said.Count == 2, what: "the search's end");
        Assert.EndsWith("2 rooms are as much like it, and this is the nearest.", said[^1]);
    }

    [AvaloniaFact]
    public async Task The_menu_and_the_command_send_the_look_and_an_exact_match_is_taken_at_once()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var said = new List<string>();
        h.Mapper.StatusChanged += (_, s) => said.Add(s);
        h.MapperView.Teleport(h.Key(1007));
        h.MapperView.FindLikelyLocationCommand.Execute(null);
        await Ui.WaitUntil(() => h.CurrentVnum == 1001, what: "found from the menu");
        await Ui.WaitUntil(() => said.Any(s => s.StartsWith("You are at Town Square")), what: "said so");

        h.MapperView.Teleport(h.Key(1007));
        h.ViewModel.Input.Submit("#FINDLIKE");
        await Ui.WaitUntil(() => h.CurrentVnum == 1001, what: "found by the command");
        Assert.Equal(2, h.Mud.Received.Count(c => c == "look"));
    }

    [AvaloniaFact]
    public async Task With_the_mapper_off_the_menu_says_so_and_sends_nothing()
    {
        await using var h = await StartAsync(MapperMode.Off);
        var said = new List<string>();
        h.Mapper.StatusChanged += (_, s) => said.Add(s);
        Assert.False(h.Mapper.Look(MapLookMode.FindLike));
        Assert.StartsWith("The mapper is off.", Assert.Single(said));
        Assert.DoesNotContain("look", h.Mud.Received);
    }
}
