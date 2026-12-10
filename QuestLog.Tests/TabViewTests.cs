using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
using QuestLog.Ui;
using Meitou.Simulation.Factions;
namespace QuestLog.Tests;

public class TabViewTests
{
    static Catalog Cat() => new([
        new QuestEntry { Id = "Bounties:seta", Group = QuestGroup.Bounties, Title = "Seta", Subject = "seta", HomeTowns = ["stack"],
            Where = "Stack", Bounty = 40000, PostedBy = "Shek Kingdom", Wants = CatalogBuilder.BountyWants,
            Gives = "c.40,000 bounty", Source = "Bounties Galore.mod" },
        new QuestEntry { Id = "Bounties:done", Group = QuestGroup.Bounties, Title = "Gorrillo", Subject = "g", Where = "Old Prison",
            Source = "gamedata.base" },
        new QuestEntry { Id = "Bounties:test", Group = QuestGroup.Bounties, Title = "_Bounty Test Char", Subject = "t", Internal = true },
        new QuestEntry { Id = "Bounties:quote", Group = QuestGroup.Bounties, Title = "'Four-Teeth' Milton", Subject = "q" },
        new QuestEntry { Id = "Recruits:hidden", Group = QuestGroup.Recruits, Title = "Hidden", Subject = "h" },
        new QuestEntry { Id = "Storylines:moll", Group = QuestGroup.Storylines, Title = "Moll", Subject = "moll", Where = "Flotsam",
            Tasks = [new("Bring Seta (carried in)", "c.500"), new("Have Beak Thing Claw", "Note From Moll")] },
    ], new Dictionary<string, string> { ["stack"] = "Stack" }, 1, 2);

    static QuestSnapshot Snap(Vector3? centre = null, IReadOnlySet<string>? marked = null) => new(new Dictionary<string, EntryState>
        {
            ["Bounties:seta"] = new(QuestStatus.Available, "", true, null),
            ["Bounties:done"] = new(QuestStatus.Done, "dead", true, null),
            ["Bounties:test"] = new(QuestStatus.Available, "", true, null),
            ["Bounties:quote"] = new(QuestStatus.Available, "", true, null),
            ["Recruits:hidden"] = new(QuestStatus.Available, "", false, null),
            ["Storylines:moll"] = new(QuestStatus.Available, "", true, null),
        }, new HashSet<string> { "Bounties:seta", "Storylines:moll" }, new Dictionary<string, IReadOnlyList<string>> { ["seta"] = ["Heretic!"] },
        new Dictionary<CharacterId, LoadedNpc>(), new Dictionary<CharacterId, LiveBounty>(),
        new Dictionary<string, Vector3> { ["stack"] = new(1000, 0, 1000) }, centre, 5, marked: marked);

    static UiBindings Fill(UiState ui, QuestSnapshot? snap = null, Catalog? cat = null)
    {
        var b = new UiBindings();
        TabView.Fill(b, cat ?? Cat(), "", snap ?? Snap(), ui, new QuestLog.Options());
        return b;
    }

    static UiState Browse(QuestGroup category, string? entry = null)
    {
        var ui = new UiState { Category = category };
        ui.Switch(JournalPage.Discover);
        ui.Entry = entry;
        return ui;
    }

    [Fact]
    public void EncyclopediaListsTitlesOnlyAndHistoryOmitsUnplayedEntries()
    {
        var ui = Browse(QuestGroup.Bounties);
        var b = Fill(ui);
        var titles = b.Lists["QuestEntries"];
        Assert.StartsWith(Palette.Tag(Palette.Ink), titles.Single(row => row.Id == "Bounties:seta").Caption.TrimStart());
        Assert.StartsWith(Palette.Tag(Palette.Muted), titles.Single(row => row.Id == "Bounties:quote").Caption.TrimStart());
        Assert.Contains(titles, row => row.Id == "undiscovered");
        Assert.DoesNotContain(titles, row => row.Id == "Bounties:test");
        Assert.DoesNotContain(titles, row => row.Id == "category:TurnIns");
        ui.Entry = "Bounties:quote";
        Assert.Empty(Fill(ui).Text["QuestDescription"]);
        ui.Entry = "Bounties:seta";
        Assert.Contains("Shek Kingdom", Fill(ui).Text["QuestDescription"]);
        Assert.Contains("QuestMapButton", b.Hidden);
        Assert.Contains("QuestTrackButton", b.Hidden);
        ui.Category = null;
        Assert.All(Fill(ui).Lists["QuestEntries"], row => Assert.False(row.Id.StartsWith("Bounties:", StringComparison.Ordinal)));
        ui.Switch(JournalPage.Completed);
        Assert.Empty(Fill(ui).Lists["QuestEntries"]);
    }

