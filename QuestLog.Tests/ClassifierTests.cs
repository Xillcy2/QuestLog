using QuestLog.Data;
namespace QuestLog.Tests;

public class ClassifierTests
{
    static QData Tree()
    {
        var d = new QData();
        var pay = new QRecord("a-pay", "DIALOG_ACTION", ""); pay.Ints["action name"] = 9; d.Add(pay);
        var join = new QRecord("a-join", "DIALOG_ACTION", ""); join.Ints["action name"] = 18; d.Add(join);
        var take = new QRecord("a-take", "DIALOG_ACTION", ""); take.Ints["action name"] = 8; d.Add(take);
        d.Add(new QRecord("root", "DIALOGUE", "Moll talk").With("lines", "l1").With("is character", "moll"));
        d.Add(new QRecord("l1", "DIALOGUE_LINE", "").With("target carrying character", "seta").With("effects", "a-pay", 100).With("lines", "l2"));
        d.Add(new QRecord("l2", "DIALOGUE_LINE", "").With("world state", "ws", 1).With("lines", "l1"));   // a loop
        d.Add(new QRecord("hire", "DIALOGUE", "Hire").With("lines", "h1"));
        d.Add(new QRecord("h1", "DIALOGUE_LINE", "").With("effects", "a-join").With("effects", "a-take", 2500));
        return d;
    }

    [Fact]
    public void WalksWithoutLoopingAndClassifies()
    {
        var d = Tree();
        var nodes = Classifier.Walk(d, d.Find("root")!);
        Assert.Equal(3, nodes.Count);
        var c = Classifier.Classify(d, nodes);
        Assert.Contains(Category.DeliverPerson, c.Categories);
        Assert.Contains(Category.GivesMoney, c.Categories);
        Assert.Contains(Category.WorldStateGated, c.Categories);
        Assert.Equal(["moll"], Classifier.Restrict(nodes.Take(1)));
    }

    [Fact]
    public void HireForMoneyReplacesRecruit()
    {
        var d = Tree();
        var nodes = Classifier.Walk(d, d.Find("hire")!);
        var c = Classifier.Classify(d, nodes);
        var personal = Classifier.ForCharacter(d, nodes, c);
        Assert.Contains(Category.HireForMoney, personal);
        Assert.DoesNotContain(Category.Recruit, personal);
    }
}
