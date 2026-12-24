using System.Collections.Concurrent;
namespace QuestLog.Live;

/// <summary>The one way from the window thread or a dialogue patch to the tracker: queued, applied in the tracker's tick.</summary>
public static class Inbox
{
    static readonly ConcurrentQueue<Action<Journal>> queue = new();
    internal static void CreditBounty() => queue.Enqueue(j => Challenges.Credit(j, ChallengeGoal.Bounties));
    internal static void AcceptChallenge(string id) => queue.Enqueue(j => Challenges.Accept(j, id));
    internal static void Remember(string key, string line) => queue.Enqueue(j => DialogueNotes.Remember(j, key, line));
    internal static void Note(string key, string text, bool start = false, bool reward = false) =>
        queue.Enqueue(j => DialogueNotes.Record(j, key, text, start, reward));
    internal static void Dismiss(string key) => queue.Enqueue(j => j.Marked.Add(key));
    internal static void Learn(string id) => queue.Enqueue(j => j.Learned.Add(id));
    internal static void Pursue(string id) => queue.Enqueue(j => j.Pursued.Add(id));
    public static void Track(string entryId, bool on) => queue.Enqueue(j => Toggle(j.Tracked, entryId, on));
    public static void Heard(string giver, string text) => queue.Enqueue(j => j.AddHeard(giver, text));
    public static void Met(string recordId) => queue.Enqueue(j => j.Met.Add(recordId));
    /// <summary>The player got the reward of one of a quest giver's dialogues (its reward line was used in a conversation with them).</summary>
    public static void Rewarded(string giver, string dialogue) => queue.Enqueue(j => j.AddRewarded(giver, dialogue));
    public static void Drain(Journal j) { while (queue.TryDequeue(out var a)) a(j); }
    public static void Clear() { while (queue.TryDequeue(out _)) { } }

    static void Toggle(HashSet<string> set, string id, bool on)
    {
        if (on) set.Add(id);
        else set.Remove(id);
    }
}
