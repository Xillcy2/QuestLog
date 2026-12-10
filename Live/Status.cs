using Meitou.Simulation;
using QuestLog.Data;
using Meitou.Simulation.Factions;
namespace QuestLog.Live;

public enum QuestStatus { Available, Done, Unavailable, Unknown }
public sealed record StatusInfo(QuestStatus Status, string Reason);

/// <summary>What the status rules read from the world (the tracker's live view, or a fake in tests).</summary>
public interface IWorldView
{
    UniqueState StateOf(string recordId);
    bool IsTrue(string worldStateId);
    bool Hostile(string? factionId);
    bool InPlayerFaction(string recordId);
    bool Discovered(string townId);
    /// <summary>Every bounty on the character was paid out (seen on its bounty ledger while it was in the world; kept in the journal).</summary>
    bool BountyCollected(string recordId);
    /// <summary>
    /// The player killed, caught or holds the unique (the game's own flag on its unique entry, <c>UniqueEntry.Player</c>): what tells a fate the
    /// player brought about from one the world did.
    /// </summary>
    bool ByPlayer(string recordId);
    /// <summary>Whether the player had a hand in a world state that holds (<see cref="Involvement"/>).</summary>
    bool PlayerInvolved(string worldStateId);
}

/// <summary>
/// Status per group (docs/design.md §5). Done means the player finished it: what others did (a target someone else killed or carried off, a world
/// state a war turned) leaves an entry open or over, never Done, so no "Quest done" message says the player did it.
/// </summary>
public static class Status
{
    static readonly StatusInfo Open = new(QuestStatus.Available, "");

    static bool Gone(UniqueState s) => s is UniqueState.Dead or UniqueState.Imprisoned;
    static string StepsDone(IReadOnlyList<StepState> steps) => steps.Count == 1 ? "its task is done" : "every step is done";
    static string Word(UniqueState s) => s == UniqueState.Dead ? "dead" : "imprisoned";

    /// <param name="steps">How far its tasks got (<see cref="Steps"/>); null when unknown. Every step done ends a storyline or faction task.</param>
    public static StatusInfo Of(QuestEntry e, IWorldView w, IReadOnlyList<StepState>? steps = null)
    {
        bool allSteps = steps is not null && Steps.AllDone(steps);
        switch (e.Group)
        {
            case QuestGroup.Storylines:
            {
                if (allSteps) return new(QuestStatus.Done, StepsDone(steps!));
                var giver = w.StateOf(e.Subject);
                if (Gone(giver)) return new(QuestStatus.Unavailable, $"{e.Title} is {Word(giver)}");
                if (w.Hostile(e.FactionId)) return new(QuestStatus.Unavailable, $"{e.FactionName} is hostile");
                var moved = e.CompletingStates.Where(w.IsTrue).ToList();
                if (moved.Count > 0)
                    return moved.Any(w.PlayerInvolved) ? new(QuestStatus.Done, "the storyline moved on")
                        : new(QuestStatus.Unavailable, "the storyline moved on without you");
                if (e.Targets.Count > 0 && e.Targets.All(t => Gone(w.StateOf(t))))
                    return e.Targets.Any(w.ByPlayer) ? new(QuestStatus.Done, "every target is dead or imprisoned")
                        : new(QuestStatus.Unavailable, "every target is dead or captive, none by you");
                return Open;
            }
            case QuestGroup.Bounties:
            {
                // Only a collected bounty is done: the game pays and marks it claimed only when the player hands the target in (ArrestSystem.Claim,
                // PayBounty). A body still pays half at a bounty desk, so a death alone does not end a bounty. Imprisoned is not collected: the game
                // counts a unique as imprisoned as soon as anyone unfriendly carries them (PopulationSystem.RefreshUniques), a town's guards included.
                if (w.BountyCollected(e.Subject)) return new(QuestStatus.Done, "the bounty was collected");
                var s = w.StateOf(e.Subject);
                if (s == UniqueState.Imprisoned)
                    return new(QuestStatus.Available, w.ByPlayer(e.Subject) ? $"you caught {e.Title}: hand them in at a turn-in point for the bounty"
                        : $"{e.Title} was taken captive by someone else");
                return s == UniqueState.Dead ? new(QuestStatus.Available, $"{e.Title} is dead: carry the body in for half the bounty") : Open;
            }
            case QuestGroup.TurnIns:
            {
                IReadOnlyList<string> factions = e.FactionIds.Count > 0 ? e.FactionIds : e.FactionId is { } f ? [f] : [];
                if (factions.Count == 0 || !factions.All(w.Hostile)) return Open;
                return new(QuestStatus.Unavailable, factions.Count == 1 ? $"{e.FactionName} is hostile" : "every faction here is hostile");
            }
            case QuestGroup.Factions:
                if (allSteps) return new(QuestStatus.Done, StepsDone(steps!));
                return w.Hostile(e.FactionId) ? new(QuestStatus.Unavailable, $"{e.FactionName} is hostile") : Open;
            case QuestGroup.Recruits:
            {
                if (w.InPlayerFaction(e.Subject)) return new(QuestStatus.Done, "joined you");
                return w.StateOf(e.Subject) == UniqueState.Dead ? new(QuestStatus.Unavailable, $"{e.Title} is dead") : Open;
            }
            case QuestGroup.Exploration:
                return e.Revealed.Count > 0 && e.Revealed.All(w.Discovered) ? new(QuestStatus.Done, "every place found") : Open;
            default:
                return new(QuestStatus.Unknown, "");
        }
    }
}
