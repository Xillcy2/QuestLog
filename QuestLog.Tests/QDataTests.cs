using QuestLog.Data;
namespace QuestLog.Tests;

public class QDataTests
{
    [Fact]
    public void FindsByIdAndTypeAndNames()
    {
        var d = new QData();
        d.Add(new QRecord("1-a", "CHARACTER", "Moll").With("faction", "9-a"));
        d.AddName("9-a", "Flotsam Ninjas");
        Assert.Equal("Moll", d.Find("1-a")!.Name);
        Assert.Single(d.OfType("CHARACTER"));
        Assert.Empty(d.OfType("TOWN"));
        Assert.Equal("Flotsam Ninjas", d.NameOf("9-a"));
        Assert.Equal("<x>", d.NameOf("x"));
        Assert.Equal("9-a", d.Find("1-a")!.Ref("faction")[0].Target);
        Assert.Empty(d.Find("1-a")!.Ref("missing"));
    }
}
