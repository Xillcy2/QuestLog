using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using Meitou.Data.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using QuestLog.Data;
using QuestLog.Live;
using QuestLog.Ui;
namespace QuestLog.Tests;

/// <summary>The link with Bounty Dossiers: finding it, its answers, and every place that shows where someone is. Seta's place is hidden, Moll's is not.</summary>
public class PlaceLinkTests
{
    static readonly CharacterId SetaId = new(5, 1), MollId = new(6, 1);
    static readonly Vector3 SetaAt = new(1200, 0, 1200);

    static readonly Catalog Cat = new([
        new QuestEntry { Id = "Bounties:seta", Group = QuestGroup.Bounties, Title = "Seta", Subject = "seta", HomeTowns = ["stack"], Where = "Stack",
            Bounty = 40000, PostedBy = "Shek Kingdom", TurnIns = ["TurnIns:town:admag", "TurnIns:town:squin"] },
        new QuestEntry { Id = "Storylines:seta", Group = QuestGroup.Storylines, Title = "Seta", Subject = "seta", HomeTowns = ["stack"], Where = "Stack",
            Targets = ["moll"] },
        new QuestEntry { Id = "Storylines:moll", Group = QuestGroup.Storylines, Title = "Moll", Subject = "moll", HomeTowns = ["flot"], Where = "Flotsam",
            Targets = ["seta"] },
        new QuestEntry { Id = "TurnIns:town:admag", Group = QuestGroup.TurnIns, Title = "Admag", Where = "Admag", HomeTowns = ["admag"] },
        new QuestEntry { Id = "TurnIns:town:squin", Group = QuestGroup.TurnIns, Title = "Squin", Where = "Squin", HomeTowns = ["squin"] },
    ], new Dictionary<string, string> { ["stack"] = "Stack", ["flot"] = "Flotsam", ["admag"] = "Admag", ["squin"] = "Squin" }, 1, 1);

    static readonly Dictionary<string, Vector3> Towns = new()
    {
        ["stack"] = new(1000, 0, 1000), ["flot"] = new(3000, 0, 3000), ["admag"] = new(90000, 0, 0), ["squin"] = new(2000, 0, 1000),
    };

    static QuestSnapshot Snap(bool hidden, Journal? journal = null, Vector3? centre = null, IReadOnlyList<LiveBounty>? bounties = null, UniqueState state = UniqueState.Alive)
    {
        var world = new FakeWorld();
        world.Found.UnionWith(["stack", "flot", "admag", "squin"]);
        world.States["seta"] = state;
        var j = journal ?? new Journal();
        j.Met.Add("seta");
        var facts = new WorldFacts(world, new Dictionary<string, Vector3> { ["seta"] = SetaAt, ["moll"] = new(3000, 0, 3100) },
            new Dictionary<CharacterId, string> { [SetaId] = "seta", [MollId] = "moll" }, bounties ?? [], Towns, centre, 10, world.Found)
            { HiddenPlaces = new HashSet<string>(hidden ? ["seta", "nobody"] : []) };
        return SnapshotBuilder.Build(Cat, facts, j, SpoilerMode.Places, firstRun: true).Snapshot;
    }

    static UiBindings Fill(QuestSnapshot snap, UiState ui)
    {
        var b = new UiBindings();
        TabView.Fill(b, Cat, "", snap, ui, new QuestLog.Options());
        return b;
    }

    static Journal Tracking(params string[] ids) { var j = new Journal(); j.Tracked.UnionWith(ids); return j; }

