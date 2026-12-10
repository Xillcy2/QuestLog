using System.Numerics;
using Meitou.Data.Ui;
using UiTooltips = Meitou.Game.Ui.UiTooltips;
using QuestLog.Data;
using QuestLog.Live;
using QuestLog.Ui;
namespace QuestLog.Tests;

public class MapPinsTests
{
    static QuestSnapshot Snap(Catalog cat, IEnumerable<string> tracked, Dictionary<string, Vector3> towns, Func<QuestEntry, EntryState>? state = null,
        Vector3? centre = null) =>
        new(cat.Entries.ToDictionary(e => e.Id, e => state?.Invoke(e) ?? new EntryState(QuestStatus.Available, "", true, null)), tracked.ToHashSet(),
            new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<Meitou.Simulation.CharacterId, LoadedNpc>(),
            new Dictionary<Meitou.Simulation.CharacterId, LiveBounty>(), towns, centre, 1);

    static readonly UiRect Viewport = new(0, 0, 1000, 800), Bounds = new(-500, -500, 2000, 2000);
    static List<UiControl> Map() =>
        [new("MapImage", "ImageBox", Bounds, "", "", "", true, new Dictionary<string, string>(), default, Clip: Viewport)];

    [Fact]
    public void PinsTrackedAndSelectedWithTurnIns()
    {
        var cat = new Catalog([
            new QuestEntry { Id = "Bounties:seta", Group = QuestGroup.Bounties, Title = "Seta", Subject = "seta", HomeTowns = ["stack"],
                TurnIns = ["TurnIns:town:admag"] },
            new QuestEntry { Id = "TurnIns:town:admag", Group = QuestGroup.TurnIns, Title = "Guardian", HomeTowns = ["admag"] },
            new QuestEntry { Id = "Recruits:r", Group = QuestGroup.Recruits, Title = "Rane", Subject = "r", HomeTowns = ["x"] },
        ], new Dictionary<string, string>(), 0, 1);
        var snap = Snap(cat, ["Bounties:seta"], new() { ["admag"] = new(-1000, 0, 5), ["x"] = new(1, 0, 1) },
            e => new(QuestStatus.Available, "", true, e.Subject == "seta" ? new Vector3(100, 0, 200) : null));

        var pins = MapPins.Pins(cat, snap, new HashSet<string> { "Bounties:seta" }, selected: "Recruits:r", SpoilerMode.Places);
        Assert.Equal(3, pins.Count);
        var seta = pins.Single(p => p.EntryId == "Bounties:seta");
        Assert.False(seta.Home); Assert.True(seta.Tracked);
        Assert.True(pins.Single(p => p.EntryId == "TurnIns:town:admag").Home);
        Assert.False(pins.Single(p => p.EntryId == "Recruits:r").Tracked);
        Assert.Equal(new Vector2(0.5f, 0.5f), MapGeometry.Normal(Vector3.Zero));
        Assert.Equal(new Vector2(1, 1), MapGeometry.Normal(new Vector3(MapGeometry.Extent, 0, MapGeometry.Extent)));
    }

    [Fact]
    public void ATrackedBountyPinsOnlyItsNearestTurnIns()
    {
        var points = Enumerable.Range(1, 6)
            .Select(i => new QuestEntry { Id = $"TurnIns:town:t{i}", Group = QuestGroup.TurnIns, Title = $"Guard {i}", HomeTowns = [$"t{i}"] })
            .ToList();
        var bounty = new QuestEntry { Id = "Bounties:seta", Group = QuestGroup.Bounties, Title = "Seta", Subject = "seta", HomeTowns = ["stack"],
            TurnIns = [.. points.Select(p => p.Id)], Wants = "Bring them in" };
        var cat = new Catalog([bounty, .. points], new Dictionary<string, string>(), 0, 1);
        var towns = Enumerable.Range(1, 6).ToDictionary(i => $"t{i}", i => new Vector3(i * 10000, 0, 0));
        towns["stack"] = new(0, 0, 50000);
        var snap = Snap(cat, ["Bounties:seta"], towns, centre: new Vector3(55000, 0, 0));      // the squad stands between t5 and t6

        var pins = MapPins.Pins(cat, snap, new HashSet<string> { "Bounties:seta" }, null, SpoilerMode.Places);
        Assert.Equal(["Bounties:seta", "TurnIns:town:t5", "TurnIns:town:t6", "TurnIns:town:t4"], pins.Select(p => p.EntryId));
        Assert.Contains("3 more in the quest log", pins[0].Tooltip);
        Assert.DoesNotContain("Gives:", pins[0].Tooltip);                                       // no empty rows
    }

