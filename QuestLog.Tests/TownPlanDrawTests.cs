using System.Numerics;
using Meitou.Data.Ui;
using UiTooltips = Meitou.Game.Ui.UiTooltips;
using QuestLog.Data;
using QuestLog.Ui;
namespace QuestLog.Tests;

public class TownPlanDrawTests
{
    static readonly UiRect Viewport = new(100, 100, 800, 600);

    /// <summary>The map as the game leaves it: its image (world (0, 0) at the panel's centre), one town icon, a button over the map.</summary>
    static (List<UiControl> Controls, UiRect Bounds) Map(float zoom)
    {
        float size = zoom * TownPlan.GameMax * MapGeometry.Canvas;
        var bounds = new UiRect(500 - size / 2, 400 - size / 2, size, size);
        return ([
            new("MapImage", "ImageBox", bounds, "", "", "", true,
                new Dictionary<string, string> { ["ImageTexture"] = "GUI_Map.dds" }, default, Pickable: true, Clip: Viewport),
            new("map-town-7", "ImageBox", new(474, 380, 52, 40), "", "", "", true,
                new Dictionary<string, string> { ["Colour"] = "1 1 1 1" }, default, Clip: Viewport),
            new("MapZoomInButton", "Button", new(850, 650, 40, 40), "+", "", "", true, new Dictionary<string, string>(), default),
        ], bounds);
    }

    static PlanTown Town() => new(7, new(-600, -600), new(50600, 600), [
        new("w", PlanKind.Wall, BuildingRole.None, "Defensive Wall IV", new(new(-300, 0), new(10, 400), 0), false),
        new("bar", PlanKind.House, BuildingRole.Bar, "Small Shack", new(new(0, 0), new(200, 100), 0.5f), false),
        new("far", PlanKind.House, BuildingRole.None, "Far Shack", new(new(50000, 0), new(200, 100), 0), false),
        new("g", PlanKind.Gate, BuildingRole.None, "Defensive Gate IV", new(new(300, 0), new(150, 60), 0), false),
    ]);

    [Fact]
    public void NothingChangesBeforeThePlanFadesIn()
    {
        var (controls, bounds) = Map(2);
        var before = controls.ToList();
        Assert.Empty(TownPlan.Draw(controls, 0, Viewport, bounds, [Town()], TownPlan.Fade(2 * TownPlan.GameMax, 1), 1));
        Assert.Equal(before, controls);
    }

    [Fact]
    public void JustPastTwiceNothingInvisibleTakesTheHover()
    {
        var (controls, bounds) = Map(2.03f);                                            // fade 0.015: rounds to a clear shape
        var before = controls.ToList();
        Assert.Empty(TownPlan.Draw(controls, 0, Viewport, bounds, [Town()], TownPlan.Fade(2.03f * TownPlan.GameMax, 1), 1));
        Assert.Equal(before, controls);
    }

    [Fact]
    public void TheMeitouMapGetsADarkSheetUnderThePlan()
    {
        var (controls, bounds) = Map(10);
        TownPlan.Draw(controls, 0, Viewport, bounds, [Town()], 1, 1, native: true);
        Assert.Equal("questlog-plan-sheet", controls[1].Name);
        Assert.Equal(Viewport, controls[1].Bounds);
        Assert.False(controls[1].Pickable);
        var (faithful, _) = Map(10);
        TownPlan.Draw(faithful, 0, Viewport, bounds, [Town()], 1, 1);
        Assert.DoesNotContain(faithful, c => c.Name == "questlog-plan-sheet");
    }

    [Fact]
    public void ShapesGoUnderTheGamesMarkersWhichFade()
    {
        var (controls, bounds) = Map(10);
        var drawn = TownPlan.Draw(controls, 0, Viewport, bounds, [Town()], 1, 1);
        Assert.Equal(["w", "bar", "g"], drawn.Select(b => b.Key));                     // the far building is off the panel
        Assert.StartsWith("questlog-plan-", controls[1].Name);                           // right after the map image
        int icon = controls.FindIndex(c => c.Name == "map-town-7");
        Assert.All(controls.Skip(icon + 1).Take(controls.Count - icon - 2), c => Assert.DoesNotContain("questlog-plan-", c.Name));
        Assert.Equal("MapZoomInButton", controls[^1].Name);
        Assert.Equal("1 1 1 0", controls[icon].Properties["Colour"]);               // the game's town icon fades
        Assert.Equal("0.55 0.55 0.55 1", controls[0].Properties["Colour"]);            // the painted map darkens
        var bar = controls.Single(c => c.Name == "questlog-plan-bar");
        float perUnit = bounds.Width / (2 * MapGeometry.Extent);
        Assert.Equal(200 * perUnit, bar.Bounds.Width, 2);
        Assert.Equal(500, bar.Bounds.X + bar.Bounds.Width / 2, 1);
        Assert.Equal("0.5", bar.Properties["ImageAngle"]);
        Assert.Equal("QuestLogMap-roof-x.png", bar.Properties["ImageTexture"]);              // the ridge runs along the longer side
        Assert.Equal("Bar\nBuilding:\tSmall Shack", bar.Properties[UiTooltips.Data]);
        Assert.Contains(controls, c => c.Name == "questlog-plan-bar-edge");
        Assert.False(controls.Single(c => c.Name == "questlog-plan-w").Pickable);          // walls take no hover
        Assert.Equal("QuestLogMap-bar.png", controls.Single(c => c.Name == "questlog-plan-bar-badge").Properties["ImageTexture"]);
        Assert.Equal("QuestLogMap-gate.png", controls.Single(c => c.Name == "questlog-plan-g-badge").Properties["ImageTexture"]);
        Assert.True(controls.FindLastIndex(c => c.Name.EndsWith("-shadow", StringComparison.Ordinal)) < controls.FindIndex(c => c.Name == "questlog-plan-w"));
    }

