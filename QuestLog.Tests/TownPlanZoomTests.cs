using QuestLog.Ui;
namespace QuestLog.Tests;

public class TownPlanZoomTests
{
    const float G = TownPlan.GameMax;     // the game's deepest scale at 1080p (UI scale 1)

    [Fact]
    public void BelowTheGamesLimitTheWheelIsTheGamesOwn()
    {
        Assert.Equal(1.075f, TownPlan.ZoomStep(1.0f, 1.075f, G), 4);
        Assert.Equal(G, TownPlan.ZoomStep(1.45f, 1.525f, G), 4);                 // crossing the limit lands on it first
        Assert.Equal(1.425f, TownPlan.ZoomStep(G, 1.425f, G), 4);                // zooming out from the limit: the game's step
    }

    [Fact]
    public void PastTheLimitANotchZoomsByAQuarter()
    {
        Assert.Equal(G * 1.25f, TownPlan.ZoomStep(G, G + 0.075f, G), 4);
        Assert.Equal(2.4f, TownPlan.ZoomStep(3f, 2.925f, G), 4);                  // out: divided by 1.25
        Assert.Equal(G, TownPlan.ZoomStep(1.8f, 1.725f, G), 4);                   // out past the limit lands on it
        Assert.Equal(3f * 1.25f * 1.25f, TownPlan.ZoomStep(3f, 3.15f, G), 4);     // a button (two notches' worth at this screen size)
    }

    [Fact]
    public void ThePlanFadesInFromTwiceToFourTimesTheGamesDeepestZoom()
    {
        Assert.Equal(0, TownPlan.Fade(2 * G, 1));
        Assert.Equal(0.5f, TownPlan.Fade(3 * G, 1), 4);
        Assert.Equal(1, TownPlan.Fade(4 * G, 1));
        Assert.Equal(1, TownPlan.Fade(10 * G, 1));
        Assert.Equal(0.5f, TownPlan.Fade(3 * G * 1.3333f, 1.3333f), 3);         // 1440p: the same zoom relative to the game's
    }

    [Fact]
    public void TheDeepestZoomIsTenTimesTheGames()
    {
        var viewport = new Meitou.Data.Ui.UiRect(0, 0, 800, 600);
        Assert.Equal(10 * 1.5f * 4096 / 600, TownPlan.DeepMaxZoom(viewport, 1), 3);
    }
}