    [Fact]
    public void HiddenEntriesGetNoPin()
    {
        var cat = new Catalog([
            new QuestEntry { Id = "Bounties:seta", Group = QuestGroup.Bounties, Title = "Seta", Subject = "seta", HomeTowns = ["stack"],
                TurnIns = ["TurnIns:town:admag"] },
            new QuestEntry { Id = "TurnIns:town:admag", Group = QuestGroup.TurnIns, Title = "Guardian", HomeTowns = ["admag"] },
        ], new Dictionary<string, string>(), 0, 1);
        // The turn-in point's town is not found yet: no pin, it would give the town away.
        var snap = Snap(cat, ["Bounties:seta"], new() { ["admag"] = new(-1000, 0, 5), ["stack"] = new(1, 0, 1) },
            e => new(QuestStatus.Available, "", e.Group != QuestGroup.TurnIns, null));
        Assert.Equal(["Bounties:seta"],
            MapPins.Pins(cat, snap, new HashSet<string> { "Bounties:seta" }, null, SpoilerMode.Places).Select(p => p.EntryId));
    }

    [Fact]
    public void PinsDrawOnTopOfTheGamesMarkersWithTheirName()
    {
        var town = new UiControl("map-town-1", "ImageBox", new(450, 450, 100, 80), "", "", "", true, new Dictionary<string, string>(), default,
            Clip: Viewport);
        var button = new UiControl("MapZoomInButton", "Button", new(900, 700, 50, 50), "+", "", "", true, new Dictionary<string, string>(), default);
        var controls = Map();
        controls.AddRange([town, button]);
        var pins = new List<MapPins.Pin> { new("Bounties:seta", QuestGroup.Bounties, Vector3.Zero, true, true, "Seta\nWhere:\tStack (home)",
            "Seta", "Stack (home)") };
        MapPins.Draw(controls, 0, Viewport, Bounds, pins, 1);
        Assert.Equal(["MapImage", "map-town-1"], controls.Take(2).Select(c => c.Name));         // the game's markers first: ours go over them
        var mine = controls.Where(c => c.Name.StartsWith("questlog-pin-", StringComparison.Ordinal)).ToList();
        Assert.Contains(mine, c => c.Type == "ImageBox" && c.Properties.ContainsKey(UiTooltips.Data));
        Assert.Contains(mine, c => c.Type == "TextBox" && c.Caption == "Seta");
        Assert.Equal("MapZoomInButton", controls[^1].Name);                                  // still under the map's buttons
        var pin = mine.First(c => c.Type == "ImageBox");
        Assert.True(pin.Bounds.Width > 32);                                                     // bigger than the game's 32 px marker
        Assert.InRange(pin.Bounds.X + pin.Bounds.Width / 2, 499, 501);                          // world (0,0) = the map's centre
        var label = mine.First(c => c.Type == "TextBox" && c.Name.EndsWith("-label", StringComparison.Ordinal));
        Assert.True(label.Bounds.Y + label.Bounds.Height <= pin.Bounds.Y + 0.01f);              // a home pin: its name above, the town's below
    }

