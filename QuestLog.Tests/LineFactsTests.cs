using QuestLog.Data;
namespace QuestLog.Tests;

public class LineFactsTests
{
    static QData Sample()
    {
        var d = new QData();
        var cond = new QRecord("c1", "DIALOG_ACTION", "money"); cond.Ints["condition name"] = 2; d.Add(cond);
        var act = new QRecord("a1", "DIALOG_ACTION", "pay"); act.Ints["action name"] = 9; d.Add(act);
        var line = new QRecord("l1", "DIALOGUE_LINE", "")
            .With("target carrying character", "seta")
            .With("target has item", "claw")
            .With("world state", "ws1", 1)
            .With("conditions", "c1", 500)
            .With("effects", "a1", 1000)
            .With("give item", "note", 1)
            .With("change relations", "hn", -40);
        line.Strings["text0"] = "Bring me an inquisitor.";
        line.Strings["text10"] = "longer key";
        d.Add(line);
        return d;
    }

    [Fact]
    public void ReadsRequirementsRewardsGatesAndText()
    {
        var d = Sample();
        var f = LineFacts.Of(d, d.Find("l1")!);
        Assert.Contains(new Req(ReqKind.Carry, "seta"), f.Req);
        Assert.Contains(new Req(ReqKind.Item, "claw"), f.Req);
        Assert.Contains(new Req(ReqKind.Condition, "PLAYERMONEY", 500), f.Req);
        Assert.Contains(new Rew(RewKind.Action, "GIVE_MONEY", 1000), f.Rew);
        Assert.Contains(new Rew(RewKind.Give, "note", 1), f.Rew);
        Assert.Contains(new Rew(RewKind.Relations, "hn", -40), f.Rew);
        Assert.Contains(new Gate("ws1", true), f.Gates);
        Assert.Equal("Bring me an inquisitor.", f.Text);
        Assert.Equal("PLAYERMONEY", new Req(ReqKind.Condition, "PLAYERMONEY").Key);         // the scan's keys, for the classifier
        Assert.Equal("carry", new Req(ReqKind.Carry, "seta").Key);
        Assert.Equal("give", new Rew(RewKind.Give, "note").Key);
    }
}
