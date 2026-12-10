using System.Numerics;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
using QuestLog.Ui;
using Meitou.Simulation.Factions;
namespace QuestLog.Tests;

/// <summary>
/// A giver's story as Kenshi data makes one: the first task starts closed (a greeting opens it), it opens the second, the last. Each step closes
/// itself when it is used (a line with "unlocks" closes the dialogue it is in; the last one locks itself). The game keeps every lock it changed.
/// </summary>
public class StepsTests
{
    internal static Catalog Story() => new(
        [new QuestEntry { Id = "Storylines:moll", Group = QuestGroup.Storylines, Title = "Moll", Subject = "moll",
            Tasks = [new("Bring Seta (carried in)", "c.500") { Dialogues = ["d1"] }, new("Have Beak Thing Claw", "Note From Moll") { Dialogues = ["d2"] }] }],
        new Dictionary<string, string>(), 1, 0,
        dialogues: new Dictionary<string, DialogueInfo>
        {
            ["d1"] = new(StartsLocked: true, RewardLines: new HashSet<string> { "d1-pay" }, ClosesAfterReward: true),
            ["d2"] = new(StartsLocked: true, RewardLines: new HashSet<string> { "d2-give" }, ClosesAfterReward: true),
        },
        giverDialogues: new Dictionary<string, IReadOnlyList<string>> { ["moll"] = ["d1", "d2"] });

    static StepState[] Of(Dictionary<string, bool>? locks, params string[] rewarded)
    {
        var cat = Story();
        return Steps.Of(cat.ById["Storylines:moll"], cat, locks, rewarded.ToHashSet());
    }

    [Fact]
    public void NothingIsKnownBeforeTheGiverIsSeen() => Assert.Equal([StepState.Unknown, StepState.Unknown], Of(null));

    [Fact]
    public void FollowsTheChainAsTheGiverMovesOn()
    {
        Assert.Equal([StepState.Later, StepState.Later], Of([]));                                   // seen, nothing changed yet
        Assert.Equal([StepState.Open, StepState.Later], Of(new() { ["d0"] = true, ["d1"] = false })); // the greeting opened the first task
        Assert.Equal([StepState.Done, StepState.Open], Of(new() { ["d0"] = true, ["d1"] = true, ["d2"] = false }));
        // The last step closed itself, and its data closes it only after its reward: done.
        Assert.Equal([StepState.Done, StepState.Done], Of(new() { ["d0"] = true, ["d1"] = true, ["d2"] = true }));
        var cat = Story();                                                                           // a step that starts open
        var open = new Catalog(cat.Entries, cat.TownNames, 1, 0, dialogues: new Dictionary<string, DialogueInfo>
            { ["d1"] = new(false, new HashSet<string>(), ClosesAfterReward: true), ["d2"] = new(true, new HashSet<string>()) },
            giverDialogues: cat.GiverDialogues);
        Assert.Equal([StepState.Open, StepState.Later], Steps.Of(open.ById["Storylines:moll"], open, new Dictionary<string, bool>(), new HashSet<string>()));
        Assert.Equal([StepState.Done, StepState.Open], Steps.Of(open.ById["Storylines:moll"], open,
            new Dictionary<string, bool> { ["d1"] = true, ["d2"] = false }, new HashSet<string>()));
    }

    [Fact]
    public void ARewardSeenGivenIsDoneWhateverTheLocksSay()
    {
        Assert.Equal([StepState.Unknown, StepState.Done], Of(null, "d2"));
        Assert.Equal([StepState.Done, StepState.Later], Of([], "d1"));
    }

    [Fact]
    public void ATaskSaidInSeveralDialoguesTakesTheFurthest()
    {
        var cat = Story();
        var e = cat.ById["Storylines:moll"] with { Tasks = [new("Bring Seta", "c.500") { Dialogues = ["d2", "d1"] }] };
        Assert.Equal([StepState.Open], Steps.Of(e, cat, new Dictionary<string, bool> { ["d0"] = true, ["d1"] = false }, new HashSet<string>()));
    }

    [Fact]
    public void ProgressAndTheStorylinesStatus()
    {
        Assert.Equal("", Steps.Progress([StepState.Unknown, StepState.Unknown]));
        Assert.Equal("1 of 2 done", Steps.Progress([StepState.Done, StepState.Open]));
        Assert.Equal("done", Steps.Progress([StepState.Done]));
        var moll = Story().ById["Storylines:moll"];
        Assert.Equal(QuestStatus.Available, Status.Of(moll, new FakeWorld(), [StepState.Done, StepState.Open]).Status);
        var done = Status.Of(moll, new FakeWorld(), [StepState.Done, StepState.Done]);
        Assert.Equal(QuestStatus.Done, done.Status);
        Assert.Equal("every step is done", done.Reason);
        var w = new FakeWorld(); w.States["moll"] = UniqueState.Dead;                               // finished first: her death later does not undo it
        Assert.Equal(QuestStatus.Done, Status.Of(moll, w, [StepState.Done, StepState.Done]).Status);
    }

