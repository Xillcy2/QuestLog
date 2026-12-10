using System.Numerics;
using System.Text;
namespace QuestLog.Live;

/// <summary>A tracked random bounty as last seen: what the tab and the map show while that character is out of the world.</summary>
public sealed record LiveBountyNote(string RecordId, string Name, long Amount, string Factions, Vector3 Position);

/// <summary>
/// What the mod remembers per save (docs/design.md §7): tracked entries, heard lines, people met, completions already announced, spawn names,
/// entries the player marked done, bounties seen collected, tracked random bounties, and how far each quest giver's dialogues got.
/// </summary>
public sealed class Journal
{
    /// <summary>
    /// The format's version. A journal in any other one (an older QuestLog's or a newer one's) is not read: the save's journal starts empty.
    /// </summary>
    public const int Version = 6, MaxHeard = 20;
    internal Dictionary<string, int> ChallengeProgress { get; } = new(StringComparer.Ordinal);
    internal HashSet<string> ChallengePaid { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Learned { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Pursued { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Tracked { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Met { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Announced { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<string>> Heard { get; } = new(StringComparer.Ordinal);
    /// <summary>
    /// Record id -> the name its spawn gave, for quest characters whose data name is only tokens (random per save, so kept per save).
    /// </summary>
    public Dictionary<string, string> Names { get; } = new(StringComparer.Ordinal);
    /// <summary>Entries the player marked done (most storylines have no data that says when they are finished).</summary>
    public HashSet<string> Marked { get; } = new(StringComparer.Ordinal);
    /// <summary>Bounty targets (record ids) whose every bounty was seen paid out.</summary>
    public HashSet<string> Collected { get; } = new(StringComparer.Ordinal);
    /// <summary>Tracked random bounties by entry id, as last seen.</summary>
    public Dictionary<string, LiveBountyNote> LiveBounties { get; } = new(StringComparer.Ordinal);
    /// <summary>
    /// Quest giver (record id) -> their dialogue locks as last seen in the world (dialogue id -> locked; only the dialogues the steps rules read).
    /// The game keeps them on the character; this copy is what the tab shows while the giver is out of the world.
    /// </summary>
    public Dictionary<string, Dictionary<string, bool>> Locks { get; } = new(StringComparer.Ordinal);
    /// <summary>Quest giver (record id) -> the dialogues whose reward line the player was seen to get from them.</summary>
    public Dictionary<string, HashSet<string>> Rewarded { get; } = new(StringComparer.Ordinal);
    /// <summary>
    /// Givers whose locks were read for the first time since the last snapshot (not saved): what they show as done was done before the mod could
    /// see it, so it is noted as announced without a message.
    /// </summary>
    public HashSet<string> FreshGivers { get; } = new(StringComparer.Ordinal);

    public void AddRewarded(string giver, string dialogue)
    {
        if (!Rewarded.TryGetValue(giver, out var set)) Rewarded[giver] = set = new(StringComparer.Ordinal);
        set.Add(dialogue);
    }

    public void AddHeard(string giver, string text)
    {
        if (text.Length == 0) return;
        if (!Heard.TryGetValue(giver, out var lines)) Heard[giver] = lines = [];
        if (lines.Contains(text)) return;
        lines.Add(text);
        if (lines.Count > MaxHeard) lines.RemoveAt(0);
    }

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(Version);
        foreach (var set in new[] { Tracked, Met, Announced }) WriteSet(w, set);
        w.Write(Heard.Count);
        foreach (var (giver, lines) in Heard.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            w.Write(giver);
            w.Write(lines.Count);
            foreach (var l in lines) w.Write(l);
        }
        w.Write(Names.Count);
        foreach (var (record, name) in Names.OrderBy(kv => kv.Key, StringComparer.Ordinal)) { w.Write(record); w.Write(name); }
        WriteSet(w, Marked);
        WriteSet(w, Collected);
        w.Write(LiveBounties.Count);
        foreach (var (id, n) in LiveBounties.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            w.Write(id); w.Write(n.RecordId); w.Write(n.Name); w.Write(n.Amount); w.Write(n.Factions);
            w.Write(n.Position.X); w.Write(n.Position.Y); w.Write(n.Position.Z);
        }
        w.Write(Locks.Count);
        foreach (var (giver, locks) in Locks.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            w.Write(giver);
            w.Write(locks.Count);
            foreach (var (dialogue, locked) in locks.OrderBy(kv => kv.Key, StringComparer.Ordinal)) { w.Write(dialogue); w.Write(locked); }
        }
        w.Write(Rewarded.Count);
        foreach (var (giver, set) in Rewarded.OrderBy(kv => kv.Key, StringComparer.Ordinal)) { w.Write(giver); WriteSet(w, set); }
        WriteSet(w, Pursued);
        WriteSet(w, Learned);
        w.Write(ChallengeProgress.Count);
        foreach (var (id, progress) in ChallengeProgress.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            w.Write(id);
            w.Write(progress);
        }
        WriteSet(w, ChallengePaid);
    }

    /// <summary>
    /// Reads a journal of this format; one of another <paramref name="version"/> reads as empty. Counts are not trusted for sizes: a damaged file
    /// ends in an <see cref="EndOfStreamException"/> (or a <see cref="FormatException"/>), never in a huge allocation.
    /// </summary>
    public static Journal Read(Stream stream, out int version)
    {
        var j = new Journal();
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        version = r.ReadInt32();
        if (version is not (4 or 5 or Version)) return j;
        foreach (var set in new[] { j.Tracked, j.Met, j.Announced }) ReadSet(r, set);
        int givers = r.ReadInt32();
        for (int i = 0; i < givers; i++)
        {
            string giver = r.ReadString();
            int n = r.ReadInt32();
            var lines = new List<string>();
            for (int k = 0; k < n; k++) lines.Add(r.ReadString());
            j.Heard[giver] = lines;
        }
        int names = r.ReadInt32();
        for (int i = 0; i < names; i++) { string record = r.ReadString(); j.Names[record] = r.ReadString(); }
        ReadSet(r, j.Marked);
        ReadSet(r, j.Collected);
        int live = r.ReadInt32();
        for (int i = 0; i < live; i++)
        {
            string id = r.ReadString();
            j.LiveBounties[id] = new(r.ReadString(), r.ReadString(), r.ReadInt64(), r.ReadString(),
                new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
        }
        int lockGivers = r.ReadInt32();
        for (int i = 0; i < lockGivers; i++)
        {
            string giver = r.ReadString();
            int n = r.ReadInt32();
            var locks = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int k = 0; k < n; k++) locks[r.ReadString()] = r.ReadBoolean();
            j.Locks[giver] = locks;
        }
        int count = r.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            string giver = r.ReadString();
            var set = new HashSet<string>(StringComparer.Ordinal);
            ReadSet(r, set);
            j.Rewarded[giver] = set;
        }
        if (version >= 5)
        {
            ReadSet(r, j.Pursued);
            ReadSet(r, j.Learned);
        }
        if (version == Version)
        {
            int challenges = r.ReadInt32();
            if (challenges < 0 || challenges > 1000) throw new FormatException("challenge count");
            for (int i = 0; i < challenges; i++)
            {
                string id = r.ReadString();
                int progress = r.ReadInt32();
                if (Challenges.Find(id) is { } challenge)
                    j.ChallengeProgress[id] = Math.Clamp(progress, 0, challenge.Target);
            }
            ReadSet(r, j.ChallengePaid);
        }
        return j;
    }

    static void WriteSet(BinaryWriter w, HashSet<string> set)
    {
        w.Write(set.Count);
        foreach (var s in set.Order(StringComparer.Ordinal)) w.Write(s);
    }

    static void ReadSet(BinaryReader r, HashSet<string> set)
    {
        int n = r.ReadInt32();
        for (int i = 0; i < n; i++) set.Add(r.ReadString());
    }
}
