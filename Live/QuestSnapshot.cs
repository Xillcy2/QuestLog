using System.Numerics;
using Meitou.Simulation;
using QuestLog.Data;
using Meitou.Simulation.Factions;
namespace QuestLog.Live;

/// <param name="LastSeen">Where a tracked random bounty was last seen (its character is out of the world now).</param>
public sealed record EntryState(QuestStatus Status, string Reason, bool Shown, Vector3? LivePosition, Vector3? LastSeen = null);
public sealed record LoadedNpc(CharacterId Id, string RecordId, QuestGroup Group, bool Dead = false);
/// <summary>A person some storyline wants carried in: alive, dead or imprisoned, and where they were seen (loaded or in a stored squad).</summary>
public sealed record WantedPerson(UniqueState State, Vector3? At);

/// <summary>
/// A character in the world with a bounty the catalog does not list (a random bounty): the unpaid amount, who posted it, where it is, and
/// whether every bounty on it was paid out already (<paramref name="Collected"/>).
/// </summary>
public sealed record LiveBounty(CharacterId Id, string RecordId, string Name, long Amount, string Factions, Vector3 Position = default,
    bool Dead = false, bool Collected = false);

/// <summary>What the tracker read from the world this period (or fakes in tests).</summary>
public sealed record WorldFacts(IWorldView View, IReadOnlyDictionary<string, Vector3> Positions, IReadOnlyDictionary<CharacterId, string> Loaded,
    IReadOnlyList<LiveBounty> Bounties, IReadOnlyDictionary<string, Vector3> TownPositions, Vector3? PlayerCentre, long Tick,
    IReadOnlySet<string>? Discovered = null, IReadOnlySet<CharacterId>? Dead = null)
{
    /// <summary>
    /// How far each loaded quest person (by record id) and random bounty (by entry id) is from the nearest player character, in world units.
    /// </summary>
    public IReadOnlyDictionary<string, float> Near { get; init; } = new Dictionary<string, float>();
    /// <summary>The loaded quest people (record ids) and random bounties (entry ids) that are dead.</summary>
    public IReadOnlySet<string> DeadIds { get; init; } = new HashSet<string>();
    internal IReadOnlySet<string> StoredPositions { get; init; } = new HashSet<string>();
    /// <summary>The people whose places must not be shown (<see cref="PlaceLink"/>), by record id.</summary>
    public IReadOnlySet<string> HiddenPlaces { get; init; } = new HashSet<string>();
    internal IReadOnlyDictionary<string, CarriedBounty> Carried { get; init; } = new Dictionary<string, CarriedBounty>();
}

/// <summary>One immutable picture for the display parts (docs/design.md §5). Replaced as a whole, never changed.</summary>
public sealed class QuestSnapshot
{
    public static readonly QuestSnapshot Empty = new(new Dictionary<string, EntryState>(), new HashSet<string>(),
        new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<CharacterId, LoadedNpc>(), new Dictionary<CharacterId, LiveBounty>(),
        new Dictionary<string, Vector3>(), null, -1);

    static readonly IReadOnlyDictionary<string, StepState[]> NoSteps = new Dictionary<string, StepState[]>();
    static readonly IReadOnlyDictionary<string, WantedPerson> NoWanted = new Dictionary<string, WantedPerson>();