    [Fact]
    public void ARuinedGateHasNoBadge()
    {
        var (controls, bounds) = Map(10);
        var ruined = new PlanTown(7, new(-100, -100), new(400, 100),
            [new("g", PlanKind.Gate, BuildingRole.None, "Defensive Gate IV", new(new(300, 0), new(150, 60), 0), true)]);
        TownPlan.Draw(controls, 0, Viewport, bounds, [ruined], 1, 1);
        Assert.DoesNotContain(controls, c => c.Name.EndsWith("-badge", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryPictureIsInTheModFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "QuestLog.mod"))) folder = folder.Parent;
        Assert.NotNull(folder);
        Assert.Equal(16, TownPlan.Pictures.Distinct().Count());
        Assert.All(TownPlan.Pictures, p => Assert.True(File.Exists(Path.Combine(folder.FullName, p)), p));
    }

    [Fact]
    public void ABadgeNeverCoversAnother()
    {
        var (controls, bounds) = Map(10);
        var town = new PlanTown(7, new(-300, -300), new(300, 300), [
            new("a", PlanKind.House, BuildingRole.Bar, "Small Shack", new(new(0, 0), new(150, 120), 0), false),
            new("b", PlanKind.House, BuildingRole.Food, "Small Shack", new(new(20, 0), new(140, 110), 0), false)]);
        TownPlan.Draw(controls, 0, Viewport, bounds, [town], 1, 1);
        Assert.Equal("questlog-plan-a-badge", Assert.Single(controls, c => c.Name.EndsWith("-badge", StringComparison.Ordinal)).Name);
    }

    [Fact]
    public void PeopleDotsGoOverTheGamesMarkersAndUnderTheButtons()
    {
        var (controls, bounds) = Map(10);
        TownPlan.DrawPeople(controls, Viewport, bounds, [new(new Vector3(0, 0, 0), new Vector4(0.9f, 0.3f, 0.2f, 1), "Seta\nQuest:\tBounties", "5.1"),
            new(new Vector3(90000, 0, 0), Vector4.One, "far away", "6.1")], 1, 1);
        var dots = controls.Where(c => c.Name.StartsWith("questlog-person-", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, dots.Count);                                                     // one person on the panel: a dark edge and the dot
        Assert.True(controls.FindIndex(c => c.Name == "map-town-7") < controls.IndexOf(dots[0]));
        Assert.Equal("MapZoomInButton", controls[^1].Name);
        Assert.Equal("Seta\nQuest:\tBounties", dots[1].Properties[UiTooltips.Data]);
        Assert.Equal("questlog-person-5.1", dots[1].Name);                               // named by the person: a tooltip stays theirs
    }

    [Fact]
    public void TheLegendNamesTheRolesOnScreen()
    {
        var (controls, bounds) = Map(10);
        var drawn = TownPlan.Draw(controls, 0, Viewport, bounds, [Town()], 1, 1);
        TownPlan.DrawLegend(controls, Viewport, drawn, 1, 1);
        var rows = controls.Where(c => c.Type == "TextBox" && c.Name.StartsWith("questlog-legend-", StringComparison.Ordinal))
            .Select(c => c.Caption).ToList();
        Assert.Equal(["Bar", "Gate"], rows);
        Assert.False(controls.Single(c => c.Name == "questlog-legend").Pickable);        // the map still pans under it
        Assert.Equal("MapZoomInButton", controls[^1].Name);
    }

    [Fact]
    public void AnUnreadableIconColourLeavesTheIconAlone()
    {
        var (controls, bounds) = Map(10);
        controls[1] = controls[1] with { Properties = new Dictionary<string, string> { ["Colour"] = "not a colour" } };
        TownPlan.Draw(controls, 0, Viewport, bounds, [Town()], 1, 1);                     // no exception: the plan stays on
        Assert.Equal("not a colour", controls.Single(c => c.Name == "map-town-7").Properties["Colour"]);
    }

    [Fact]
    public void WhereSomeoneIs()
    {
        var drawn = Town().Buildings;
        Assert.Equal("in the bar", TownPlan.PlaceAt(drawn, new Vector2(10, 5)));
        Assert.Equal("at the gate", TownPlan.PlaceAt(drawn, new Vector2(300, 0)));
        Assert.Null(TownPlan.PlaceAt(drawn, new Vector2(-300, 0)));                     // on a wall: no label
        Assert.Null(TownPlan.PlaceAt(drawn, new Vector2(2000, 0)));
    }
}
