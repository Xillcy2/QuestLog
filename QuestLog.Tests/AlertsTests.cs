using System.Numerics;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Tests;

public class AlertsTests
{
    static readonly Catalog Cat = new([
        new QuestEntry { Id = "Storylines:moll", Group = QuestGroup.Storylines, Title = "Moll", Subject = "moll" },
        new QuestEntry { Id = "Bounties:seta", Group = QuestGroup.Bounties, Title = "Seta", Subject = "seta", Bounty = 40000 },
        new QuestEntry { Id = "TurnIns:town:admag", Group = QuestGroup.TurnIns, Title = "Hundred Guardian", HomeTowns = ["admag"] },
    ], new Dictionary<string, string>(), 1, 1);

    static QuestSnapshot Snap(bool shown = true, QuestStatus seta = QuestStatus.Available) => new(new Dictionary<string, EntryState>
        {
            ["Storylines:moll"] = new(QuestStatus.Available, "", shown, null),
            ["Bounties:seta"] = new(seta, "", shown, null),
            ["TurnIns:town:admag"] = new(QuestStatus.Available, "", shown, null),
        }, new HashSet<string> { "Storylines:moll", "Bounties:seta", "TurnIns:town:admag" }, new Dictionary<string, IReadOnlyList<string>>(),
        new Dictionary<CharacterId, LoadedNpc>(), new Dictionary<CharacterId, LiveBounty>(), new Dictionary<string, Vector3>(), null, 5,
        mode: SpoilerMode.Places);

    static readonly IReadOnlySet<string> NoneDead = new HashSet<string>();

    [Fact]
    public void ATrackedPersonIsSaidOnceUntilTheyMoveAway()
    {
        var a = new Alerts(); var snap = Snap();
        Assert.Equal(["Tracked nearby: Moll (storyline), 200 m away"], a.Check(Cat, snap, new Dictionary<string, float> { ["moll"] = 2000 }, NoneDead, false));
        Assert.Empty(a.Check(Cat, snap, new Dictionary<string, float> { ["moll"] = 1500 }, NoneDead, false));
        Assert.Empty(a.Check(Cat, snap, new Dictionary<string, float> { ["moll"] = 3000 }, NoneDead, false));   // still near enough: no reset
        Assert.Empty(a.Check(Cat, snap, new Dictionary<string, float> { ["moll"] = 2000 }, NoneDead, false));
        Assert.Empty(a.Check(Cat, snap, new Dictionary<string, float>(), NoneDead, false));                      // out of the world: reset
        Assert.Single(a.Check(Cat, snap, new Dictionary<string, float> { ["moll"] = 2000 }, NoneDead, false));
    }

    [Fact]
    public void ATrackedBountysTargetDyingIsSaidOnceButNotOnLoad()
    {
        var a = new Alerts(); var snap = Snap(); var far = new Dictionary<string, float> { ["seta"] = 9000 };
        var dead = new HashSet<string> { "seta" };
        Assert.Equal(["Seta is dead: carry the body to a turn-in point for c.20,000, half the bounty"], a.Check(Cat, snap, far, dead, false));
        Assert.Empty(a.Check(Cat, snap, far, dead, false));
        Assert.Empty(new Alerts().Check(Cat, snap, far, dead, firstRun: true));                                   // dead already when the save loads
        Assert.Empty(new Alerts().Check(Cat, Snap(seta: QuestStatus.Done), far, dead, false));                    // collected already
    }

    [Fact]
    public void HiddenEntriesAndPlacesSayNothing()
    {
        var near = new Dictionary<string, float> { ["moll"] = 100, ["seta"] = 100 };
        Assert.Empty(new Alerts().Check(Cat, Snap(shown: false), near, NoneDead, false));
        var a = new Alerts();
        Assert.DoesNotContain(a.Check(Cat, Snap(), near, NoneDead, false), m => m.Contains("Hundred Guardian"));
    }
}
