using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
using Meitou.Simulation.Factions;
namespace QuestLog.Tests;

sealed class FakeWorld : IWorldView
{
    public Dictionary<string, UniqueState> States = new();
    public HashSet<string> True = [], HostileFactions = [], Joined = [], Found = [], Collected = [];
    /// <summary>Uniques the player killed, caught or holds (the game's player flag).</summary>
    public HashSet<string> ByYou = [];
    /// <summary>World states that hold without the player having a hand in them (every other one is the player's doing).</summary>
    public HashSet<string> ByOthers = [];
    public UniqueState StateOf(string id) => States.GetValueOrDefault(id, UniqueState.Alive);
    public bool IsTrue(string id) => True.Contains(id);
    public bool Hostile(string? faction) => faction is not null && HostileFactions.Contains(faction);
    public bool InPlayerFaction(string id) => Joined.Contains(id);
    public bool Discovered(string town) => Found.Contains(town);
    public bool BountyCollected(string id) => Collected.Contains(id);
    public bool ByPlayer(string id) => ByYou.Contains(id);
    public bool PlayerInvolved(string worldStateId) => !ByOthers.Contains(worldStateId);
}

public class StatusTests
{
    static QuestEntry E(QuestGroup g, string subject = "s") =>
        new() { Id = $"{g}:{subject}", Group = g, Title = subject, Subject = subject, FactionId = "f" };

    [Fact]
    public void AStorylineIsDoneWhenYouDealtWithItsTargets()
    {
        var w = new FakeWorld();
        var e = E(QuestGroup.Storylines) with { Targets = ["a", "b"] };
        Assert.Equal(QuestStatus.Available, Status.Of(e, w).Status);
        w.States["a"] = UniqueState.Dead; w.States["b"] = UniqueState.Imprisoned;
        w.ByYou.Add("b");                                                        // one of them by your hand is enough
        Assert.Equal(QuestStatus.Done, Status.Of(e, w).Status);
    }

    [Fact]
    public void AStorylineWhoseTargetsOthersKilledOrTookIsOverButNotDone()
    {
        var w = new FakeWorld();
        var e = E(QuestGroup.Storylines) with { Targets = ["a", "b"] };
        w.States["a"] = UniqueState.Dead; w.States["b"] = UniqueState.Imprisoned;
        var s = Status.Of(e, w);
        Assert.Equal(QuestStatus.Unavailable, s.Status);
        Assert.Contains("none by you", s.Reason);
    }

    [Fact]
    public void AStorylineMovedOnIsDoneOnlyWhenYouHadAHandInIt()
    {
        var w = new FakeWorld();
        var e = E(QuestGroup.Storylines) with { Targets = ["a"], CompletingStates = ["ws"] };
        w.True.Add("ws");
        Assert.Equal(QuestStatus.Done, Status.Of(e, w).Status);
        w.ByOthers.Add("ws");                                                    // the world moved on without you (a war, a raid)
        var s = Status.Of(e, w);
        Assert.Equal(QuestStatus.Unavailable, s.Status);
        Assert.Contains("without you", s.Reason);
        w.States["s"] = UniqueState.Dead;
        Assert.Contains("is dead", Status.Of(e, w).Reason);                      // the giver's own fate comes first
    }

    [Fact]
    public void ABountyStaysOpenForTheBodyUntilItIsCollected()      // a body pays half at a bounty desk (ArrestSystem.PayBounty)
    {
        var w = new FakeWorld();
        var bounty = E(QuestGroup.Bounties);
        w.States["s"] = UniqueState.Dead;
        var dead = Status.Of(bounty, w);
        Assert.Equal(QuestStatus.Available, dead.Status);
        Assert.Contains("half the bounty", dead.Reason);
        w.Collected.Add("s");
        Assert.Equal(QuestStatus.Done, Status.Of(bounty, w).Status);
    }

    [Fact]
    public void ABountyTargetSomeoneElseTookIsNotYourBounty()
    {
        // The game counts a unique as imprisoned the moment anyone not friendly to them carries them (a town's guards lifting a downed man):
        // nothing was collected, by you or anyone.
        var w = new FakeWorld();
        var bounty = E(QuestGroup.Bounties, "big red");
        w.States["big red"] = UniqueState.Imprisoned;
        var s = Status.Of(bounty, w);
        Assert.Equal(QuestStatus.Available, s.Status);
        Assert.Contains("someone else", s.Reason);
    }

    [Fact]
    public void ABountyTargetYouCaughtIsOpenUntilYouHandThemIn()
    {
        var w = new FakeWorld();
        var bounty = E(QuestGroup.Bounties, "big red");
        w.States["big red"] = UniqueState.Imprisoned; w.ByYou.Add("big red");
        var s = Status.Of(bounty, w);
        Assert.Equal(QuestStatus.Available, s.Status);
        Assert.Contains("turn-in point", s.Reason);
        w.Collected.Add("big red");
        Assert.Equal(QuestStatus.Done, Status.Of(bounty, w).Status);
    }

    [Fact]
    public void ATurnInPointIsUnavailableOnlyWhenEveryFactionThereIsHostile()
    {
        var w = new FakeWorld();
        var point = E(QuestGroup.TurnIns, "") with { FactionId = null, FactionIds = ["shek", "uc"] };
        w.HostileFactions.Add("shek");
        Assert.Equal(QuestStatus.Available, Status.Of(point, w).Status);
        w.HostileFactions.Add("uc");
        Assert.Equal(QuestStatus.Unavailable, Status.Of(point, w).Status);
    }

    [Fact]
    public void OtherGroups()
    {
        var w = new FakeWorld();
        Assert.Equal(QuestStatus.Available, Status.Of(E(QuestGroup.Bounties), w).Status);
        w.HostileFactions.Add("f");
        Assert.Equal(QuestStatus.Unavailable, Status.Of(E(QuestGroup.TurnIns, "t"), w).Status);
        Assert.Equal(QuestStatus.Unavailable, Status.Of(E(QuestGroup.Factions, "t"), w).Status);
        w.Joined.Add("r");
        Assert.Equal(QuestStatus.Done, Status.Of(E(QuestGroup.Recruits, "r"), w).Status);
        var map = E(QuestGroup.Exploration, "m") with { Revealed = ["t1", "t2"] };
        w.Found.Add("t1");
        Assert.Equal(QuestStatus.Available, Status.Of(map, w).Status);
        w.Found.Add("t2");
        Assert.Equal(QuestStatus.Done, Status.Of(map, w).Status);
    }
}