    public QuestSnapshot(IReadOnlyDictionary<string, EntryState> states, IReadOnlySet<string> tracked,
        IReadOnlyDictionary<string, IReadOnlyList<string>> heard, IReadOnlyDictionary<CharacterId, LoadedNpc> loaded,
        IReadOnlyDictionary<CharacterId, LiveBounty> bounties, IReadOnlyDictionary<string, Vector3> towns,
        Vector3? playerCentre, long tick, IReadOnlyDictionary<string, string>? names = null, IReadOnlySet<string>? met = null,
        IReadOnlySet<string>? discovered = null, IReadOnlySet<string>? marked = null, SpoilerMode mode = SpoilerMode.Places,
        IReadOnlyList<QuestEntry>? live = null, int session = 0, IReadOnlyDictionary<string, StepState[]>? steps = null,
        IReadOnlyDictionary<string, WantedPerson>? wanted = null)
    {
        Steps = steps ?? NoSteps;
        Wanted = wanted ?? NoWanted;
        States = states; Tracked = tracked; Heard = heard; Loaded = loaded; Bounties = bounties; TownPositions = towns;
        PlayerCentre = playerCentre; Tick = tick;
        Names = names ?? new Dictionary<string, string>();
        Met = met ?? new HashSet<string>();
        Discovered = discovered ?? new HashSet<string>();
        Marked = marked ?? new HashSet<string>();
        Mode = mode;
        Live = live ?? [];
        liveById = Live.ToDictionary(e => e.Id, StringComparer.Ordinal);
        Session = session;
    }

    readonly Dictionary<string, QuestEntry> liveById;

