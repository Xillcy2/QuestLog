using System.Numerics;
using Meitou.Data.World;
using QuestLog.Data;
using QuestLog.Ui;
namespace QuestLog.Tests;

public class TownPlanBuildTests
{
    static TownBuilding Building(string id, string record, string name, float x) => new(id, record, name, new Vector3(x, 0, 0), 0, false, false, []);

    [Fact]
    public void KeepsHousesWallsGatesAndBigOtherBuildingsInDrawingOrder()
    {
        var house = Building("1", "house", "Small Shack", 0) with { HasInterior = true };
        var gate = Building("2", "gate", "Defensive Gate IV", 500) with { IsGate = true };
        var wall = Building("3", "wall", "Defensive Wall IV", 300) with { IsWall = true };
        var stool = Building("4", "stool", "Metal Stool", 10);
        var stall = Building("5", "stall", "Market Stall A", -300);
        var unread = Building("6", "unread", "Shack", 900) with { HasInterior = true };
        var boxes = new Dictionary<string, (Vector2, Vector2)?>
        {
            ["house"] = (new(-100, -50), new(100, 50)), ["gate"] = (new(-75, -30), new(75, 30)), ["wall"] = (new(-5, 0), new(5, 300)),
            ["stool"] = (new(-10, -10), new(10, 10)), ["stall"] = (new(-60, -40), new(60, 40)),
        };
        var town = TownPlan.Build(3, [house, gate, wall, stool, stall, unread], id => boxes.TryGetValue(id, out var b) ? (true, b) : (false, null),
            key => key == house.Key ? BuildingRole.Bar : BuildingRole.None, b => b == wall, out bool complete);

        Assert.False(complete);                                                         // "unread" is still being read: try again next frame
        Assert.NotNull(town);
        Assert.Equal(3, town!.Index);
        Assert.Equal([PlanKind.Other, PlanKind.Wall, PlanKind.House, PlanKind.Gate], town.Buildings.Select(b => b.Kind));
        Assert.DoesNotContain(town.Buildings, b => b.Name == "Metal Stool");
        Assert.Equal(BuildingRole.Bar, town.Buildings.Single(b => b.Kind == PlanKind.House).Role);
        Assert.True(town.Buildings.Single(b => b.Kind == PlanKind.Wall).Ruin);
        Assert.Equal(-360, town.Min.X, 1);                                              // the stall's west side
        Assert.Equal(575, town.Max.X, 1);                                               // the gate's east side
    }

    [Fact]
    public void BigBuildingsAreDrawnBeforeSmallOnes()         // so a big house never covers a small shop
    {
        var small = Building("1", "small", "Shop", 0) with { HasInterior = true };
        var big = Building("2", "big", "Big House", 10) with { HasInterior = true };
        var boxes = new Dictionary<string, (Vector2, Vector2)?> { ["small"] = (new(-50, -50), new(50, 50)),
            ["big"] = (new(-300, -300), new(300, 300)) };
        var town = TownPlan.Build(0, [small, big], id => (true, boxes[id]), _ => BuildingRole.None, _ => false, out _);
        Assert.Equal(["Big House", "Shop"], town!.Buildings.Select(b => b.Name));
    }

    [Fact]
    public void ATownWithNothingToDrawHasNoPlan()
    {
        var stool = Building("4", "stool", "Metal Stool", 10);
        Assert.Null(TownPlan.Build(0, [stool], _ => (true, (new Vector2(-10, -10), new Vector2(10, 10))), _ => BuildingRole.None, _ => false,
            out bool complete));
        Assert.True(complete);
    }
}