    [Fact]
    public void JournalDossierContainsTheTrackedBountysEvidence()
    {
        var b = Fill(new UiState { Entry = "Bounties:seta" });
        Assert.Equal(Palette.Tag(Palette.Gold) + "Seta", b.Text["QuestTitle"]);
        string text = b.Text["QuestDescription"];
        Assert.Contains("Wanted by: " + Palette.Tag(Palette.Ink) + "Shek Kingdom", text);
        Assert.Contains("Heretic!", text);
        Assert.Contains("Bounties Galore.mod", text);
        Assert.Contains("no turn-in point found in the data", text);
        Assert.Equal("UNPIN", b.Text["QuestTrackButton"]);
        Assert.DoesNotContain("QuestMapButton", b.Disabled);
    }

    [Fact]
    public void SeveralTasksAreListedOneByOne()
    {
        var b = Fill(new UiState { Group = "Storylines", Entry = "Storylines:moll" });
        string text = b.Text["QuestDescription"];
        Assert.Contains("Tasks:", text);
        Assert.Contains("1. Bring Seta (carried in)", text);
        Assert.Contains("2. Have Beak Thing Claw", text);
    }

    [Fact]
    public void CompletedQuestMovesToHistoryFromTheSnapshot()
    {
        var ui = new UiState { Entry = "Bounties:done" };
        ui.PendingTracks["Bounties:done"] = true;
        Assert.DoesNotContain(Fill(ui).Lists["QuestEntries"], row => row.Id == "Bounties:done");
        ui.Switch(JournalPage.Completed);
        var b = Fill(ui);
        Assert.Equal("Bounties:done", Assert.Single(b.Lists["QuestEntries"]).Id);
        Assert.DoesNotContain("QuestDoneButton", b.Actions);
    }

    [Fact]
    public void EmptyJournalAndHistoryHaveNoActionButtons()
    {
        var ui = new UiState();
        foreach (string id in Snap().Tracked) ui.PendingTracks[id] = false;
        Assert.Contains("QuestMapButton", Fill(ui).Hidden);
        Assert.Contains("QuestTrackButton", Fill(ui).Hidden);
        ui.Switch(JournalPage.Completed);
        ui.PendingTracks["Bounties:done"] = true;
        var history = Fill(ui);
        Assert.Single(history.Lists["QuestEntries"]);
        Assert.Contains("QuestMapButton", history.Hidden);
        Assert.Contains("QuestTrackButton", history.Hidden);
    }

    [Fact]
    public void ShowsTheCatalogStatusBeforeItIsReady()
    {
        var b = new UiBindings();
        TabView.Fill(b, null, "Reading quests...", QuestSnapshot.Empty, new UiState(), new QuestLog.Options());
        Assert.Equal("Reading quests...", b.Text["QuestDescription"]);
        Assert.Contains("QuestTrackButton", b.Hidden);
    }

    [Fact]
    public void ShowsTheSpawnNameWhereTheDataHasOnlyTokens()
    {
        var cat = new Catalog(
            [new QuestEntry { Id = "Recruits:r", Group = QuestGroup.Recruits, Title = "Unnamed recruit", Subject = "r", NameAtSpawn = true }],
            new Dictionary<string, string>(), 1, 0);
        var snap = new QuestSnapshot(new Dictionary<string, EntryState> { ["Recruits:r"] = new(QuestStatus.Available, "", true, null) },
            new HashSet<string> { "Recruits:r" }, new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<CharacterId, LoadedNpc>(),
            new Dictionary<CharacterId, LiveBounty>(), new Dictionary<string, Vector3>(), null, 5, new Dictionary<string, string> { ["r"] = "Ruka" });
        var b = Fill(new UiState { Group = "Recruits", Entry = "Recruits:r" }, snap, cat);
        Assert.Contains("Ruka", b.Lists["QuestEntries"][0].Caption);
        Assert.StartsWith(Palette.Tag(Palette.Gold), b.Lists["QuestEntries"][0].Caption);
        Assert.StartsWith(Palette.Tag(Palette.Gold) + "Ruka", b.Text["QuestTitle"]);
        Assert.Contains("no fixed home", b.Text["QuestDescription"]);
    }

    [Fact]
    public void ANewWorldDropsTheOldOnesClicks()
    {
        var ui = new UiState();
        ui.PendingTracks["Bounties:seta"] = false;
        ui.Entry = "Bounties:seta";
        var next = new QuestSnapshot(new Dictionary<string, EntryState>(), new HashSet<string>(), new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<CharacterId, LoadedNpc>(), new Dictionary<CharacterId, LiveBounty>(), new Dictionary<string, Vector3>(), null, 1,
            session: 2);
        Assert.Empty(ui.Tracked(next));
        Assert.Empty(ui.PendingTracks);
        Assert.Null(ui.Entry);
    }

