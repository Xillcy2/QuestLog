using System.Numerics;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
using Meitou.Simulation.Factions;
namespace QuestLog.Tests;

public class SnapshotTests
{
    static Catalog Cat() => new([
        new QuestEntry { Id = "Bounties:seta", Group = QuestGroup.Bounties, Title = "Seta", Subject = "seta", HomeTowns = ["stack"] },
        new QuestEntry { Id = "Storylines:moll", Group = QuestGroup.Storylines, Title = "Moll", Subject = "moll", Targets = ["seta"],
            HomeTowns = ["flot"] },
    ], new Dictionary<string, string>(), 1, 1);

    [Fact]
    public void BuildsStatesAnnouncesOnceAndStaysQuietOnFirstRun()
    {
        var w = new FakeWorld(); w.Found.Add("stack"); var j = new Journal();
        var facts = new WorldFacts(w, new Dictionary<string, Vector3> { ["seta"] = new(1, 0, 2) }, new Dictionary<CharacterId, string>(), [],
            new Dictionary<string, Vector3> { ["stack"] = new(5, 0, 5) }, null, 10);
        var (snap, done) = SnapshotBuilder.Build(Cat(), facts, j, SpoilerMode.Places, firstRun: true);
        Assert.True(snap.States["Bounties:seta"].Shown);
        Assert.False(snap.States["Storylines:moll"].Shown);
        Assert.Equal(new Vector3(1, 0, 2), snap.States["Bounties:seta"].LivePosition);
        Assert.Empty(done);

        w.States["seta"] = UniqueState.Dead; w.ByYou.Add("seta");
        (snap, done) = SnapshotBuilder.Build(Cat(), facts, j, SpoilerMode.Places, firstRun: false);
        Assert.Equal(["Storylines:moll"], done.Select(e => e.Id));             // you killed Moll's only target; a body still pays half the bounty
        Assert.Equal(QuestStatus.Available, snap.States["Bounties:seta"].Status);
        Assert.DoesNotContain("Bounties:seta", snap.Started);
        w.Collected.Add("seta");
        (snap, done) = SnapshotBuilder.Build(Cat(), facts, j, SpoilerMode.Places, firstRun: false);
        Assert.Equal(["Bounties:seta"], done.Select(e => e.Id));
        Assert.Equal(QuestStatus.Done, snap.States["Bounties:seta"].Status);
        Assert.Contains("Bounties:seta", snap.Started);
        (_, done) = SnapshotBuilder.Build(Cat(), facts, j, SpoilerMode.Places, firstRun: false);
        Assert.Empty(done);                                                     // announced once
    }

    [Fact]
    public void WhatOthersDidIsNeverAnnouncedAsDone()
    {
        // Someone else killed Moll's target and caught Seta (a town's guards carrying her off counts as imprisoned): nothing of it was the player's.
        var w = new FakeWorld(); w.Found.Add("stack"); w.Found.Add("flot"); var j = new Journal();
        var facts = new WorldFacts(w, new Dictionary<string, Vector3>(), new Dictionary<CharacterId, string>(), [], new Dictionary<string, Vector3>(),
            null, 10);
        SnapshotBuilder.Build(Cat(), facts, j, SpoilerMode.Places, firstRun: true);
        w.States["seta"] = UniqueState.Imprisoned;
        var (snap, done) = SnapshotBuilder.Build(Cat(), facts, j, SpoilerMode.Places, firstRun: false);
        Assert.Empty(done);
        Assert.Equal(QuestStatus.Available, snap.States["Bounties:seta"].Status);
        Assert.Equal(QuestStatus.Unavailable, snap.States["Storylines:moll"].Status);
    }

