using System.Globalization;
using AzMud.App.Preferences;
using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Mapper.Model;
using AzMud.Mapper.UI;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// Map Preferences (cMUD's mapper preferences window, <c>docs/reference/cmud-map-preferences-ui.md</c>): cMUD's
/// categories and tabs, the entry points, where each option is saved (the map's .ini, the zone, the session), OK /
/// Apply / Cancel, and that it holds every option of the Map Properties dialog and of Preferences › Mapper it replaces.
/// </summary>
public class MapPreferencesTests
{
    private static MapPreferencesViewModel Create(LoopbackHarness h, string? page = null, bool withMap = true) =>
        new(new MapPreferencesContext(withMap ? h.Mapper.Map : null, withMap ? h.MapperView.View.Zone : null,
            h.ViewModel.CreatePreferencesContext(h.ViewModel.Active)), page);

    /// <summary>The ids on each tab, in order ("Category/Page" → ids).</summary>
    private static Dictionary<string, List<string>> IdsByTab(MapPreferencesViewModel vm)
    {
        var result = new Dictionary<string, List<string>>();
        foreach (var page in vm.Nodes.SelectMany(n => n.Children))
        {
            vm.SelectedNode = page;
            result[page.Path] = vm.VisibleItems.Select(i => i.Definition.Id).ToList();
        }
        return result;
    }