    [Fact]
    public void ReusesTheListsUntilSomethingChanges()      // the bind runs every frame
    {
        var cat = Cat(); var snap = Snap(); var o = new QuestLog.Options();
        var ui = new UiState { Group = "Bounties", Entry = "Bounties:seta" };
        var b1 = new UiBindings(); TabView.Fill(b1, cat, "", snap, ui, o);
        var b2 = new UiBindings(); TabView.Fill(b2, cat, "", snap, ui, o);
        Assert.Same(b1.Lists["QuestEntries"], b2.Lists["QuestEntries"]);
        ui.Switch(JournalPage.Completed);
        var b3 = new UiBindings(); TabView.Fill(b3, cat, "", snap, ui, o);
        Assert.Empty(b3.Lists["QuestEntries"]);
    }

    [Fact]
    public void DetailsTellEntriesOfEachGroupApart()
    {
        var snap = Snap();
        string D(QuestEntry e, QuestStatus s = QuestStatus.Available, float? far = null) => TabView.Details(e, s, snap, far);
        Assert.Equal("c.40,000", D(new QuestEntry { Id = "b", Group = QuestGroup.Bounties, Title = "b", Bounty = 40000 }));
        Assert.Equal("c.6,000", D(new QuestEntry { Id = "r", Group = QuestGroup.Recruits, Title = "r", Cost = 6000 }));
        Assert.Equal("both", D(new QuestEntry { Id = "t", Group = QuestGroup.TurnIns, Title = "t", BountyDesk = true, BuysPrisoners = true }));
        Assert.Equal("slaves", D(new QuestEntry { Id = "t", Group = QuestGroup.TurnIns, Title = "t", BuysPrisoners = true }));
        Assert.Equal("2 places", D(new QuestEntry { Id = "m", Group = QuestGroup.Exploration, Title = "m", Revealed = ["a", "b"] }));
        Assert.Equal("2 tasks", D(Cat().ById["Storylines:moll"]));                                // steps not known yet
        Assert.Equal("Done, 1.2 km", D(Cat().ById["Storylines:moll"], QuestStatus.Done, 12000));
    }

    [Fact]
    public void StepsShowInTheDescription()
    {
        var cat = StepsTests.Story();
        var snap = new QuestSnapshot(new Dictionary<string, EntryState> { ["Storylines:moll"] = new(QuestStatus.Available, "", true, null) },
            new HashSet<string>(), new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<CharacterId, LoadedNpc>(),
            new Dictionary<CharacterId, LiveBounty>(), new Dictionary<string, Vector3>(), null, 5,
            steps: new Dictionary<string, StepState[]> { ["Storylines:moll"] = [StepState.Done, StepState.Open] });
        var ui = new UiState { Entry = "Storylines:moll" };
        ui.PendingTracks["Storylines:moll"] = true;
        var b = Fill(ui, snap, cat);

        string text = b.Text["QuestDescription"];
        Assert.Contains("Steps (1 of 2 done):", text);
        Assert.Contains(Palette.Tag(Palette.StepDone) + "done", text);
        Assert.Contains(Palette.Tag(Palette.StepOpen) + "open", text);
    }

    [Fact]
    public void AStorylineSaysWhereTheWantedPeopleAre()
    {
        var cat = new Catalog([new QuestEntry { Id = "Storylines:moll", Group = QuestGroup.Storylines, Title = "Moll", Subject = "moll",
            Targets = ["seta", "valtena", "longen"] }], new Dictionary<string, string> { ["stack"] = "Stack" }, 1, 0,
            targetNames: new Dictionary<string, string> { ["seta"] = "Seta", ["valtena"] = "Valtena", ["longen"] = "Longen" });
        var snap = new QuestSnapshot(new Dictionary<string, EntryState> { ["Storylines:moll"] = new(QuestStatus.Available, "", true, null) },
            new HashSet<string>(), new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<CharacterId, LoadedNpc>(),
            new Dictionary<CharacterId, LiveBounty>(), new Dictionary<string, Vector3> { ["stack"] = new(0, 0, 0) }, null, 5,
            discovered: new HashSet<string> { "stack" },
            wanted: new Dictionary<string, WantedPerson>
            {
                ["seta"] = new(UniqueState.Imprisoned, null), ["valtena"] = new(UniqueState.Alive, new(100, 0, 0)), ["longen"] = new(UniqueState.Alive, null),
            });
        var everything = new QuestLog.Options { Spoilers = SpoilerMode.Everything };
        string text = TabView.Describe(cat, snap, cat.ById["Storylines:moll"], everything, new HashSet<string>());
        Assert.Contains("Where they are: " + Palette.Tag(Palette.Ink) + "Valtena: in Stack; Seta: imprisoned; 1 not seen yet", text);
        // Under "Places I've found" only people you met are placed: nobody met, no row.
        Assert.DoesNotContain("Where they are", TabView.Describe(cat, snap, cat.ById["Storylines:moll"], new QuestLog.Options(), new HashSet<string>()));
        var nobody = new QuestSnapshot(snap.States, snap.Tracked, snap.Heard, snap.Loaded, snap.Bounties, snap.TownPositions, null, 5);
        Assert.DoesNotContain("Where they are", TabView.Describe(cat, nobody, cat.ById["Storylines:moll"], everything, new HashSet<string>()));
    }

}