    /// <summary>An assembly of that name with a public static method of that shape, as another mod's DLL would have.</summary>
    static Assembly Made(string assembly, string type, string method, Type returns, params Type[] takes)
    {
        var t = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(assembly), AssemblyBuilderAccess.Run).DefineDynamicModule("m")
            .DefineType(type, TypeAttributes.Public | TypeAttributes.Class);
        var il = t.DefineMethod(method, MethodAttributes.Public | MethodAttributes.Static, returns, takes).GetILGenerator();
        il.DeclareLocal(returns);
        il.Emit(OpCodes.Ldc_I4_0);
        if (returns == typeof(bool?)) il.Emit(OpCodes.Newobj, typeof(bool?).GetConstructor([typeof(bool)])!);
        il.Emit(OpCodes.Ret);
        t.CreateType();
        return t.Assembly;
    }

    [Fact]
    public void FindsTheAnswerByNameWhereverItIsInTheList()
    {
        var other = typeof(PlaceLinkTests).Assembly;
        var good = Made("BountyDossiers", "BountyDossiers.Api", "LocationKnown", typeof(bool?), typeof(string));
        Assert.False(PlaceLink.Find([other, good])!("seta"));
        Assert.NotNull(PlaceLink.Find([good, other]));
    }

    [Fact]
    public void WithoutItOrWithOneThatCannotAnswerThereIsNoLink()
    {
        Assert.Null(PlaceLink.Find([typeof(PlaceLinkTests).Assembly]));
        Assert.Null(PlaceLink.Find([Made("BountyDossiers", "BountyDossiers.Old", "LocationKnown", typeof(bool?), typeof(string))]));
        Assert.Null(PlaceLink.Find([Made("BountyDossiers", "BountyDossiers.Api", "Other", typeof(bool?), typeof(string))]));
        Assert.Null(PlaceLink.Find([Made("BountyDossiers", "BountyDossiers.Api", "LocationKnown", typeof(bool), typeof(string))]));
        Assert.Null(PlaceLink.Find([Made("BountyDossiers", "BountyDossiers.Api", "LocationKnown", typeof(bool?), typeof(int))]));
        Assert.Null(PlaceLink.Find([Made("SomethingElse", "BountyDossiers.Api", "LocationKnown", typeof(bool?), typeof(string))]));
        Assert.Empty(PlaceLink.Hidden(["seta"]));                              // the real look: the tests run without Bounty Dossiers
        Assert.Equal("not here", PlaceLink.State);
    }

    [Fact]
    public void OnlyFalseHidesAndAFailedCallHidesNobody()
    {
        bool? Ask(string r) => r switch { "hidden" => false, "known" => true, _ => null };
        Assert.Equal(["hidden"], PlaceLink.Hidden(Ask, ["known", "hidden", "nobody", ""], out string error)!);
        Assert.Equal("", error);
        Assert.Null(PlaceLink.Hidden(r => r == "bad" ? throw new InvalidOperationException("Seta is in Stack") : false, ["hidden", "bad"], out error));
        Assert.Equal("InvalidOperationException", error);                      // never the message: it could name someone
    }

    [Fact]
    public void TheSnapshotHoldsNoPlaceOfThem()
    {
        var open = Snap(false); var snap = Snap(true);
        foreach (string id in new[] { "Bounties:seta", "Storylines:seta" })
        {
            Assert.Equal(SetaAt, open.States[id].LivePosition);
            Assert.Equal(SetaAt, open.PositionOf(Cat.ById[id]));
            Assert.Null(snap.States[id].LivePosition);
            Assert.Null(snap.PositionOf(Cat.ById[id]));                        // not their home town either
            Assert.True(snap.States[id].Shown);                                // still listed as before
        }
        Assert.Equal(SetaAt, open.Wanted["seta"].At);
        Assert.Null(snap.Wanted["seta"].At);
        Assert.NotNull(snap.PositionOf(Cat.ById["Storylines:moll"]));
    }

    [Theory]
    [InlineData("Bounties", "Bounties:seta")]
    [InlineData("Storylines", "Storylines:seta")]
    public void TheTabSaysAskABarkeepInstead(string group, string id)
    {
        foreach (bool hidden in new[] { false, true })
        {
            var b = Fill(Snap(hidden, Tracking(id)), new UiState { Group = group, Entry = id });
            var row = b.Lists["QuestEntries"].Single(i => i.Id == id);
            string text = b.Text["QuestDescription"];
            Assert.Equal(hidden, row.Caption.Contains("Ask a barkeep"));
            Assert.Equal(!hidden, text.Contains("Stack"));
            Assert.Equal(hidden, text.Contains(TabView.NotKnown));
            Assert.Equal(!hidden, text.Contains("Where now"));
            Assert.Equal(hidden, b.Disabled.Contains("QuestMapButton"));
            Assert.False(hidden && row.Caption.Contains("Stack"));
        }
    }

    [Fact]
    public void ANoteOfWhereTheyWereIsHiddenToo()
    {
        var known = new EntryState(QuestStatus.Available, "", true, null, SetaAt);
        QuestSnapshot With(bool hidden) => new(new Dictionary<string, EntryState> { ["Bounties:seta"] = known }, new HashSet<string>(),
            new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<CharacterId, LoadedNpc>(), new Dictionary<CharacterId, LiveBounty>(),
            new Dictionary<string, Vector3>(), null, 5) { HiddenPlaces = new HashSet<string>(hidden ? ["seta"] : []) };
        Assert.Equal(SetaAt, With(false).PositionOf(Cat.ById["Bounties:seta"]));
        Assert.Null(With(true).PositionOf(Cat.ById["Bounties:seta"]));
    }

    [Fact]
    public void AStorylineThatWantsThemDoesNotSayWhere()
    {
        string Text(bool hidden, UniqueState state = UniqueState.Alive)
        {
            const string id = "Storylines:moll";
            var ui = new UiState();
            if (state == UniqueState.Dead) ui.Switch(JournalPage.Completed);
            ui.Entry = id;
            return Fill(Snap(hidden, Tracking(id), state: state), ui).Text["QuestDescription"];
        }
        Assert.Contains("Seta: in Stack", Text(false));
        Assert.Contains("Seta: ask a barkeep", Text(true));
        Assert.DoesNotContain("Stack", Text(true));
        Assert.Contains("Seta: dead, in Stack", Text(false, UniqueState.Dead));
        Assert.Contains("Seta: dead", Text(true, UniqueState.Dead));
        Assert.DoesNotContain("Stack", Text(true, UniqueState.Dead));
    }

    [Fact]
    public void NoPinButTheirTurnInsStayAndAreNotSortedByTheirPlace()
    {
        var tracked = new HashSet<string> { "Bounties:seta" };
        var live = new Dictionary<string, Vector3> { ["seta"] = SetaAt };
        Assert.Equal(["Bounties:seta", "TurnIns:town:squin", "TurnIns:town:admag"],
            MapPins.Pins(Cat, Snap(false), tracked, "Storylines:seta", SpoilerMode.Places, live).Select(p => p.EntryId).Where(id => id != "Storylines:seta"));
        Assert.Equal(["TurnIns:town:admag", "TurnIns:town:squin"],             // by name: with no squad to measure from, their place would decide
            MapPins.Pins(Cat, Snap(true), tracked, "Storylines:seta", SpoilerMode.Places, live).Select(p => p.EntryId));
    }

    [Fact]
    public void NoOutlineOrTownPlanDot()      // the dots ask the same rule (TownPlanPart.People)
    {
        Assert.True(Outlines.Shown(Cat, Snap(false), "seta", new QuestLog.Options()));
        Assert.False(Outlines.Shown(Cat, Snap(true), "seta", new QuestLog.Options()));
        Assert.True(Outlines.Shown(Cat, Snap(true), "moll", new QuestLog.Options()));
    }

    [Fact]
    public void TheCarryingLineLeavesOutAHiddenGiversTown()
    {
        Assert.Contains("Seta wants them (Stack)", CarryLine.Text(Cat, Snap(false), MollId)!.Value.Tip);
        string tip = CarryLine.Text(Cat, Snap(true), MollId)!.Value.Tip;
        Assert.Contains("Seta wants them", tip);
        Assert.DoesNotContain("Stack", tip);
        Assert.StartsWith("Carrying Seta: c.40,000 bounty", CarryLine.Text(Cat, Snap(true), SetaId)!.Value.Line);
    }

    [Fact]
    public void NoNearbyAlertUntilItIsKnownThenOneAtOnceAndTheirDeathIsStillSaid()
    {
        var alerts = new Alerts(); var near = new Dictionary<string, float> { ["seta"] = 1000 }; var nobody = new HashSet<string>();
        QuestSnapshot Tracked(bool hidden) => Snap(hidden, Tracking("Bounties:seta", "Storylines:seta"));
        Assert.Empty(alerts.Check(Cat, Tracked(true), near, nobody, false));
        Assert.Single(alerts.Check(Cat, Tracked(false), near, nobody, false), m => m.StartsWith("Tracked nearby: Seta"));     // part 1 was bought
        Assert.Empty(alerts.Check(Cat, Tracked(false), near, nobody, false));
        Assert.Empty(alerts.Check(Cat, Tracked(true), near, nobody, false));                                                  // refunded
        Assert.Single(alerts.Check(Cat, Tracked(false), near, nobody, false));                                                // bought again
        Assert.Single(new Alerts().Check(Cat, Tracked(true), near, new HashSet<string> { "seta" }, false), m => m.StartsWith("Seta is dead"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATurnInPointStaysWithoutAHiddenPersonsName(bool someoneElse)
    {
        QuestEntry Person(string id, string title, bool desk) => new() { Id = $"TurnIns:{id}:squin", Group = QuestGroup.TurnIns, Title = title, Subject = id,
            HomeTowns = ["squin"], Where = "Squin", Listed = false, BountyDesk = desk };
        List<QuestEntry> people = [Person("seta", "Seta", true), .. someoneElse ? [Person("guard", "Guard", false)] : Array.Empty<QuestEntry>()];
        var point = new QuestEntry { Id = "TurnIns:town:squin", Group = QuestGroup.TurnIns, Title = "Squin", Where = "Squin", HomeTowns = ["squin"],
            Members = [.. people.Select(p => p.Id)], PeopleNames = someoneElse ? "Seta, Guard" : "Seta" };
        var prey = new QuestEntry { Id = "Bounties:prey", Group = QuestGroup.Bounties, Title = "Prey", Subject = "prey", TurnIns = [point.Id] };
        var cat = new Catalog([.. people, point, prey], new Dictionary<string, string> { ["squin"] = "Squin" }, 0, 1);
        foreach (bool hidden in new[] { false, true })
        {
            var snap = new QuestSnapshot(cat.Entries.ToDictionary(e => e.Id, _ => new EntryState(QuestStatus.Available, "", true, null)),
                new HashSet<string> { prey.Id }, new Dictionary<string, IReadOnlyList<string>>(),
                new Dictionary<CharacterId, LoadedNpc> { [MollId] = new(MollId, "prey", QuestGroup.Bounties) }, new Dictionary<CharacterId, LiveBounty>(),
                Towns, SetaAt, 5) { HiddenPlaces = new HashSet<string>(hidden ? ["seta"] : []) };
            string here = TabView.Describe(cat, snap, point, new QuestLog.Options(), new HashSet<string>());
            string bounty = TabView.Describe(cat, snap, prey, new QuestLog.Options(), new HashSet<string>());
            var pin = MapPins.Pins(cat, snap, new HashSet<string> { prey.Id }, null, SpoilerMode.Places).Single(p => p.EntryId == point.Id);
            string tip = CarryLine.Text(cat, snap, MollId)!.Value.Tip;
            foreach (string text in new[] { here, bounty, pin.Label + pin.Tooltip, tip })
            {
                Assert.Equal(!hidden, text.Contains("Seta"));
                Assert.Contains("Squin", text);
                Assert.Equal(someoneElse, text.Contains("Guard"));
            }
            Assert.DoesNotContain("()", tip);
        }
    }

    [Fact]
    public void CarryingAHiddenRandomBountyStillNamesTheNearestTurnIn()
    {
        var desk = new QuestEntry { Id = "TurnIns:d:admag", Group = QuestGroup.TurnIns, Title = "Guard", Subject = "d", FactionName = "Shek Kingdom",
            Listed = false, BountyDesk = true };
        var point = new QuestEntry { Id = "TurnIns:town:admag", Group = QuestGroup.TurnIns, Title = "Admag", Where = "Admag", HomeTowns = ["admag"],
            Members = [desk.Id], BountyDesk = true };
        var cat = new Catalog([desk, point], new Dictionary<string, string>(), 0, 0);
        var id = new CharacterId(9, 1);
        var world = new FakeWorld();
        world.Found.Add("admag");
        var facts = new WorldFacts(world, new Dictionary<string, Vector3>(), new Dictionary<CharacterId, string>(),
            [new LiveBounty(id, "nobody", "Nobody", 900, "Shek Kingdom", SetaAt)], Towns, null, 10, world.Found) { HiddenPlaces = new HashSet<string> { "nobody" } };
        var snap = SnapshotBuilder.Build(cat, facts, new Journal(), SpoilerMode.Places, firstRun: true).Snapshot;
        Assert.Empty(snap.Live);
        Assert.Contains("Nearest turn-in: Admag", CarryLine.Text(cat, snap, id)!.Value.Line);
    }

    [Fact]
    public void ARandomBountyEntryOfTheirsIsLeftOutButStaysTracked()
    {
        var seen = new LiveBounty(new(9, 1), "nobody", "Nobody", 900, "Shek Kingdom", SetaAt);
        string id = SnapshotBuilder.LiveBountyId("nobody", "Nobody");
        var j = Tracking(id);
        Assert.Contains(Snap(false, j, bounties: [seen]).Live, e => e.Id == id);
        foreach (IReadOnlyList<LiveBounty> now in new[] { [seen], Array.Empty<LiveBounty>() })        // in the world, and out of sight
        {
            var snap = Snap(true, j, bounties: now);
            Assert.Empty(snap.Live);
            Assert.DoesNotContain(id, snap.States.Keys);
            Assert.Contains(id, snap.Tracked);
        }
        Assert.Contains(Snap(false, j).Live, e => e.Id == id);
    }
}
