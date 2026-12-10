using QuestLog.Data;
namespace QuestLog.Live;

/// <summary>
/// How far the player got with one task. The order matters: a task said in several dialogues (often stages of one chain) takes the furthest
/// of them, and one still open beats one done (the task goes on there).
/// </summary>
public enum StepState { Unknown, Later, Closed, Done, Open }

/// <summary>
/// How far each task of an entry got, from the game's own state of its giver's dialogues (docs/steps.md). A Kenshi storyline is a chain of
/// dialogues: a line with an "unlocks" list opens the next dialogue and closes the one it is in, "lock this dialogue" closes it, a "locks" list
/// closes others (DialogueSystem.RunEffects), and each dialogue starts open or closed as the data says. The giver keeps every dialogue whose lock
/// the game ever changed (<c>CharacterCold.DialogueLocks</c>, saved with the game). But refusals, insults and the very line that hands a task out
/// close dialogues too, so a closed dialogue says it was done only when its data allows nothing else:
/// <list type="bullet">
/// <item>Done: one of its reward lines was used in a conversation with the player (seen by the mod: certain); or it is closed now, every line that
/// closes it is a reward line or comes after one, and no other dialogue closes it (<see cref="DialogueInfo.ClosesAfterReward"/>).</item>
/// <item>Closed: closed now any other way: done, refused or passed over; it can't come up any more. It does not finish a storyline.</item>
/// <item>Open: not locked now (it comes up when its lines' conditions hold).</item>
/// <item>Later: closed as the data starts it, never changed.</item>
/// <item>Unknown: the giver was never in the world since the mod was installed, and no reward was seen.</item>
/// </list>
/// Pure: tested offline.
/// </summary>
public static class Steps
{
    /// <param name="locks">The giver's dialogue locks as last seen (dialogue id -> locked); null when the giver was never seen.</param>
    /// <param name="rewarded">Dialogues whose reward line the player was seen to get from this giver.</param>
    public static StepState[] Of(QuestEntry e, Catalog cat, IReadOnlyDictionary<string, bool>? locks, IReadOnlySet<string> rewarded)
    {
        var states = new StepState[e.Tasks.Count];
        for (int i = 0; i < states.Length; i++)
            states[i] = e.Tasks[i].Dialogues.Select(d => Of(d, cat, locks, rewarded)).DefaultIfEmpty(StepState.Unknown).Max();
        return states;
    }

    static StepState Of(string dialogue, Catalog cat, IReadOnlyDictionary<string, bool>? locks, IReadOnlySet<string> rewarded)
    {
        if (rewarded.Contains(dialogue)) return StepState.Done;
        if (locks is null) return StepState.Unknown;
        var info = cat.Dialogues.GetValueOrDefault(dialogue);
        if (locks.TryGetValue(dialogue, out bool locked))
            return !locked ? StepState.Open : info is { ClosesAfterReward: true, ClosedByOthers: false } ? StepState.Done : StepState.Closed;
        if (info is null) return StepState.Unknown;
        return info.StartsLocked ? StepState.Later : StepState.Open;
    }

    /// <summary>A reward or an explicit unlock of a task that started locked. Default-open and refused dialogues do not qualify.</summary>
    internal static bool HasProgress(QuestEntry e, Catalog cat, IReadOnlyDictionary<string, bool>? locks, IReadOnlySet<string> rewarded) =>
        e.Tasks.SelectMany(task => task.Dialogues).Any(id => rewarded.Contains(id) ||
            (cat.Dialogues.GetValueOrDefault(id)?.StartsLocked == true &&
             locks is not null && locks.TryGetValue(id, out bool locked) && !locked));

    /// <summary>"2 of 3 done" for the list's Details column ("done" for a single step); "" when nothing is known.</summary>
    public static string Progress(IReadOnlyList<StepState> states)
    {
        if (states.Count == 0 || states.All(s => s == StepState.Unknown)) return "";
        int done = states.Count(s => s == StepState.Done);
        return states.Count == 1 ? (done == 1 ? "done" : "") : $"{done} of {states.Count} done";
    }

    /// <summary>Every step done (closed ones don't count: a refused task closes too): the storyline (or faction task) is over.</summary>
    public static bool AllDone(IReadOnlyList<StepState> states) => states.Count > 0 && states.All(s => s == StepState.Done);

    /// <summary>The word the description shows before a step.</summary>
    public static string Word(StepState s) => s switch
    {
        StepState.Done => "done", StepState.Closed => "closed", StepState.Open => "open", StepState.Later => "later", _ => "",
    };
}