    [Fact]
    public void ASeenPersonsNameIsUnderTheirPin()
    {
        var controls = Map();
        MapPins.Draw(controls, 0, Viewport, Bounds, [new("Bounties:seta", QuestGroup.Bounties, Vector3.Zero, false, true, "Seta", "Seta", "here now")], 1);
        var pin = controls.First(c => c.Type == "ImageBox" && c.Name.StartsWith("questlog-pin-", StringComparison.Ordinal));
        var label = controls.First(c => c.Name.EndsWith("-label", StringComparison.Ordinal));
        Assert.True(label.Bounds.Y >= pin.Bounds.Y + pin.Bounds.Height - 0.01f);
    }

    [Fact]
    public void PinsAtOneSpotBecomeOnePinListingThemAll()
    {
        var pins = new List<MapPins.Pin>
        {
            new("Storylines:moll", QuestGroup.Storylines, new(10, 0, 10), true, true, "Moll", "Moll", "The Hub (home)"),
            new("Recruits:r", QuestGroup.Recruits, new(20, 0, 20), true, true, "Rane", "Rane", "The Hub (home)"),
            new("Bounties:far", QuestGroup.Bounties, new(60000, 0, 0), true, true, "Far", "Far", "Stack (home)"),
        };
        var controls = Map();
        MapPins.Draw(controls, 0, Viewport, Bounds, pins, 1);
        var markers = controls.Where(c => c.Type == "ImageBox" && c.Name.StartsWith("questlog-pin-", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, markers.Count);
        Assert.Contains(controls, c => c.Type == "TextBox" && c.Caption == "Moll +1");
        string tip = markers[0].Properties[UiTooltips.Data];
        Assert.StartsWith("2 quests here", tip);
        Assert.Contains("Rane:\trecruit, The Hub (home)", tip);
    }

    [Fact]
    public void ALoadedPersonsPinIsWhereTheyAreNowAndSaysWhere()
    {
        var cat = new Catalog([
            new QuestEntry { Id = "Bounties:seta", Group = QuestGroup.Bounties, Title = "Seta", Subject = "seta", HomeTowns = ["stack"] },
            new QuestEntry { Id = "Recruits:r", Group = QuestGroup.Recruits, Title = "Rane", Subject = "r", HomeTowns = ["stack"] },
        ], new Dictionary<string, string>(), 0, 1);
        var snap = Snap(cat, ["Bounties:seta", "Recruits:r"], new() { ["stack"] = new(30000, 0, 30000) },
            e => new(QuestStatus.Available, "", true, e.Subject == "seta" ? new Vector3(100, 0, 200) : null));
        var live = new Dictionary<string, Vector3> { ["seta"] = new(5, 0, 7) };

        var pins = MapPins.Pins(cat, snap, new HashSet<string> { "Bounties:seta", "Recruits:r" }, null, SpoilerMode.Places, live);
        var seta = pins.Single(p => p.EntryId == "Bounties:seta");
        Assert.Equal(new Vector3(5, 0, 7), seta.World);                                  // the drawn position, not the tracker's (5 s old)
        Assert.Contains("Currently here", seta.Tooltip);
        Assert.True(pins.Single(p => p.EntryId == "Recruits:r").Home);

        var controls = Map();
        MapPins.Draw(controls, 0, Viewport, Bounds, pins, 1, _ => "in the bar");
        Assert.Contains(controls, c => c.Type == "TextBox" && c.Caption == "Seta - in the bar");
        Assert.Contains(controls, c => c.Type == "TextBox" && c.Caption == "Rane");        // a home pin sits on the town: no "in the ..."

        // Not loaded now: the pin is where the tracker last saw them, and says nothing about a building (they may have moved).
        var lastSeen = MapPins.Pins(cat, snap, new HashSet<string> { "Bounties:seta" }, null, SpoilerMode.Places,
            new Dictionary<string, Vector3>()).Single();
        Assert.False(lastSeen.Now);
        controls = Map();
        MapPins.Draw(controls, 0, Viewport, Bounds, [lastSeen], 1, _ => "in the bar");
        Assert.Contains(controls, c => c.Type == "TextBox" && c.Caption == "Seta");
    }
}