    [AvaloniaFact]
    public async Task Categories_and_tabs_are_cMUDs_in_cMUDs_order_with_azMUDs_own_tabs_last()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = Create(h);
        Assert.Equal("Map Preferences", vm.Title);
        Assert.Equal(["Appearance", "Configuration", "Interface", "Strings and Doors", "Speedwalking"], vm.Nodes.Select(n => n.Category));
        Assert.Equal(["General", "Colors"], vm.Nodes[0].Children.Select(c => c.Page));
        Assert.Equal(["Room Name", "Room Description", "Room Exits", "MUD Prompt", "Room data", "Failed moves"], vm.Nodes[1].Children.Select(c => c.Page));
        // cMUD's Interface, Strings and Doors and Speedwalking have no tabs.
        foreach (var node in vm.Nodes.Skip(2))
        {
            vm.SelectedCategory = node;
            Assert.Single(node.Children);
            Assert.False(vm.ShowTabs);
        }
        vm.SelectedCategory = vm.Nodes[1];
        Assert.True(vm.ShowTabs);
        Assert.Equal("Room Name", vm.SelectedNode!.Page); // a category shows its first tab
        // azMUD's own tabs are marked, and come after cMUD's.
        Assert.Equal([false, false, false, false, true, true], vm.Nodes[1].Children.Select(c => c.IsAzMud));
        Assert.All(vm.Nodes.Where(n => n.Category != "Configuration").SelectMany(n => n.Children), c => Assert.False(c.IsAzMud));
        // Every category has an icon of its own.
        var icons = vm.Nodes.Select(n => AzMud.App.Styles.PreferenceIcons.ForCategory(n.Category)).ToList();
        Assert.DoesNotContain(AzMud.App.Styles.PreferenceIcons.ForCategory("No such category"), icons);
        Assert.Equal(icons.Count, icons.Distinct().Count());
    }

    [AvaloniaFact]
    public async Task Every_former_Map_Properties_and_Mapper_preference_is_there_exactly_once()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = Create(h);
        var byTab = IdsByTab(vm);
        var shown = byTab.Values.SelectMany(ids => ids).ToList();
        Assert.Equal(shown.Count, shown.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        // The Map Properties dialog's options (the map's .ini) and the displayed zone's grid spacing.
        string[] mapProperties =
        [
            "UseRoomName", "ShowRoomNum", "ShowTested", "DrawDoNotEnter", "FillAbove", "FillBelow", "ShowGrid", "Snap", "DragSelect",
            "ConnectStub", "AlwaysConnect", "AutoDoor", "SaveDoorPath", "LookCommand", "GridXInc", "GridYInc",
            // Added with the Auto Connect, door and interface options (October 2026).
            "ShowOutput", "AutoConnect", "AutoConnectKeypad", "RoomHint", "DefDoor", "SendDoorDir",
            // Center map after every movement (December 2026).
            "AutoCenter",
            // Added with the appearance and speedwalking options (October 2026).
            "ColorvNum", "RealCol", "FontName", "FontSize", "FontStyle", "FontCol", "Color", "RoomCol", "LineCol", "BelowCol", "AboveCol",
            "SelectCol", "GridCol", "PromptStepSafe", "PromptStepSlow", "BlankPrompt", "DoubleSpeed", "WalkRefresh", "ShowPath", "WarnWalk",
            "WarnWalkSteps",
            // Zone list: nested or flat (December 2026).
            "FlatZone",
            // Added with the shared maps and the door strings (October 2026).
            "TrackWindow", "DoorString", "LockedDoorString",
            // "Open doors while walking" moved off cMUD's AutoDoor (Auto Door creation) to a key of its own (October 2026).
            "OpenDoors",
            // The look of cMUD and zMUD (Map style) and its room edge colours (December 2026).
            "ClassicLook", "MapHighlightColor", "MapDimColor",
        ];
        // Preferences › Mapper (Room capture, Failed moves, Walking and display) and Protocols › GMCP room data, with
        // cMUD's Slow walking options (also on Preferences › Scripting).
        var mapperPrefs = PreferenceCatalog.Default.Definitions.Where(d => d.MapPreference).Select(d => d.Id).ToList();
        Assert.Contains("MapCapture", mapperPrefs);
        Assert.Contains("MapCmudColors", mapperPrefs);
        Assert.Contains("GmcpRoomPackage", mapperPrefs);
        string[] alsoInPreferences = ["WalkTimeout", "AbortWalk", "SpeedwalkRun"];
        Assert.Equal(mapProperties.Concat(mapperPrefs).Concat(alsoInPreferences).Order(StringComparer.OrdinalIgnoreCase),
            shown.Order(StringComparer.OrdinalIgnoreCase));

        // On their tabs, cMUD's options first (in cMUD's order), then azMUD's own.
        Assert.Equal(["ShowTested", "ShowRoomNum", "DrawDoNotEnter", "TrackWindow", "ColorvNum", "RealCol", "FontName", "FontSize", "FontStyle", "FontCol",
            "ClassicLook", "UseRoomName", "ShowGrid"], byTab["Appearance/General"]);
        Assert.Equal(["Color", "RoomCol", "LineCol", "BelowCol", "AboveCol", "SelectCol", "FillBelow", "FillAbove", "GridCol", "MapHighlightColor", "MapDimColor", "MapCmudColors"],
            byTab["Appearance/Colors"]);
        Assert.Equal(["MapCaptureName", "MapNameLine", "MapVnumPattern", "MapNameAfterPrompt", "MapNamePeriod", "MapNameProperCase", "MapNameColor",
            "MapNamePattern"], byTab["Configuration/Room Name"]);
        Assert.Equal(["MapCaptureDesc"], byTab["Configuration/Room Description"]);
        Assert.Equal(["MapExitsMultiline", "MapExitsInPrompt", "MapExitsInName", "MapExitPattern", "MapExitsFirst"], byTab["Configuration/Room Exits"]);
        Assert.Equal(["MapAutoPrompt", "MapPromptChar", "MapPromptPattern", "PromptStepSafe", "PromptStepSlow", "BlankPrompt", "MapBlankLineEnds"],
            byTab["Configuration/MUD Prompt"]);
        Assert.Equal("MapCapture", byTab["Configuration/Room data"][0]);
        Assert.Equal(["MapFailures"], byTab["Configuration/Failed moves"]);
        Assert.Equal(["Snap", "ShowOutput", "AutoConnect", "AutoConnectKeypad", "ConnectStub", "RoomHint", "FlatZone", "DragSelect", "AlwaysConnect",
            "GridXInc", "GridYInc"], byTab["Interface/Interface"]);
        Assert.Equal(["DoorString", "LockedDoorString", "DefDoor", "SendDoorDir", "AutoDoor", "LookCommand", "OpenDoors"], byTab["Strings and Doors/Strings and Doors"]);
        Assert.Equal(["MapWalkMode", "MapStepConfirm", "AutoCenter", "DoubleSpeed", "WalkRefresh", "ShowPath", "SaveDoorPath", "WarnWalk", "MapUseVnum",
            "MapSafeBurst", "SpeedwalkRun", "MapMazeStop", "WarnWalkSteps", "MapRecordVnums", "WalkTimeout", "AbortWalk"], byTab["Speedwalking/Speedwalking"]);

        // cMUD's labels, and azMUD's own options marked; the IDs say where the value is kept.
        Assert.Equal("Show untested links as gray", vm.Item("ShowTested")!.Label);
        Assert.Equal("Solid below", vm.Item("FillBelow")!.Label);
        Assert.Equal("Look Command", vm.Item("LookCommand")!.Label);
        Assert.Equal("Room Name", vm.Item("MapCaptureName")!.Label);
        Assert.Equal("Speedwalking Mode", vm.Item("MapWalkMode")!.Label);
        Assert.Equal("Maximum steps in Safe mode", vm.Item("MapSafeBurst")!.Label);
        Assert.Equal("ini: ShowTested", vm.Item("ShowTested")!.IdText);
        Assert.Equal("ini: UseRoomName · azMUD", vm.Item("UseRoomName")!.IdText);
        Assert.Equal("zone: GridXInc · azMUD", vm.Item("GridXInc")!.IdText);
        Assert.Equal("%pref(MapCaptureName)", vm.Item("MapCaptureName")!.IdText);
        Assert.Equal("%pref(MapNameColor) · azMUD", vm.Item("MapNameColor")!.IdText);
        Assert.Equal("%pref(WalkTimeout)", vm.Item("WalkTimeout")!.IdText); // cMUD's own, from its Scripting tab
        vm.ShowPage("Interface");
        Assert.Equal(["", "Auto Connect", "", "azMUD options", "Grid of the zone " + h.MapperView.View.Zone!.Name], vm.Groups.Select(g => g.Title));
    }

    [AvaloniaFact]
    public async Task Each_tab_says_where_its_options_are_saved()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = Create(h);
        var ini = Path.GetFileName(Path.ChangeExtension(h.Mapper.Map!.Database.FilePath!, ".ini"));
        Assert.Equal($"Saved in {ini}: every session that uses this map.", vm.ScopeText);
        Assert.Equal(MapPreferenceStore.Ini, vm.StoreOf(vm.Item("ShowTested")!.Definition));
        vm.ShowPage("Configuration/Room Name");
        Assert.Equal("Saved with this session.", vm.ScopeText);
        // A tab with options of both kinds names the others, and their rows say so.
        vm.ShowPage("Appearance/Colors");
        Assert.StartsWith($"Saved in {ini}: every session that uses this map. Use cMUD's colours", vm.ScopeText);
        Assert.EndsWith(": saved with this session.", vm.ScopeText);
        Assert.Equal("Saved with this session.", vm.Item("MapCmudColors")!.SourceNote);
        Assert.Equal("", vm.Item("FillBelow")!.SourceNote);
        vm.ShowPage("Speedwalking");
        Assert.StartsWith("Saved with this session. Center map after every movement, Speedwalk when double-click on room, Update map on each step, Highlight speedwalk path, " +
                          "Add door commands to Saved Paths, Warn about long speedwalks, A long speedwalk has more than: saved in ", vm.ScopeText);
        Assert.Equal($"Saved in {ini}.", vm.Item("SaveDoorPath")!.SourceNote);
        Assert.Contains("Preferences › Scripting › Slow walking", vm.Item("WalkTimeout")!.SourceNote);
        vm.ShowPage("Interface");
        Assert.Contains("Grid X spacing, Grid Y spacing: saved with the zone", vm.ScopeText);
        // While searching, the rows say it (the tabs' lines are hidden).
        vm.SearchText = "spacing";
        Assert.False(vm.HasScopeText);
        Assert.Equal(["GridXInc", "GridYInc"], vm.VisibleItems.Select(i => i.Definition.Id));
        Assert.Equal("Interface", vm.Groups.Single().Title);
    }

    [AvaloniaFact]
    public async Task Edit_Map_Properties_and_Config_Configuration_Settings_open_it_at_their_pages()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var mapper = h.MapperView;
        h.Windows.EditMapPreferences = null; // Cancel
        await mapper.ShowMapPropertiesCommand.ExecuteAsync(null);
        await mapper.ShowConfigurationSettingsCommand.ExecuteAsync(null);
        await mapper.ShowPreferencesCommand.ExecuteAsync(null); // the ⋯ menu, Options › Map Preferences
        Assert.Equal(["Appearance/General", "Configuration/Room Name", "Appearance/General"],
            h.Windows.MapPreferencesDialogs.Select(d => d.SelectedNode!.Path));
        Assert.All(h.Windows.MapPreferencesDialogs, d => Assert.False(d.HasApplied));

        // The Preferences window's Mapper page is a link to it; so is GMCP room data (to Room data).
        var prefs = h.ViewModel.CreatePreferencesViewModel("Mapper", sessionScope: true);
        Assert.True(prefs.HasLink);
        Assert.True(prefs.OpenLinkCommand.CanExecute(null));
        await prefs.OpenLinkCommand.ExecuteAsync(null);
        Assert.Equal("Appearance/General", h.Windows.MapPreferencesDialogs[^1].SelectedNode!.Path);
        prefs.ShowPage("Protocols/GMCP room data");
        await prefs.OpenLinkCommand.ExecuteAsync(null);
        Assert.Equal("Configuration/Room data", h.Windows.MapPreferencesDialogs[^1].SelectedNode!.Path);
        // Without a map, the map's options cannot be changed and it opens at Configuration.
        var noMap = Create(h, withMap: false);
        Assert.Equal("Configuration/Room Name", noMap.SelectedNode!.Path);
        noMap.ShowPage("Appearance");
        Assert.All(noMap.VisibleItems.Where(i => noMap.StoreOf(i.Definition) == MapPreferenceStore.Ini), i => Assert.True(i.IsReadOnly));
        Assert.Contains("No map is open", noMap.Item("ShowTested")!.SourceNote);
        Assert.False(noMap.Item("MapCmudColors")!.IsReadOnly);
    }

    [AvaloniaFact]
    public async Task Apply_and_OK_store_the_maps_options_in_its_ini_and_the_sessions_in_the_profile()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var map = h.Mapper.Map!;
        var ini = Path.ChangeExtension(map.Database.FilePath!, ".ini");
        var zone = h.MapperView.View.Zone!;
        var vm = Create(h);
        var applied = 0;
        vm.Applied += () => applied++;

        ((BoolPreferenceItem)vm.Item("UseRoomName")!).IsChecked = true;
        ((BoolPreferenceItem)vm.Item("DragSelect")!).IsChecked = false;
        ((IntegerPreferenceItem)vm.Item("GridYInc")!).Number = 60;
        ((BoolPreferenceItem)vm.Item("MapNamePeriod")!).IsChecked = true;
        ((IntegerPreferenceItem)vm.Item("WalkTimeout")!).Number = 7000;
        Assert.Equal(5, vm.ChangeCount);
        Assert.False(map.Preferences.UseRoomName); // nothing is stored before Apply
        Assert.False(h.Profile.Options.ContainsKey("azmud.mapper.capture.name.period"));

        vm.ApplyCommand.Execute(null);
        Assert.Equal(1, applied);
        Assert.True(vm.HasApplied);
        Assert.False(vm.HasChanges);
        // The map's: its .ini (every session using the map), and the zone's grid.
        Assert.True(map.Preferences.UseRoomName);
        Assert.False(map.Preferences.DragSelect);
        var text = File.ReadAllText(ini);
        Assert.Contains("UseRoomName=1", text);
        Assert.Contains("DragSelect=0", text);
        Assert.Equal(60, zone.GridYInc);
        Assert.DoesNotContain(h.Profile.Options.Keys, k => k.Contains("UseRoomName", StringComparison.OrdinalIgnoreCase));
        // The session's: the profile (and %pref reads them), applied to the session's mapper.
        Assert.Equal("1", h.Profile.Options["azmud.mapper.capture.name.period"]);
        Assert.Equal("7000", h.Profile.Options["azmud.mapper.walk.timeout"]);
        Assert.True(h.Mapper.Settings.NameEndsWithPeriod);
        Assert.Equal("1", h.ViewModel.Prefs.Script(h.Profile, "MapNamePeriod", null));
        Assert.DoesNotContain("NamePeriod", text, StringComparison.OrdinalIgnoreCase);

        // OK stores the rest and closes.
        var closed = (bool?)null;
        vm.CloseRequested += ok => closed = ok;
        ((BoolPreferenceItem)vm.Item("ShowRoomNum")!).IsChecked = true;
        vm.OkCommand.Execute(null);
        Assert.True(closed);
        Assert.True(vm.Accepted);
        Assert.True(map.Preferences.ShowRoomNum);
        Assert.Equal(2, applied);

        // %pref still reads and writes the mapper's preferences, and the window shows what it wrote.
        h.ViewModel.Prefs.Script(h.Profile, "MapCapture", "Text");
        Assert.Equal("Text", ((ChoicePreferenceItem)Create(h).Item("MapCapture")!).Selected!.Value);
    }

    /// <summary>
    /// Appearance › Map style and the room edge colours, Interface › Flat view of the zone list and Speedwalking › Center
    /// map after every movement: they work as soon as they are applied, and in the next session that opens the map.
    /// </summary>
    [AvaloniaFact]
    public async Task The_map_style_edge_colours_flat_zone_list_and_centring_work_at_once_and_when_the_map_is_opened_again()
    {
        var edges = (Light: Color.FromRgb(0x12, 0xAB, 0x34), Dark: Color.FromRgb(0xAB, 0x12, 0x78));
        await using var h = await LoopbackHarness.StartAsync(createMap: MapWithSubZone);
        var ini = Path.ChangeExtension(h.Mapper.Map!.Database.FilePath!, ".ini");
        var window = new MapHostWindow { DataContext = h.MapperView, Width = 900, Height = 700 };
        window.Show();
        Ui.Drain();
        Assert.Equal((false, false), (Shows(h, edges.Light), Shows(h, edges.Dark)));
        Assert.True(Nested(h));
        Assert.False(await CentresAsync(h));

        var vm = Create(h);
        Assert.Equal("cMUD", ((ChoicePreferenceItem)vm.Item("ClassicLook")!).Selected!.Value);
        ((ColorPreferenceItem)vm.Item("MapHighlightColor")!).Text = "#12AB34";
        ((ColorPreferenceItem)vm.Item("MapDimColor")!).Text = "#AB1278";
        ((BoolPreferenceItem)vm.Item("FlatZone")!).IsChecked = true;
        ((BoolPreferenceItem)vm.Item("AutoCenter")!).IsChecked = true;
        vm.ApplyCommand.Execute(null);
        Ui.Drain();
        Assert.Equal((true, true), (Shows(h, edges.Light), Shows(h, edges.Dark)));
        Assert.False(Nested(h));
        Assert.True(await CentresAsync(h));

        // The next session on the map.
        await using (var again = await LoopbackHarness.StartAsync(createMap: path => { MapWithSubZone(path); File.Copy(ini, Path.ChangeExtension(path, ".ini"), true); }))
        {
            var second = new MapHostWindow { DataContext = again.MapperView, Width = 900, Height = 700 };
            second.Show();
            Ui.Drain();
            Assert.Equal((true, true), (Shows(again, edges.Light), Shows(again, edges.Dark)));
            Assert.False(Nested(again));
            Assert.True(await CentresAsync(again));
            Assert.Equal("#AB1278", ((ColorPreferenceItem)Create(again).Item("MapDimColor")!).Text, ignoreCase: true);
            second.Close();
        }

        // azMUD's style has no raised edges, now and next time.
        vm = Create(h);
        var style = (ChoicePreferenceItem)vm.Item("ClassicLook")!;
        style.Selected = style.Choices.Single(c => c.Value == "azMUD");
        vm.ApplyCommand.Execute(null);
        Ui.Drain();
        Assert.Equal((false, false), (Shows(h, edges.Light), Shows(h, edges.Dark)));
        window.Close();
        await using var third = await LoopbackHarness.StartAsync(createMap: path => { MapWithSubZone(path); File.Copy(ini, Path.ChangeExtension(path, ".ini"), true); });
        Assert.Equal((false, false), (Shows(third, edges.Light), Shows(third, edges.Dark)));
        Assert.Equal("azMUD", ((ChoicePreferenceItem)Create(third).Item("ClassicLook")!).Selected!.Value);
    }

    /// <summary>A map whose .ini was written before there was a Map style is shown in cMUD's look.</summary>
    [AvaloniaFact]
    public async Task A_map_with_an_older_ini_is_shown_in_cMUDs_look()
    {
        await using var h = await LoopbackHarness.StartAsync(createMap: path =>
        {
            LoopbackMud.CreateMap(path);
            File.WriteAllText(Path.ChangeExtension(path, ".ini"), "[Options]\r\nShowTested=1\r\n[Colors]\r\nHighlightColor=3451666\r\n");
        });
        Assert.True(h.Mapper.Map!.Preferences.ShowTested); // the .ini was read
        Assert.True(Shows(h, Color.FromRgb(0x12, 0xAB, 0x34)));
        Assert.Equal("cMUD", ((ChoicePreferenceItem)Create(h).Item("ClassicLook")!).Selected!.Value);
    }

    private static void MapWithSubZone(string path)
    {
        var db = LoopbackMud.CreateMap(path);
        db.CreateZone("Cellar", db.Zones.Single().Id);
        db.Save();
    }

    private static bool Nested(LoopbackHarness h) => h.MapperView.ZoneItems.Single(z => z.Name == "Cellar").Guides is { Count: > 0 };

    /// <summary>The colour is somewhere on the map as it is drawn.</summary>
    private static bool Shows(LoopbackHarness h, Color color)
    {
        using var bmp = MapImageExporter.Render(h.MapperView.View, new Avalonia.PixelSize(500, 400));
        var pixels = new byte[500 * 400 * 4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { bmp.CopyPixels(new Avalonia.PixelRect(0, 0, 500, 400), handle.AddrOfPinnedObject(), pixels.Length, 500 * 4); }
        finally { handle.Free(); }
        var (first, third) = bmp.Format == Avalonia.Platform.PixelFormats.Rgba8888 ? (color.R, color.B) : (color.B, color.R);
        for (var i = 0; i < pixels.Length; i += 4)
            if (pixels[i] == first && pixels[i + 1] == color.G && pixels[i + 2] == third) return true;
        return false;
    }

    /// <summary>Goes a room east and back in the middle of the view: does the view move with it?</summary>
    private static async Task<bool> CentresAsync(LoopbackHarness h)
    {
        var view = h.MapperView.View;
        h.MapperView.FollowCurrentRoom = true;
        h.Mapper.Teleport(h.Key(1001));
        Ui.Drain();
        view.Scale = 0.1;
        view.CenterOnRoom(h.Key(1001));
        var before = view.Center;
        h.ViewModel.Input.Submit("east");
        await Ui.WaitUntil(() => h.CurrentVnum != 1001 && view.CurrentRoomId == h.Mapper.Map!.CurrentRoomId, what: "the room to the east");
        Ui.Drain();
        var room = h.Mapper.Map!.Database.GetRoom(view.CurrentRoomId)!;
        Assert.True(view.IsFullyVisible(room.Id));
        var moved = view.Center != before;
        if (moved) Assert.Equal(new Avalonia.Point(room.X, room.Y), view.Center);
        h.ViewModel.Input.Submit("west");
        await Ui.WaitUntil(() => h.CurrentVnum == 1001, what: "back");
        return moved;
    }

    [AvaloniaFact]
    public async Task Cancel_discards_what_was_not_applied()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var map = h.Mapper.Map!;
        var zone = h.MapperView.View.Zone!;
        var before = File.Exists(Path.ChangeExtension(map.Database.FilePath!, ".ini")) ? File.ReadAllText(Path.ChangeExtension(map.Database.FilePath!, ".ini")) : null;
        h.Windows.EditMapPreferences = null;
        var vm = Create(h);
        ((BoolPreferenceItem)vm.Item("ShowTested")!).IsChecked = true;
        ((IntegerPreferenceItem)vm.Item("GridXInc")!).Number = 400;
        ((TextPreferenceItem)vm.Item("MapPromptPattern")!).Text = "^> $";
        var closed = (bool?)null;
        vm.CloseRequested += ok => closed = ok;
        vm.CancelCommand.Execute(null);
        Assert.False(closed);
        Assert.False(vm.Accepted);
        Assert.False(vm.HasApplied);
        Assert.False(map.Preferences.ShowTested);
        Assert.Equal(MapZone.DefaultRoomSize, zone.GridXInc > 0 ? zone.GridXInc : MapZone.DefaultRoomSize);
        Assert.False(h.Profile.Options.ContainsKey("azmud.mapper.capture.prompt.pattern"));
        Assert.Equal(before, File.Exists(Path.ChangeExtension(map.Database.FilePath!, ".ini")) ? File.ReadAllText(Path.ChangeExtension(map.Database.FilePath!, ".ini")) : null);
        // A fresh window shows the stored values, not the discarded edits.
        var again = Create(h);
        Assert.False(((BoolPreferenceItem)again.Item("ShowTested")!).IsChecked);
        Assert.Equal(MapZone.DefaultRoomSize.ToString(CultureInfo.InvariantCulture), again.Item("GridXInc")!.Value);
    }

    [AvaloniaFact]
    public async Task The_window_renders_every_tab_without_binding_errors_with_the_unified_title_bar_on_macOS()
    {
        await using var h = await LoopbackHarness.StartAsync();
        using var errors = new BindingErrors();
        var vm = Create(h);
        var window = new MapPreferencesWindow { DataContext = vm, Width = 900, Height = 600 };
        window.Show();
        try
        {
            Ui.Drain();
            Assert.Equal("Map Preferences", window.Title);
            Assert.Equal(PlatformInfo.IsMacOS, window.ExtendClientAreaToDecorationsHint);
            Assert.Equal(PlatformInfo.IsMacOS, window.Classes.Contains("mac"));
            foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Dark, Avalonia.Styling.ThemeVariant.Light })
            {
                window.RequestedThemeVariant = theme;
                foreach (var node in vm.Nodes.SelectMany(n => n.Children))
                {
                    vm.SelectedNode = node;
                    Ui.Drain();
                    Assert.Contains(window.GetVisualDescendants().OfType<ContentControl>(), c => c.Content is PreferenceItemViewModel);
                    Assert.Equal(vm.ScopeText, window.FindControl<TextBlock>("ScopeText")!.Text);
                    Shot(window, $"map-{theme}-{node.Path.Replace('/', '-').Replace(' ', '-')}.png");
                }
            }
            // The category list and the tabs are the Preferences window's.
            var categories = window.FindControl<ListBox>("Categories")!;
            var tabs = window.FindControl<ListBox>("Tabs")!;
            categories.SelectedItem = vm.Nodes[1];
            Ui.Drain();
            Assert.Equal("Configuration/Room Name", vm.SelectedNode!.Path);
            Assert.Same(vm.SelectedNode, tabs.SelectedItem);
            tabs.SelectedIndex = 3;
            Ui.Drain();
            Assert.Equal("Configuration/MUD Prompt", vm.SelectedNode!.Path);
            // An edit shows in the status line; OK, Apply and Cancel are there.
            ((BoolPreferenceItem)vm.Item("MapAutoPrompt")!).IsChecked = false;
            Ui.Drain();
            Assert.Equal("1 change: OK or Apply stores it.", window.FindControl<TextBlock>("ChangesStatus")!.Text);
            Assert.True(window.FindControl<Button>("ApplyButton")!.IsEnabled);
            window.Width = 700; // narrow: the larger editors go under their label
            Ui.Drain();
            Assert.Contains("narrow", window.Classes);
            Shot(window, "map-narrow.png");
        }
        finally
        {
            window.Close();
        }
        Assert.Empty(errors.Errors);
    }

    private static void Shot(Window window, string name)
    {
        using var frame = window.CaptureRenderedFrame()!;
        if (Environment.GetEnvironmentVariable("AZMUD_PREFS_SHOTS") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            frame.Save(Path.Combine(dir, name), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
    }
}
