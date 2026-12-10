using QuestLog.Data;
namespace QuestLog.Tests;

public class EntryTextTests
{
    [Fact]
    public void WritesWantsAndGivesFromFacts()
    {
        var d = new QData();
        d.AddName("seta", "High Inquisitor Seta"); d.AddName("valtena", "High Inquisitor Valtena");
        d.AddName("note", "Note From Moll"); d.AddName("hn", "The Holy Nation");
        var facts = new[]
        {
            new Facts([new Req(ReqKind.Carry, "seta"), new Req(ReqKind.Carry, "valtena")],
                [new Rew(RewKind.Give, "note", 1), new Rew(RewKind.Relations, "hn", -40)], [], ""),
            new Facts([], [new Rew(RewKind.Action, "GIVE_MONEY", 1000), new Rew(RewKind.Action, "TAKE_MONEY", 2500),
                new Rew(RewKind.Action, "JOIN_SQUAD_FAST")], [], ""),
        };
        Assert.Equal("Bring High Inquisitor Seta or High Inquisitor Valtena (carried in). Costs c.2,500", EntryText.Wants(d, facts));
        Assert.Equal("Note From Moll; The Holy Nation -40; c.1,000; joins your squad", EntryText.Gives(d, facts));
        var many = new[] { new Facts([.. Enumerable.Range(1, 7).Select(i => new Req(ReqKind.Carry, $"p{i}"))], [], [], "") };
        Assert.Equal("Bring <p1> or <p2> or <p3> or <p4> or <p5>, or 2 others (carried in)", EntryText.Wants(d, many));
    }
}
