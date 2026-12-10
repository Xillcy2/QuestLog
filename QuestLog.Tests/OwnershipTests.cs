using QuestLog.Data;
namespace QuestLog.Tests;

public class OwnershipTests
{
    [Fact]
    public void FindsOwnersThroughPackagesAndSquadsAndHomeTowns()
    {
        var d = new QData();
        d.Add(new QRecord("base-pk", "DIALOGUE_PACKAGE", "Base").With("dialogs", "dlg", 1, 0, 0));
        d.Add(new QRecord("pk", "DIALOGUE_PACKAGE", "Moll pack").With("inheritsFrom", "base-pk"));
        d.Add(new QRecord("dlg", "DIALOGUE", "talk"));
        d.Add(new QRecord("moll", "CHARACTER", "Moll").With("dialogue package", "pk"));
        d.Add(new QRecord("guard", "CHARACTER", "Ninja"));
        d.Add(new QRecord("sq", "SQUAD_TEMPLATE", "Moll squad").With("leader", "moll").With("squad", "guard").With("dialog squad", "pk"));
        d.Add(new QRecord("town", "TOWN", "Flotsam Village").With("residents", "sq"));
        d.Add(new QRecord("town-b", "TOWN", "Flotsam (taken)").With("override town", "town").With("residents", "sq"));

        var o = Ownership.Build(d);
        Assert.Contains("moll", o.DialogueSpeakers["dlg"]);
        Assert.Contains("guard", o.DialogueSpeakers["dlg"]);
        Assert.Equal(["sq"], o.SquadsOf["moll"]);
        var home = o.HomeTowns("moll");
        Assert.Single(home);                                 // the variant folds into one base town
        Assert.Equal(o.BaseTowns("town")[0], home[0]);
        Assert.Equal(o.BaseTowns("town-b")[0], home[0]);
    }

    [Fact]
    public void FoldsVariantLoopsAndSharedVariantsIntoThePlacedTowns()
    {
        // As the overhauls do it: Bast lists its variants, the variants list each other in a loop, a stray "(override)" record lists one too,
        // and a generic variant is shared by two real towns.
        var d = new QData();
        d.Add(new QRecord("bast", "TOWN", "Bast").With("override town", "takeover").With("override town", "inaba"));
        d.Add(new QRecord("takeover", "TOWN", "Bast (override) HN takeover").With("override town", "inaba").With("residents", "sq"));
        d.Add(new QRecord("inaba", "TOWN", "Bast (override) Inaba dead").With("override town", "takeover"));
        d.Add(new QRecord("rebuild", "TOWN", "Bast (override) partial rebuild").With("override town", "takeover"));
        d.Add(new QRecord("ratch", "TOWN", "Ratch").With("override town", "fishing"));
        d.Add(new QRecord("karn", "TOWN", "Karn").With("override town", "fishing"));
        d.Add(new QRecord("fishing", "TOWN", "Fishing Village (override)").With("residents", "sq2"));
        d.Add(new QRecord("loop1", "TOWN", "Lost (override) a").With("override town", "loop2"));
        d.Add(new QRecord("loop2", "TOWN", "Lost (override) b").With("override town", "loop1"));
        d.Add(new QRecord("moll", "CHARACTER", "Moll"));
        d.Add(new QRecord("fisher", "CHARACTER", "Fisher"));
        d.Add(new QRecord("sq", "SQUAD_TEMPLATE", "Moll squad").With("leader", "moll"));
        d.Add(new QRecord("sq2", "SQUAD_TEMPLATE", "Fishers").With("leader", "fisher"));

        var o = Ownership.Build(d);
        Assert.Equal(["bast"], o.BaseTowns("takeover"));                  // the stray "(override)" record that lists it stands for Bast too
        Assert.Equal(["bast"], o.BaseTowns("rebuild"));
        Assert.Equal("bast", o.BaseTowns("inaba")[0]);
        Assert.Equal("bast", o.BaseTowns("bast")[0]);
        Assert.Equal(["bast"], o.HomeTowns("moll"));
        Assert.Equal(["karn", "ratch"], o.BaseTowns("fishing"));          // a shared variant belongs to each town that reaches it
        Assert.Equal(["karn", "ratch"], o.HomeTowns("fisher"));
        Assert.Equal(["loop1"], o.BaseTowns("loop1"));                     // a loop nobody reaches stays itself
    }

    [Fact]
    public void AVariantNoTownListsFoldsByItsName()
    {
        var d = new QData();
        d.Add(new QRecord("hub", "TOWN", "The Hub"));
        d.Add(new QRecord("hub-shek", "TOWN", "The Hub (override) shek"));               // listed by no town (switched on outside the records)
        d.Add(new QRecord("hub-ruin", "TOWN", "The Hub [override] ruins"));
        d.Add(new QRecord("ghost", "TOWN", "Nowhere (override) x").With("override town", "ghost-2"));   // no town of that name: stays itself
        d.Add(new QRecord("ghost-2", "TOWN", "Nowhere (override) y"));
        d.Add(new QRecord("hub-1", "TOWN", "The Hub (override) shek stage 1").With("override town", "hub-2"));  // a stray chain: all The Hub
        d.Add(new QRecord("hub-2", "TOWN", "The Hub (override) shek stage 2"));
        var o = Ownership.Build(d);
        Assert.Equal(["hub"], o.BaseTowns("hub-shek"));
        Assert.Equal(["hub"], o.BaseTowns("hub-ruin"));
        Assert.Equal(["ghost"], o.BaseTowns("ghost"));
        Assert.Equal(["ghost"], o.BaseTowns("ghost-2"));
        Assert.Equal(["hub"], o.BaseTowns("hub-2"));
        Assert.Equal(["hub"], o.BaseTowns("hub"));
    }
}