    [Fact]
    public void AMapWhosePlacesAreAllFoundIsDoneWithoutAMessage()
    {
        // The game already says "Discovered <place>" and "N location(s) added to the map": a map is no task of the player's, so no "Quest done".
        var cat = new Catalog([new QuestEntry { Id = "Exploration:dyers", Group = QuestGroup.Exploration, Title = "Dyers Guild Map", Subject = "dyers",
            Revealed = ["paint shop", "south hub"] }], new Dictionary<string, string>(), 0, 0);
        var w = new FakeWorld(); var j = new Journal();
        var facts = new WorldFacts(w, new Dictionary<string, Vector3>(), new Dictionary<CharacterId, string>(), [], new Dictionary<string, Vector3>(),
            null, 10);
        SnapshotBuilder.Build(cat, facts, j, SpoilerMode.Everything, firstRun: true);
        w.Found.Add("paint shop"); w.Found.Add("south hub");
        var (snap, done) = SnapshotBuilder.Build(cat, facts, j, SpoilerMode.Everything, firstRun: false);
        Assert.Equal(QuestStatus.Done, snap.States["Exploration:dyers"].Status);
        Assert.Empty(done);
    }

    [Fact]
    public void InboxAppliesToTheJournal()
    {
        var j = new Journal();
        Inbox.Track("Bounties:seta", true); Inbox.Heard("moll", "Hello."); Inbox.Met("moll"); Inbox.Track("x", false);
        Inbox.Drain(j);
        Assert.Contains("Bounties:seta", j.Tracked);
        Assert.Contains("moll", j.Met);
        Assert.Equal(["Hello."], j.Heard["moll"]);
    }

    [Fact]
    public void ALegacyManualMarkDoesNotOverrideTheGame()
    {
        var w = new FakeWorld(); var j = new Journal();
        var facts = new WorldFacts(w, new Dictionary<string, Vector3>(), new Dictionary<CharacterId, string>(), [],
            new Dictionary<string, Vector3>(), null, 10);
        SnapshotBuilder.Build(Cat(), facts, j, SpoilerMode.Everything, firstRun: true);
        j.Marked.Add("Storylines:moll");
        var (snap, done) = SnapshotBuilder.Build(Cat(), facts, j, SpoilerMode.Everything, firstRun: false);
        Assert.NotEqual(QuestStatus.Done, snap.States["Storylines:moll"].Status);
        Assert.Empty(done);
        Assert.Empty(snap.Marked);
        w.States["seta"] = UniqueState.Dead; w.ByYou.Add("seta");
        (_, done) = SnapshotBuilder.Build(Cat(), facts, j, SpoilerMode.Everything, firstRun: false);
        Assert.Equal(["Storylines:moll"], done.Select(e => e.Id));
    }

    [Fact]
    public void ATrackedRandomBountyGoneBeforeItsNoteIsDropped()
    {
        var w = new FakeWorld(); var j = new Journal();
        j.Tracked.Add(SnapshotBuilder.LiveBountyId("boss", "Dust Boss"));
        var facts = new WorldFacts(w, new Dictionary<string, Vector3>(), new Dictionary<CharacterId, string>(), [], new Dictionary<string, Vector3>(),
            null, 10);
        SnapshotBuilder.Build(Cat(), facts, j, SpoilerMode.Places, firstRun: false);
        Assert.Empty(j.Tracked);
    }

    [Fact]
    public void RandomBountiesAreListedWhileNearAndKeptWhileTracked()
    {
        var w = new FakeWorld(); var j = new Journal();
        var id = new CharacterId(4, 2);
        var near = new WorldFacts(w, new Dictionary<string, Vector3>(), new Dictionary<CharacterId, string>(),
            [new LiveBounty(id, "boss", "Dust Boss", 2000, "United Cities", new(100, 0, 100))], new Dictionary<string, Vector3>(), null, 10);
        var (snap, _) = SnapshotBuilder.Build(Cat(), near, j, SpoilerMode.Places, firstRun: true, session: 3);
        string key = SnapshotBuilder.LiveBountyId("boss", "Dust Boss");
        var live = Assert.Single(snap.Live);
        Assert.Equal(key, live.Id);
        Assert.True(snap.IsShown(live, SpoilerMode.Places));
        Assert.Equal(new Vector3(100, 0, 100), snap.States[key].LivePosition);
        Assert.Equal(3, snap.Session);

        var gone = near with { Bounties = [] };
        Assert.Empty(SnapshotBuilder.Build(Cat(), gone, j, SpoilerMode.Places, firstRun: false).Snapshot.Live);    // out of sight, not tracked: gone

        SnapshotBuilder.Build(Cat(), near, j, SpoilerMode.Places, firstRun: false);
        j.Tracked.Add(key);
        SnapshotBuilder.Build(Cat(), near, j, SpoilerMode.Places, firstRun: false);                                  // tracked: its note is kept
        (snap, _) = SnapshotBuilder.Build(Cat(), gone, j, SpoilerMode.Places, firstRun: false);
        Assert.Equal(key, Assert.Single(snap.Live).Id);
        Assert.Equal(new Vector3(100, 0, 100), snap.States[key].LastSeen);
        Assert.Equal(new Vector3(100, 0, 100), snap.PositionOf(snap.Live[0]));

        var collected = near with { Bounties = [new LiveBounty(id, "boss", "Dust Boss", 0, "", new(100, 0, 100), Collected: true)] };
        var (after, done) = SnapshotBuilder.Build(Cat(), collected, j, SpoilerMode.Places, firstRun: false);
        Assert.Equal(QuestStatus.Done, after.States[key].Status);
        Assert.Equal([key], done.Select(e => e.Id));
        var (later, repeated) = SnapshotBuilder.Build(Cat(), gone, j, SpoilerMode.Places, firstRun: false);
        Assert.Contains(key, later.Started);
        Assert.Equal(QuestStatus.Done, later.States[key].Status);
        Assert.Empty(repeated);
    }