    [Fact]
    public void TheSnapshotReadsTheGiversLocksFromTheJournalAndAnnouncesTheEnd()
    {
        var cat = Story(); var j = new Journal(); var w = new FakeWorld();
        var facts = new WorldFacts(w, new Dictionary<string, Vector3>(), new Dictionary<CharacterId, string>(), [], new Dictionary<string, Vector3>(),
            null, 10);
        var (snap, _) = SnapshotBuilder.Build(cat, facts, j, SpoilerMode.Everything, firstRun: true);
        Assert.Empty(snap.Steps);                                                                    // never seen: nothing to say
        j.Locks["moll"] = new() { ["d0"] = true, ["d1"] = true, ["d2"] = false };
        (snap, var done) = SnapshotBuilder.Build(cat, facts, j, SpoilerMode.Everything, firstRun: false);
        Assert.Equal([StepState.Done, StepState.Open], snap.Steps["Storylines:moll"]);
        Assert.Empty(done);
        j.AddRewarded("moll", "d2");                                                                 // the reward line of the last step was said
        (snap, done) = SnapshotBuilder.Build(cat, facts, j, SpoilerMode.Everything, firstRun: false);
        Assert.Equal(QuestStatus.Done, snap.States["Storylines:moll"].Status);
        Assert.Equal(["Storylines:moll"], done.Select(e => e.Id));
    }

    [Fact]
    public void ARewardLineCountsOnlyForItsGiversDialogueAndAPlayerListening()
    {
        var cat = Story();
        Assert.True(RewardLines.Counts(cat, "moll", "d1", "d1-pay", listenerIsPlayer: true));
        Assert.False(RewardLines.Counts(cat, "moll", "d1", "d1-pay", listenerIsPlayer: false));     // a bubble to another NPC
        Assert.False(RewardLines.Counts(cat, "moll", "d1", "d2-give", listenerIsPlayer: true));     // not this dialogue's reward line
        Assert.False(RewardLines.Counts(cat, "someone", "d1", "d1-pay", listenerIsPlayer: true));   // not a giver who answers with it
    }

    [Fact]
    public void AStepClosedWithoutItsRewardIsClosedNotDone()   // a refusal, an insult or the line that hands the task out closes it too
    {
        var cat = Story();
        var refusable = new Catalog(cat.Entries, cat.TownNames, 1, 0, dialogues: new Dictionary<string, DialogueInfo>
        {
            ["d1"] = new(true, new HashSet<string> { "d1-pay" }, ClosesAfterReward: false),
            ["d2"] = new(true, new HashSet<string> { "d2-give" }, ClosesAfterReward: true, ClosedByOthers: true),
        }, giverDialogues: cat.GiverDialogues);
        var e = refusable.ById["Storylines:moll"];
        var states = Steps.Of(e, refusable, new Dictionary<string, bool> { ["d1"] = true, ["d2"] = true }, new HashSet<string>());
        Assert.Equal([StepState.Closed, StepState.Closed], states);
        Assert.False(Steps.AllDone(states));                                                          // no "Quest done" for a refused task
        Assert.Equal("0 of 2 done", Steps.Progress(states));
        Assert.Equal([StepState.Done, StepState.Closed], Steps.Of(e, refusable, new Dictionary<string, bool> { ["d1"] = true, ["d2"] = true },
            new HashSet<string> { "d1" }));                                                           // its reward was seen given: done
        Assert.Equal(StepState.Open, new[] { StepState.Done, StepState.Open }.Max());                 // a later stage still open wins
    }

    [Fact]
    public void WhatIsDoneTheFirstTimeAGiverIsSeenIsNotAnnounced()
    {
        var cat = Story(); var j = new Journal(); var w = new FakeWorld();
        var facts = new WorldFacts(w, new Dictionary<string, Vector3>(), new Dictionary<CharacterId, string>(), [], new Dictionary<string, Vector3>(),
            null, 10);
        SnapshotBuilder.Build(cat, facts, j, SpoilerMode.Everything, firstRun: true);
        j.Locks["moll"] = new() { ["d1"] = true, ["d2"] = true };                                     // finished before the mod saw her
        j.FreshGivers.Add("moll");
        var (snap, done) = SnapshotBuilder.Build(cat, facts, j, SpoilerMode.Everything, firstRun: false);
        Assert.Equal(QuestStatus.Done, snap.States["Storylines:moll"].Status);
        Assert.Empty(done);
        Assert.Empty(j.FreshGivers);
    }
}
