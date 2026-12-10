using System.Numerics;
using BuildingFootprint = Meitou.Simulation.Navigation.BuildingFootprint;
using QuestLog.Ui;
namespace QuestLog.Tests;

public class TownPlanGeometryTests
{
    // A 120 x 60 building whose origin is off its centre, as collision outlines often are.
    static readonly Vector2[] Hull = [new(-50, -20), new(70, -20), new(70, 40), new(-50, 40)];

    [Theory]
    [InlineData(0f)]
    [InlineData(30f)]
    [InlineData(200f)]
    public void TheBoxIsTheGamesOwnOutlinePlacedInTheWorld(float degrees)
    {
        var footprint = new BuildingFootprint(Hull, 0, 10);
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180);
        var position = new Vector3(1000, 50, -2000);
        var box = TownPlan.BoxOf(footprint.Bounds.Min, footprint.Bounds.Max, position, rotation);
        Assert.Equal(new Vector2(120, 60), box.Size);
        var corners = TownPlan.Corners(box);
        foreach (var p in footprint.Place(position, rotation))
            Assert.Contains(corners, c => Vector2.Distance(c, p) < 0.05f);      // a box outline: the same four corners as the game places
    }

    [Fact]
    public void InsideFollowsTheTurn()
    {
        var box = new PlanBox(new Vector2(100, 100), new Vector2(200, 20), MathF.PI / 2);   // long side turned onto +Z
        Assert.True(TownPlan.Inside(box, new Vector2(100, 190)));
        Assert.False(TownPlan.Inside(box, new Vector2(190, 100)));
    }

    [Fact]
    public void WorldToScreenMatchesTheGamesProjection()
    {
        var bounds = new Meitou.Data.Ui.UiRect(-500, -500, 2000, 2000);
        Assert.Equal(new Vector2(500, 500), TownPlan.Screen(bounds, Vector2.Zero));
        Assert.Equal(new Vector2(1500, 1500), TownPlan.Screen(bounds, new Vector2(MapGeometry.Extent, MapGeometry.Extent)));
    }
}
