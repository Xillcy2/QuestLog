using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
using QuestLog.Ui;

namespace QuestLog.Tests;

public class QuestActivityTests
{
    static readonly HashSet<string> None = [];
    static readonly QuestEntry Bounty = new()
    {
        Id = "bounty", Title = "Synthetic bounty", Group = QuestGroup.Bounties, TurnIns = ["town"],
    };
    static readonly QuestEntry Lead = new()
    {
        Id = "lead", Title = "Synthetic story", Group = QuestGroup.Storylines,
        Tasks = [new("Deliver the letter", "") { Dialogues = ["first", "next"] }],
    };
    static readonly QuestEntry Town = new()
    {
        Id = "town", Title = "Synthetic town", Group = QuestGroup.TurnIns, HomeTowns = ["town"], BountyDesk = true, Members = ["desk"],
    };
    static readonly QuestEntry Desk = new()
    {
        Id = "desk", Title = "Synthetic desk", Group = QuestGroup.TurnIns, Listed = false, BountyDesk = true, FactionId = "Guild",
    };
    static readonly Catalog Cat = new([Bounty, Lead, Town, Desk], new Dictionary<string, string>(), 1, 1, dialogues:
        new Dictionary<string, DialogueInfo> { ["first"] = new(false, None), ["next"] = new(true, None) });
    static readonly Vector3 TownPosition = new(150, 0, 250);

    static QuestSnapshot Snapshot(bool carrying = false, bool deskHostile = false, bool townShown = true,
        bool bountyShown = true, bool started = false, string payer = "Guild", QuestStatus storyStatus = QuestStatus.Available, IReadOnlySet<string>? tracked = null, int session = 0)
    {
        var states = Cat.Entries.ToDictionary(e => e.Id, e => new EntryState(e == Desk && deskHostile ? QuestStatus.Unavailable :
            e == Lead ? storyStatus : QuestStatus.Available, "", (e != Town || townShown) && (e != Bounty || bountyShown), null));
        return new QuestSnapshot(states, tracked ?? None, new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<CharacterId, LoadedNpc>(),
            new Dictionary<CharacterId, LiveBounty>(), new Dictionary<string, Vector3> { [Town.Id] = TownPosition }, Vector3.Zero, 1, session: session)
        {
            Carried = carrying ? new Dictionary<string, CarriedBounty> { [Bounty.Id] = new(Vector3.Zero, true,
                new Dictionary<string, long> { [payer] = 1201 }) } : new Dictionary<string, CarriedBounty>(),
            Started = started ? new HashSet<string> { Lead.Id } : None,
        };
    }

    [Fact]
    public void JournalMessagesUseTransitionsAndRespectDiscovery()
    {
        string[] Changes(QuestSnapshot before, QuestSnapshot after, params QuestEntry[] completed) =>
            [.. JournalMessages.Changes(Cat, before, after, completed, new Options())];
        var blank = Snapshot();
        var started = Snapshot(started: true);
        var tracked = Snapshot(started: true, tracked: new HashSet<string> { Lead.Id });
        Assert.Equal(["Quest added: Synthetic story"], Changes(blank, started));
        Assert.Equal(["Quest tracked: Synthetic story"], Changes(started, tracked));
        Assert.Empty(Changes(tracked, tracked));
        Assert.Empty(Changes(QuestSnapshot.Empty, tracked));
        Assert.Empty(Changes(tracked, Snapshot(carrying: true, session: 4)));
        Assert.Empty(Changes(blank, Snapshot(carrying: true, bountyShown: false), Bounty));
        Assert.Equal(["Quest completed: Synthetic story"], Changes(tracked,
            Snapshot(started: true, storyStatus: QuestStatus.Done), Lead));
    }

    [Fact]
    public void OnlyCarryingWithAKnownPayingDeskIsReady()
    {
        var held = Snapshot(carrying: true);
        var ready = QuestActivity.Of(Cat, held, Bounty, held.Mode, None, None);
        Assert.Equal(Activity.TurnIn, ready.State);
        Assert.Same(Town, ready.Destination);
        Assert.Equal(600L, ready.Payout);
        Assert.Equal(TownPosition, MapPins.Focus(Cat, held, Bounty, held.Mode, None, None));
        Assert.Equal(Activity.Lead, QuestActivity.Of(Cat, Snapshot(), Bounty, held.Mode, None, None).State);
        foreach (var missing in new[] { Snapshot(true, deskHostile: true), Snapshot(true, townShown: false), Snapshot(true, payer: "Other guild") })
            Assert.Equal(Activity.InProgress, QuestActivity.Of(Cat, missing, Bounty, missing.Mode, None, None).State);

        var hidden = Snapshot(carrying: true, bountyShown: false);
        Assert.Null(MapPins.Focus(Cat, hidden, Bounty, hidden.Mode, None, None));
        Assert.DoesNotContain(MapPins.Pins(Cat, hidden, None, Bounty.Id, hidden.Mode), p => p.EntryId == Town.Id);
    }

    [Fact]
    public void DefaultOpenAndRefusalDoNotStartAQuest()
    {
        Assert.True(HeardLines.StartsLead(Lead, "first"));
        Assert.False(HeardLines.StartsLead(Lead, "greeting"));
        Assert.False(Steps.HasProgress(Lead, Cat, new Dictionary<string, bool> { ["first"] = false }, None));
        Assert.False(Steps.HasProgress(Lead, Cat, new Dictionary<string, bool> { ["first"] = true }, None));
        Assert.True(Steps.HasProgress(Lead, Cat, new Dictionary<string, bool> { ["next"] = false }, None));
        Assert.True(Steps.HasProgress(Lead, Cat, null, new HashSet<string> { "first" }));
    }

    [Fact]
    public void JournalShowsWorkInOrderAndDiscoverKeepsLeads()
    {
        var ui = new UiState();
        var snap = Snapshot(carrying: true, started: true);
        var bindings = new UiBindings();
        TabView.Fill(bindings, Cat, "", snap, ui, new Options());
        Assert.Equal([Bounty.Id, Lead.Id], bindings.Lists["QuestEntries"].Select(r => r.Id));
        Assert.Contains("Ready to turn in", bindings.Text["QuestObjective"]);
        Assert.Contains(Town.Title, bindings.Text["QuestObjective"]);

        ui.Switch(JournalPage.Discover);
        ui.Category = QuestGroup.Storylines;
        ui.FullIndex = true;
        TabView.Fill(bindings, Cat, "", Snapshot(), ui, new Options());
        Assert.Contains(bindings.Lists["QuestEntries"], row => row.Id == Lead.Id);
        ui.Switch(JournalPage.Completed);
        TabView.Fill(bindings, Cat, "", Snapshot(started: true, storyStatus: QuestStatus.Unavailable), ui, new Options());
        Assert.Equal(Lead.Id, Assert.Single(bindings.Lists["QuestEntries"]).Id);
        Assert.Contains("Closed", bindings.Text["QuestObjective"]);
    }
}
