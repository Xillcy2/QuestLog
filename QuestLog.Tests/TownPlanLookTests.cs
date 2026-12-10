using System.Numerics;
using QuestLog.Data;
using QuestLog.Ui;
namespace QuestLog.Tests;

public class TownPlanLookTests
{
    static PlanBuilding B(PlanKind kind, BuildingRole role, string name, bool ruin = false) =>
        new("k", kind, role, name, new(Vector2.Zero, new(200, 100), 0), ruin);

    [Fact]
    public void KindsAndWhatIsDrawn()
    {
        Assert.Equal(PlanKind.Gate, TownPlan.KindOf(gate: true, wall: true, house: true));
        Assert.Equal(PlanKind.Wall, TownPlan.KindOf(gate: false, wall: true, house: true));
        Assert.Equal(PlanKind.House, TownPlan.KindOf(gate: false, wall: false, house: true));
        Assert.Equal(PlanKind.Other, TownPlan.KindOf(gate: false, wall: false, house: false));
        Assert.False(TownPlan.Drawn(PlanKind.Other, new(89, 10)));      // stools, beds, lamps
        Assert.True(TownPlan.Drawn(PlanKind.Other, new(10, 90)));       // market stalls, towers
        Assert.True(TownPlan.Drawn(PlanKind.House, new(5, 5)));
    }

    [Fact]
    public void Tooltips()
    {
        Assert.Equal("Bar\nBuilding:\tSmall Shack", TownPlan.Tooltip(B(PlanKind.House, BuildingRole.Bar, "Small Shack")));
        Assert.Equal("Small Shack", TownPlan.Tooltip(B(PlanKind.House, BuildingRole.None, "Small Shack")));
        Assert.Equal("Gate\nBuilding:\tDefensive Gate IV\nState:\tRuin",
            TownPlan.Tooltip(B(PlanKind.Gate, BuildingRole.None, "Defensive Gate IV", ruin: true)));
    }

    [Fact]
    public void PlaceLabels()
    {
        Assert.Equal("in the bar", TownPlan.PlaceLabel(B(PlanKind.House, BuildingRole.Bar, "Small Shack")));
        Assert.Equal("in the weapon shop", TownPlan.PlaceLabel(B(PlanKind.House, BuildingRole.Weapons, "Small Shack")));
        Assert.Equal("in the storm house", TownPlan.PlaceLabel(B(PlanKind.House, BuildingRole.None, "Storm House")));
        Assert.Equal("at the gate", TownPlan.PlaceLabel(B(PlanKind.Gate, BuildingRole.None, "Defensive Gate IV")));
        Assert.Null(TownPlan.PlaceLabel(B(PlanKind.Wall, BuildingRole.None, "Defensive Wall IV")));
    }

    [Fact]
    public void MutedTownColours()
    {
        var bar = TownPlan.Colour(B(PlanKind.House, BuildingRole.Bar, "Small Shack"));
        Assert.Equal(1 * 0.55f + 0.47f * 0.45f, bar.X, 3);                          // TownColours' amber, 45 % toward the ground colour
        Assert.Equal(0.88f, bar.W, 3);
        var general = TownPlan.Colour(B(PlanKind.House, BuildingRole.General, "Shop"));   // the commonest role is the quietest
        var medical = TownPlan.Colour(B(PlanKind.House, BuildingRole.Medical, "Clinic"));  // a rare one stands out
        Assert.Equal(1 * 0.3f + 0.47f * 0.7f, general.X, 3);
        Assert.Equal(1 * 0.75f + 0.47f * 0.25f, medical.X, 3);
        Assert.NotEqual(TownPlan.Colour(B(PlanKind.Gate, BuildingRole.None, "Gate")), medical with { W = 1 });
        Assert.Equal(new Vector4(0.59f, 0.55f, 0.49f, 0.85f), TownPlan.Colour(B(PlanKind.House, BuildingRole.None, "Storm House")));
        Assert.Equal(0.6f, TownPlan.Colour(B(PlanKind.House, BuildingRole.Bar, "Small Shack", ruin: true)).W, 3);
        Assert.Equal(1, TownPlan.Colour(B(PlanKind.Gate, BuildingRole.None, "Defensive Gate IV")).W);
    }
}