    public IReadOnlyDictionary<string, EntryState> States { get; }
    public IReadOnlySet<string> Tracked { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Heard { get; }
    public IReadOnlyDictionary<CharacterId, LoadedNpc> Loaded { get; }
    /// <summary>Random bounties in the world, by character (the carrying line).</summary>
    public IReadOnlyDictionary<CharacterId, LiveBounty> Bounties { get; }
    public IReadOnlyDictionary<string, Vector3> TownPositions { get; }
    public Vector3? PlayerCentre { get; }
    public long Tick { get; }
    public bool IsEmpty => Tick < 0;
    /// <summary>Spawn names of quest characters whose data name is only tokens (<see cref="QuestEntry.NameAtSpawn"/>).</summary>
    public IReadOnlyDictionary<string, string> Names { get; }
    /// <summary>
    /// Record ids of the people met, and the discovered towns: the spoiler rules again when the setting changes before the next snapshot.
    /// </summary>
    public IReadOnlySet<string> Met { get; }
    public IReadOnlySet<string> Discovered { get; }
    /// <summary>Entries the player marked done.</summary>
    public IReadOnlySet<string> Marked { get; }
    /// <summary>The spoiler setting <see cref="EntryState.Shown"/> was worked out with.</summary>
    public SpoilerMode Mode { get; }
    /// <summary>Random bounties as entries: those near the squad and those tracked.</summary>
    public IReadOnlyList<QuestEntry> Live { get; }
    /// <summary>Which world this snapshot came from: a new number for each world built (a new game or a load).</summary>
    public int Session { get; }
    /// <summary>Entry id -> how far each of its tasks got (<see cref="Live.Steps"/>), for entries whose giver's state is known.</summary>
    public IReadOnlyDictionary<string, StepState[]> Steps { get; }
    /// <summary>Record id -> the state of each person a storyline wants carried in.</summary>
    public IReadOnlyDictionary<string, WantedPerson> Wanted { get; }

    /// <summary>
    /// The people whose places must not be shown (<see cref="PlaceLink"/>), by record id. The snapshot holds no position of theirs; their home towns
    /// are in the catalog, so whatever shows a place asks <see cref="HidesPlace"/> first.
    /// </summary>
    public IReadOnlySet<string> HiddenPlaces { get; init; } = new HashSet<string>();
    internal IReadOnlyDictionary<string, CarriedBounty> Carried { get; init; } = new Dictionary<string, CarriedBounty>();

    /// <summary>Whether the entry is about someone whose place must not be shown, whatever group it is in.</summary>
    public bool HidesPlace(QuestEntry e) => HiddenPlaces.Contains(e.Subject);

    internal IReadOnlyDictionary<string, int> ChallengeProgress { get; init; } = new Dictionary<string, int>();
    internal IReadOnlySet<string> ChallengePaid { get; init; } = new HashSet<string>();
    internal System.Collections.Concurrent.ConcurrentDictionary<string, (string Id, string Title, string Objective, string Details)[]>? Tasks { get; set; }
    internal IReadOnlySet<string> Learned { get; init; } = new HashSet<string>();
    internal IReadOnlySet<string> Pursued { get; init; } = new HashSet<string>();
    internal IReadOnlySet<string> Started { get; init; } = new HashSet<string>();

    /// <summary>A turn-in point's people (its members' entries) without those whose place is hidden: a point's town is where its people are.</summary>
    public IEnumerable<QuestEntry> MembersOf(QuestEntry point, Catalog cat) =>
        point.Members.Select(id => cat.ById.GetValueOrDefault(id)).OfType<QuestEntry>().Where(m => !HidesPlace(m));

    /// <summary>A turn-in point's names for one line (<see cref="QuestEntry.PeopleNames"/>) without anyone hidden; "" when nobody is left.</summary>
    public string PeopleNamesOf(QuestEntry point, Catalog cat) =>
        HiddenPlaces.Count == 0 || !point.Members.Any(id => cat.ById.TryGetValue(id, out var m) && HidesPlace(m)) ? point.PeopleNames
            : RecordNames.Listing(MembersOf(point, cat).OrderBy(m => m.BountyDesk ? 0 : 1).Select(m => m.Title), CatalogBuilder.TurnInNamesMax);

    /// <summary>The entry's step states, or null when nothing is known about them.</summary>
    public StepState[]? StepsOf(QuestEntry e) => Steps.GetValueOrDefault(e.Id);

    /// <summary>A catalog entry or a random bounty by id.</summary>
    public QuestEntry? Find(Catalog cat, string id) => cat.ById.GetValueOrDefault(id) ?? liveById.GetValueOrDefault(id);

    /// <summary>The entries the tab lists: the catalog's listed ones and the random bounties.</summary>
    public IEnumerable<QuestEntry> Listed(Catalog cat) => Live.Count == 0 ? cat.Listed : cat.Listed.Concat(Live);

    /// <summary>The title to show: the name the spawn gave when the data has only tokens and it is known, else the catalog's.</summary>
    public string TitleOf(QuestEntry e) => e.NameAtSpawn && Names.TryGetValue(e.Subject, out var n) && n.Length > 0 ? n : e.Title;

    /// <summary>
    /// Whether the entry shows under <paramref name="mode"/>: the snapshot's answer, or the rules again when the setting has changed since.
    /// </summary>
    public bool IsShown(QuestEntry e, SpoilerMode mode)
    {
        if (!States.TryGetValue(e.Id, out var s)) return false;
        return mode == Mode ? s.Shown : Spoilers.Shown(e, mode, Discovered.Contains, Met);
    }

    /// <summary>
    /// The status to show with the player's marks (<paramref name="marked"/>, the snapshot's with the clicks it doesn't have yet): Done when marked;
    /// Available when unmarked since this snapshot (its own status comes with the next one); else the tracker's.
    /// </summary>
    public QuestStatus StatusOf(QuestEntry e, IReadOnlySet<string> marked)
    {
        if (marked.Contains(e.Id)) return QuestStatus.Done;
        if (!States.TryGetValue(e.Id, out var s)) return QuestStatus.Unknown;
        return Marked.Contains(e.Id) ? QuestStatus.Available : s.Status;
    }

    /// <summary>
    /// The entry's place (none while it is hidden, <see cref="HidesPlace"/>): current or last-seen position,
    /// then its first home town or the first place it reveals that may be shown.
    /// </summary>
    public Vector3? PositionOf(QuestEntry e) => PositionOf(e, Mode);

    public Vector3? PositionOf(QuestEntry e, SpoilerMode mode)
    {
        if (HidesPlace(e)) return null;
        States.TryGetValue(e.Id, out var s);
        if ((s?.LivePosition ?? s?.LastSeen) is { } observed) return observed;
        foreach (var t in e.HomeTowns) if (TownPositions.TryGetValue(t, out var p)) return p;
        foreach (var t in e.Revealed)
            if ((mode == SpoilerMode.Everything || Discovered.Contains(t)) && TownPositions.TryGetValue(t, out var p)) return p;
        return null;
    }

    /// <summary>A map's "Reveals ..." line: the places found by name, the others counted (all by name under Everything).</summary>
    public string RevealsText(QuestEntry e, Catalog cat, SpoilerMode mode)
    {
        if (mode == SpoilerMode.Everything || e.Revealed.Count == 0) return e.Gives;
        var known = e.Revealed.Where(Discovered.Contains).Select(t => cat.TownNames.GetValueOrDefault(t) ?? t).ToList();
        int hidden = e.Revealed.Count - known.Count;
        string unknown = hidden == 1 ? "1 place you haven't found" : $"{hidden} places you haven't found";
        return "Reveals "
            + (known.Count == 0 ? unknown : hidden == 0 ? RecordNames.Listing(known, 6) : $"{RecordNames.Listing(known, 6)} and {unknown}");
    }

    /// <summary>
    /// The turn-in points that pay a bounty, nearest to <paramref name="from"/> first (by place name without one), points made only of editor or
    /// test records ("_Custodian") after the real ones. A random bounty has no links from the data: the points with a bounty desk of a faction that
    /// posted it.
    /// </summary>
    public List<QuestEntry> TurnInPointsFor(QuestEntry e, Catalog cat, Vector3? from)
    {
        var points = e.TurnIns.Select(id => cat.ById.GetValueOrDefault(id)).OfType<QuestEntry>().ToList();
        if (e.Live && points.Count == 0 && e.PostedBy.Length > 0)
        {
            var posted = e.PostedBy.Split(", ", StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            points = cat.Listed.Where(p => p is { Group: QuestGroup.TurnIns, BountyDesk: true }
                && p.Members.Any(m => cat.ById.TryGetValue(m, out var person) && person.BountyDesk && posted.Contains(person.FactionName))).ToList();
        }
        if (from is not { } at) return [.. points.OrderBy(p => p.Internal).ThenBy(p => p.Where, StringComparer.CurrentCultureIgnoreCase)];
        return [.. points.OrderBy(p => p.Internal).ThenBy(p => PositionOf(p) is { } q ? Flat(q, at) : float.MaxValue)
            .ThenBy(p => p.Where, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The distance between two world points on the ground (X/Z), in world units.</summary>
    public static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    /// <summary>
    /// The discovered town nearest to a world point, by name, and how far it is (world units); null when no discovered town has a place.
    /// </summary>
    public (string Town, float Distance)? NearestKnownTown(Vector3 at, Catalog cat)
    {
        (string, float)? best = null;
        foreach (var town in Discovered)
            if (TownPositions.TryGetValue(town, out var p) && cat.TownNames.TryGetValue(town, out var name))
            {
                float d = Flat(at, p);
                if (best is null || d < best.Value.Item2) best = (name, d);
            }
        return best;
    }
}

public static class SnapshotBuilder
{
    static readonly QuestGroup[] Priority = [QuestGroup.Storylines, QuestGroup.Bounties, QuestGroup.TurnIns, QuestGroup.Recruits,
        QuestGroup.Factions];

    /// <summary>The id of a random bounty's entry: by record and name, so a tracked one is found again after a load (slots change).</summary>
    public static string LiveBountyId(string recordId, string name) => $"{LiveBountyPrefix}{recordId}:{name}";
    public const string LiveBountyPrefix = "Bounties:live:";

    /// <summary>
    /// States for every entry and random bounty, the loaded quest NPCs, and the entries that turned Done (announced once; quietly on a world's first
    /// run, and never for one the player marked). Also keeps the journal's notes of tracked random bounties (they are its last-seen copies).
    /// </summary>
    public static (QuestSnapshot Snapshot, List<QuestEntry> NewlyDone) Build(Catalog cat, WorldFacts f, Journal j, SpoilerMode mode, bool firstRun,
        int session = 0)
    {
        Func<string, bool> isDiscovered = f.Discovered is { } found ? found.Contains : f.View.Discovered;
        var discovered = f.Discovered
            ?? cat.Entries.SelectMany(e => e.HomeTowns.Concat(e.Revealed)).Where(f.View.Discovered).ToHashSet(StringComparer.Ordinal);
        var states = new Dictionary<string, EntryState>(StringComparer.Ordinal);
        var done = new List<QuestEntry>();
        var steps = new Dictionary<string, StepState[]>(StringComparer.Ordinal);
        var started = new HashSet<string>(StringComparer.Ordinal);
        IReadOnlySet<string> none = new HashSet<string>();
        foreach (var catalogEntry in cat.Entries)
        {
            var e = catalogEntry.NameAtSpawn && j.Names.TryGetValue(catalogEntry.Subject, out var name) && name.Length > 0
                ? catalogEntry with { Title = name } : catalogEntry;
            StepState[]? entrySteps = null;
            if (e.Tasks.Count > 0 && e.Subject.Length > 0 && (j.Locks.ContainsKey(e.Subject) || j.Rewarded.ContainsKey(e.Subject)))
            {
                entrySteps = Steps.Of(e, cat, j.Locks.GetValueOrDefault(e.Subject), j.Rewarded.GetValueOrDefault(e.Subject) ?? none);
                if (entrySteps.Any(x => x != StepState.Unknown)) steps[e.Id] = entrySteps;
                if (e.Group is QuestGroup.Storylines or QuestGroup.Factions &&
                    (entrySteps.Contains(StepState.Done) || Steps.HasProgress(e, cat, j.Locks.GetValueOrDefault(e.Subject),
                        j.Rewarded.GetValueOrDefault(e.Subject) ?? none)))
                    started.Add(e.Id);
            }
            if (e.Group == QuestGroup.Bounties && f.View.BountyCollected(e.Subject)) started.Add(e.Id);
            var s = Status.Of(e, f.View, entrySteps);
            Vector3? live = !f.HiddenPlaces.Contains(e.Subject) && f.Positions.TryGetValue(e.Subject, out var p) ? p : null;
            bool fromStorage = f.StoredPositions.Contains(e.Subject);
            states[e.Id] = new(s.Status, s.Reason, Spoilers.Shown(e, mode, isDiscovered, j.Met),
                fromStorage ? null : live, fromStorage ? live : null);
            // A marked entry uses up no message: unmarked and finished later, it is still announced. Done the first time its giver's state is read:
            // done before the mod could see it, noted quietly. One message per person (a giver can be a storyline and a faction task alike). A map is
            // never announced: it is no task, and the game says it already ("Discovered <place>", "N location(s) added to the map").
            if (s.Status == QuestStatus.Done && j.Announced.Add(e.Id) && !firstRun && e.Listed && e.Group != QuestGroup.Exploration
                && !j.FreshGivers.Contains(e.Subject) && (e.Subject.Length == 0 || done.All(x => x.Subject != e.Subject)))
                done.Add(e);
        }

        var liveEntries = new List<QuestEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in f.Bounties)
        {
            string id = LiveBountyId(b.RecordId, b.Name);
            if (f.HiddenPlaces.Contains(b.RecordId)) continue;           // listed only while near the squad, so the list would give them away
            bool tracked = j.Tracked.Contains(id);
            bool remembered = j.LiveBounties.TryGetValue(id, out var previous);
            if (!seen.Add(id) || b.Collected && !tracked && !remembered) continue;
            if (!b.Collected && j.Collected.Remove(id))
            {
                // The record and generated name can be reused by a different NPC.
                j.Announced.Remove(id);
                j.LiveBounties.Remove(id);
                previous = null;
                remembered = false;
            }
            if (b.Collected)
            {
                j.Collected.Add(id);
                started.Add(id);
            }
            var e = LiveEntry(id, b.RecordId, b.Name, b.Collected ? previous?.Amount ?? b.Amount : b.Amount,
                b.Collected ? previous?.Factions ?? b.Factions : b.Factions);
            liveEntries.Add(e);
            var s = j.Collected.Contains(id) ? new StatusInfo(QuestStatus.Done, "the bounty was collected")
                : b.Dead ? new StatusInfo(QuestStatus.Available, $"{b.Name} is dead: carry the body in for half the bounty")
                : new StatusInfo(QuestStatus.Available, "");
            states[id] = new(s.Status, s.Reason, Spoilers.Shown(e, mode, isDiscovered, j.Met), b.Position);
            if (tracked || b.Collected || f.Carried.ContainsKey(id))
                j.LiveBounties[id] = new(b.RecordId, b.Name, e.Bounty, e.PostedBy, b.Position);
            if (s.Status == QuestStatus.Done && (tracked || remembered) && j.Announced.Add(id) && !firstRun) done.Add(e);
        }
        foreach (var (id, note) in j.LiveBounties.ToList())
        {
            bool completed = j.Collected.Contains(id);
            if (!completed && !j.Tracked.Contains(id) && !f.Carried.ContainsKey(id))
            {
                // Keep the evidence long enough to recognize a payment even if it is observed after the captive leaves the squad.
                continue;
            }
            if (completed) started.Add(id);
            if (seen.Contains(id) || f.HiddenPlaces.Contains(note.RecordId)) continue;
            var e = LiveEntry(id, note.RecordId, note.Name, note.Amount, note.Factions);
            liveEntries.Add(e);
            var s = completed
                ? new StatusInfo(QuestStatus.Done, "the bounty was collected")
                : new StatusInfo(QuestStatus.Available, "out of sight: last seen where the map pin is");
            states[id] = new(s.Status, s.Reason, Spoilers.Shown(e, mode, isDiscovered, j.Met), null, note.Position);
        }
        // A random bounty tracked but gone before any note was kept (it left the world within the same period): nothing can show it again.
        j.Tracked.RemoveWhere(id => id.StartsWith(LiveBountyPrefix, StringComparison.Ordinal) && !seen.Contains(id)
            && !j.LiveBounties.ContainsKey(id));

        var loaded = new Dictionary<CharacterId, LoadedNpc>();
        foreach (var (id, record) in f.Loaded)
        {
            var groups = cat.BySubject.GetValueOrDefault(record, []).Select(e => e.Group)
                .Concat(cat.WantedBy.ContainsKey(record) ? [QuestGroup.Storylines] : []).ToHashSet();
            if (groups.Count == 0) continue;
            loaded[id] = new(id, record, Priority.FirstOrDefault(groups.Contains, QuestGroup.Exploration), f.Dead?.Contains(id) ?? false);
        }
        j.FreshGivers.Clear();
        var heard = j.Heard.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value.ToList(), StringComparer.Ordinal);
        var wanted = cat.WantedBy.Keys.ToDictionary(t => t,
            t => new WantedPerson(f.View.StateOf(t),
                !f.HiddenPlaces.Contains(t) && f.Positions.TryGetValue(t, out var at) ? at : null), StringComparer.Ordinal);
        var snapshot = new QuestSnapshot(states, new HashSet<string>(j.Tracked, StringComparer.Ordinal), heard, loaded,
            f.Bounties.Where(b => !b.Collected).ToDictionary(b => b.Id), f.TownPositions, f.PlayerCentre, f.Tick,
            new Dictionary<string, string>(j.Names, StringComparer.Ordinal), new HashSet<string>(j.Met, StringComparer.Ordinal), discovered,
            null, mode, liveEntries, session, steps, wanted)
            { HiddenPlaces = f.HiddenPlaces, Started = started, Carried = f.Carried, Pursued = new HashSet<string>(j.Pursued, StringComparer.Ordinal), Learned = new HashSet<string>(j.Learned, StringComparer.Ordinal), ChallengeProgress = new Dictionary<string, int>(j.ChallengeProgress), ChallengePaid = new HashSet<string>(j.ChallengePaid, StringComparer.Ordinal) };
        return (snapshot, done);
    }

    internal static QuestEntry LiveEntry(string id, string record, string name, long amount, string factions) => new()
    {
        Id = id, Group = QuestGroup.Bounties, Title = name, Subject = record, Live = true, Bounty = amount, PostedBy = factions,
        Wants = CatalogBuilder.BountyWants, Gives = $"{Money.Format(amount)} bounty ({Money.Format(amount / 2)} for the body)", Where = "",
    };
}