    [Fact]
    public void ANameMadeAtSpawnShowsOnceKnown()
    {
        var cat = new Catalog([
            new QuestEntry { Id = "Recruits:r", Group = QuestGroup.Recruits, Title = "/UCNAME/", Subject = "r", NameAtSpawn = true },
            new QuestEntry { Id = "Recruits:k", Group = QuestGroup.Recruits, Title = "Kang", Subject = "k" },
        ], new Dictionary<string, string>(), 1, 0);
        var w = new FakeWorld(); var j = new Journal();
        var facts = new WorldFacts(w, new Dictionary<string, Vector3>(), new Dictionary<CharacterId, string>(), [],
            new Dictionary<string, Vector3>(), null, 10);
        var (snap, _) = SnapshotBuilder.Build(cat, facts, j, SpoilerMode.Everything, firstRun: true);
        Assert.Equal("/UCNAME/", snap.TitleOf(cat.ById["Recruits:r"]));
        j.Names["r"] = "Ruka"; j.Names["k"] = "Somebody else";
        w.States["r"] = UniqueState.Dead;
        (snap, _) = SnapshotBuilder.Build(cat, facts, j, SpoilerMode.Everything, firstRun: false);
        Assert.Equal("Ruka", snap.TitleOf(cat.ById["Recruits:r"]));
        Assert.Equal("Kang", snap.TitleOf(cat.ById["Recruits:k"]));        // a name from the data stays
        Assert.Equal("Ruka is dead", snap.States["Recruits:r"].Reason);
    }

    [Fact]
    public void RealTurnInPointsComeBeforeEditorRecords()
    {
        var cat = new Catalog([
            new QuestEntry { Id = "Bounties:seta", Group = QuestGroup.Bounties, Title = "Seta", Subject = "seta",
                TurnIns = ["TurnIns:town:near", "TurnIns:town:far"] },
            new QuestEntry { Id = "TurnIns:town:near", Group = QuestGroup.TurnIns, Title = "_Custodian", HomeTowns = ["near"], Where = "Resort", Internal = true },
            new QuestEntry { Id = "TurnIns:town:far", Group = QuestGroup.TurnIns, Title = "Police Chief", HomeTowns = ["far"], Where = "Stack" },
        ], new Dictionary<string, string>(), 0, 1);
        var snap = new QuestSnapshot(new Dictionary<string, EntryState>(), new HashSet<string>(), new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<CharacterId, LoadedNpc>(), new Dictionary<CharacterId, LiveBounty>(),
            new Dictionary<string, Vector3> { ["near"] = new(10, 0, 0), ["far"] = new(90000, 0, 0) }, null, 5);
        Assert.Equal(["TurnIns:town:far", "TurnIns:town:near"], snap.TurnInPointsFor(cat.ById["Bounties:seta"], cat, Vector3.Zero).Select(p => p.Id));
    }
}
