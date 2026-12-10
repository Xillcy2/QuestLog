using Meitou.Data.Gameplay;
using QuestLog.Live;
namespace QuestLog.Tests;

/// <summary>
/// Whether the player had a hand in a world state that holds (<see cref="Involvement"/>): a state about someone's fate (dead or captive) is the
/// player's only when one of those people is dead or held by the player; a state about the player's standing or the living is always theirs.
/// </summary>
public class InvolvementTests
{
    static WorldEventStateData State(IReadOnlyList<(string, int)>? isList = null, IReadOnlyList<(string, int)>? isNot = null,
        IReadOnlyList<(string, bool)>? ally = null) =>
        new() { Id = "ws", Name = "ws", NpcIs = isList ?? [], NpcIsNot = isNot ?? [], PlayerAlly = ally ?? [] };

    static readonly Func<string, bool> Nobody = _ => false;

    [Fact]
    public void AFateOthersDecidedIsNotYours()
    {
        var phoenixDead = State(isList: [("phoenix", 0)]);
        Assert.False(Involvement.Of(phoenixDead, Nobody));
        Assert.True(Involvement.Of(phoenixDead, id => id == "phoenix"));
    }

    [Fact]
    public void OneFateOfYoursIsEnough()
    {
        var both = State(isList: [("phoenix", 0), ("seto", 2), ("tinfist", 1)]);
        Assert.False(Involvement.Of(both, Nobody));
        Assert.True(Involvement.Of(both, id => id == "seto"));
        Assert.False(Involvement.Of(both, id => id == "tinfist"));        // being alive is nobody's doing
    }

    [Fact]
    public void NotAliveCountsAsAFate()
    {
        var notAlive = State(isNot: [("bayan", 1)]);
        Assert.False(Involvement.Of(notAlive, Nobody));
        Assert.True(Involvement.Of(notAlive, id => id == "bayan"));
        Assert.True(Involvement.Of(State(isNot: [("bayan", 0)]), Nobody));  // "not dead": about the living
    }

    [Fact]
    public void AStateAboutYourStandingOrTheLivingIsYours()
    {
        Assert.True(Involvement.Of(State(ally: [("shek", true)]), Nobody));
        Assert.True(Involvement.Of(State(isList: [("esata", 1)]), Nobody));
        Assert.True(Involvement.Of(State(), Nobody));
    }
}
