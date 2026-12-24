using System.Numerics;
using Meitou.Modding;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using QuestLog.Data;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
namespace QuestLog.Live;

/// <summary>
/// Reads the world every ~5 game seconds in its own serial step and publishes one snapshot (docs/design.md §5). Only reads: not hashed, no dice.
/// Holds the journal and saves it in the mod's sidecar file. Runs only while the game runs (no tick runs while paused).
/// </summary>
public sealed class Tracker : ICombatHitObserver, IModSaveData, IStateHashed
{
    /// <summary>5 game seconds at 30 ticks a second (<c>World.Every</c> scales it with the game speed, so it stays 5 real seconds).</summary>
    const int PeriodTicks = 150;
    /// <summary>
    /// A quest person this close to one of the player's characters counts as met: 300 units, about 30 m (an NPC greets another at 26 m).
    /// </summary>
    internal const float SeenRange = 300;
    /// <summary>
    /// A random bounty is listed when it is this close to one of the player's characters (about 2 km, as NEAR ME), or while tracked.
    /// </summary>
    const float LiveBountyRange = 20000;
    /// <summary>A tracked person this close to one of the player's characters gets a "nearby" message (about 250 m); again only after they were
    /// farther than <see cref="AlertReset"/> (about 400 m), so walking along the edge does not repeat it.</summary>
    internal const float AlertRange = 2500, AlertReset = 4000;
    public static volatile QuestSnapshot Published = QuestSnapshot.Empty;
    static int sessions;

    readonly PopulationData data;
    readonly IWorldStates? states;
    readonly int session;
    Journal journal = new();
    bool firstRun = true;
    bool[]? explored;
    /// <summary>The tracker's own short memory for the alerts (not saved: a load starts it again): tracked entries said to be nearby, and dead.</summary>
    readonly LivingJobs livingJobs = new();
    readonly Alerts alerts = new();

    public Tracker(SystemBuildContext b)
    {
        data = b.Data;
        states = b.Find<PopulationSystem>()?.States;
        session = Interlocked.Increment(ref sessions);
        Published = QuestSnapshot.Empty;
        Inbox.Clear();
    }

    public void Hash(ref StateHasher hasher)
    {
        if (journal.ChallengeProgress.Count == 0) return;
        hasher.Add(journal.ChallengeProgress.Count);
        foreach (var challenge in Challenges.All)
        {
            if (!journal.ChallengeProgress.TryGetValue(challenge.Id, out int progress)) continue;
            hasher.Add((int)challenge.Goal);
            hasher.Add(progress);
            hasher.Add(journal.ChallengePaid.Contains(challenge.Id));
        }
    }

    public void Write(Stream stream) => journal.Write(stream);
    public void Read(Stream stream)
    {
        try
        {
            journal = Journal.Read(stream, out int version);
            if (version is not (4 or 5 or Journal.Version))
                QuestLogMod.Context?.Log($"the save's quest journal is in another format (version {version}, this QuestLog reads {Journal.Version}): "
                    + "starting empty");
        }
        catch (Exception e) when (e is IOException or FormatException or ArgumentException)
        {
            journal = new();
            QuestLogMod.Context?.LogError($"saved quest journal unreadable, starting empty: {e.Message}");
        }
    }

    /// <summary>
    /// The first snapshot comes on the first tick the catalog is ready (the tab fills at once), then one every period.
    /// </summary>
    public void SlowWorld(World world)
    {
        // Commands and qualifying game events drain in order. Already explored places establish the baseline.
        bool observingTowns = Challenges.Active(journal, ChallengeGoal.Settlements);
        bool observingRuins = Challenges.Active(journal, ChallengeGoal.Ruins);
        Inbox.Drain(journal);
        WatchTravel(world, observingTowns, observingRuins);
        Challenges.Pay(journal, world);
        if (CatalogStore.Current is not { } cat || !firstRun && world.Tick % world.Every(PeriodTicks) != 0) return;
        var purchased = PlaceLink.Purchased(cat.BySubject.Keys);
        foreach (var subject in purchased)
            foreach (var entry in cat.BySubject[subject])
                if (entry.Group == QuestGroup.Bounties) journal.Pursued.Add(entry.Id);
        var facts = Read(world, cat);
        var options = Options.Current;
        var (snapshot, done) = SnapshotBuilder.Build(cat, facts, journal, options.Spoilers, firstRun, session);
        livingJobs.Refresh(world);
        snapshot.Tasks = QuestFeed.For(world);
        snapshot.Tasks["Dialogue"] = DialogueNotes.Rows(journal);
        snapshot.Tasks["Meitou"] = Contracts(world.ActiveContracts(i =>
            (uint)i < (uint)data.Factions.Count ? data.Factions[i].Name : "Unknown faction"));
        if (options.DoneMessages)
            foreach (string message in JournalMessages.Changes(cat, Published, snapshot, done, options)) world.Post(message);
        // Checked with the alerts off too, so turning them on later says nothing about what happened meanwhile.
        var messages = alerts.Check(cat, snapshot, facts.Near, facts.DeadIds, firstRun);
        if (options.NearbyAlerts) foreach (string message in messages) world.Post(message);
        firstRun = false;
        Published = snapshot;
    }

    internal static (string, string, string, string)[] Contracts(IEnumerable<FactionInfoLine> lines)
    {
        var rows = new List<(string, string, string, string)>();
        string title = "", faction = "";
        var details = new List<string>();
        void Finish()
        {
            if (title.Length == 0) return;
            rows.Add(($"{title}/{faction}/{rows.Count}", title, faction, string.Join("\n", details)));
            title = "";
            details.Clear();
        }
        foreach (var line in lines)
        {
            if (line.Kind is FactionInfoKind.Rule or FactionInfoKind.Spacer) { Finish(); continue; }
            if (title.Length == 0) { title = line.Label; faction = line.Value; }
            else details.Add(line.Label + " " + (line.Hours > 0 ? $"{line.Hours:0.#} h" : line.Value));
        }
        Finish();
        return rows.ToArray();
    }

    public void HitResolved(World world, in CombatHit hit)
    {
        if (journal.ChallengeProgress.Count == 0 || !hit.VictimWasAlive || !hit.Intended) return;
        var characters = world.Characters;
        if (!characters.TryResolveNext(hit.Attacker, out int attacker) || !characters.TryResolveNext(hit.Victim, out int victim)
            || characters.Cold(attacker) is not { IsPlayer: true }
            || characters.Cold(victim) is not { IsPlayer: false, Medical.Dead: true, Fighter: { } fighter }) return;
        Challenges.Credit(journal, fighter.IsAnimal ? ChallengeGoal.Hunt : ChallengeGoal.Combat);
    }

    void WatchTravel(World world, bool observingTowns, bool observingRuins)
    {
        bool active = Challenges.Active(journal, ChallengeGoal.Settlements) || Challenges.Active(journal, ChallengeGoal.Ruins);
        if (!active || !world.Player.Exists || world.Player.InCreation)
        {
            explored = null;
            return;
        }
        var flags = world.Player.Towns;
        bool canCredit = explored is not null;
        if (explored is null || explored.Length != data.Sites.Count)
        {
            explored = new bool[data.Sites.Count];
            canCredit = false;
        }
        foreach (var site in data.Sites)
        {
            if (site.Index >= flags.Length || (flags[site.Index] & TownKnowledge.Explored) == 0 || explored[site.Index]) continue;
            explored[site.Index] = true;
            if (!canCredit) continue;
            if (observingTowns && site.Town.Type is (TownType.Town or TownType.Village)) Challenges.Credit(journal, ChallengeGoal.Settlements);
            if (observingRuins && site.Town.Type == TownType.Ruins) Challenges.Credit(journal, ChallengeGoal.Ruins);
        }
    }

    WorldFacts Read(World world, Catalog cat)
    {
        var chars = world.Characters;
        var hot = chars.Previous;
        var positions = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        var loaded = new Dictionary<CharacterId, string>();
        var dead = new HashSet<CharacterId>();
        var bounties = new List<LiveBounty>();
        var players = new List<Vector3>();
        var playerRecords = new HashSet<string>(StringComparer.Ordinal);
        var loadedAt = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        var carried = new Dictionary<string, CarriedBounty>(StringComparer.Ordinal);
        for (int slot = 0; slot < chars.HighWater; slot++)
        {
            if (!hot[slot].Alive || chars.Cold(slot) is not { } cold) continue;    // Alive: the slot is in use (a body too)
            if (cold.IsPlayer)
            {
                players.Add(hot[slot].Position);
                playerRecords.Add(cold.RecordId);
                if (!cold.Carrying.IsNone && chars.TryResolveNext(cold.Carrying, out int target)
                    && chars.Cold(target) is { IsPlayer: false, Bounties: { } bounty } captive)
                {
                    var unpaidByFaction = bounty.Entries.Where(e => e.Amount > 0 && !e.Claimed && (uint)e.Faction < (uint)data.Factions.Count)
                        .GroupBy(e => data.Factions[e.Faction].Id, StringComparer.Ordinal)
                        .ToDictionary(g => g.Key, g => (long)g.Max(e => e.Amount), StringComparer.Ordinal);
                    if (unpaidByFaction.Count > 0)
                    {
                        var capture = new CarriedBounty(hot[slot].Position, captive.Medical?.Dead ?? false, unpaidByFaction);
                        var entries = cat.BySubject.GetValueOrDefault(captive.RecordId);
                        if (entries is null || !entries.Any(e => e.Group == QuestGroup.Bounties))
                            carried[SnapshotBuilder.LiveBountyId(captive.RecordId, captive.Name)] = capture;
                        else
                            foreach (var entry in entries.Where(e => e.Group == QuestGroup.Bounties))
                                carried[entry.Id] = capture;
                    }
                }
                continue;
            }
            var id = chars.IdOf(slot);
            bool isDead = cold.Medical?.Dead ?? false;
            if (cat.IsQuestCharacter(cold.RecordId))
            {
                loaded[id] = cold.RecordId; positions[cold.RecordId] = hot[slot].Position; loadedAt[cold.RecordId] = hot[slot].Position;
                if (isDead) dead.Add(id);
                CopyLocks(cat, cold);
                if (cold.Name.Length > 0 && cat.BySubject.TryGetValue(cold.RecordId, out var entries) && entries.Any(e => e.NameAtSpawn))
                    journal.Names[cold.RecordId] = cold.Name;
            }
            if (cold.Bounties is not { } ledger || !ledger.Entries.Any(e => e.Amount > 0)) continue;
            if (cat.BySubject.GetValueOrDefault(cold.RecordId, []).Any(e => e.Group == QuestGroup.Bounties))
            {
                // A desk pays and claims only its own booking faction's entry (ArrestSystem.PayBounty): one claimed entry means it was collected.
                if (ledger.Entries.Any(e => e.Amount > 0 && e.Claimed)) journal.Collected.Add(cold.RecordId);
                continue;
            }
            if (cold.Name.Length == 0) continue;       // no name, no id to find it by again (SnapshotBuilder.LiveBountyId)
            bool collected = ledger.Entries.Where(e => e.Amount > 0).All(e => e.Claimed);
            long unpaid = ledger.Entries.Where(e => !e.Claimed).Sum(e => (long)e.Amount);
            string postedBy = string.Join(", ", ledger.Entries.Where(e => !e.Claimed && e.Amount > 0).Select(e => e.FactionName).Distinct());
            bounties.Add(new(id, cold.RecordId, cold.Name, unpaid, postedBy, hot[slot].Position, isDead, collected));
        }
        bounties.RemoveAll(b =>
        {
            string id = SnapshotBuilder.LiveBountyId(b.RecordId, b.Name);
            return !carried.ContainsKey(id) && !journal.Tracked.Contains(id) && !(b.Collected && journal.LiveBounties.ContainsKey(id))
                && !players.Any(p => Vector3.DistanceSquared(p, b.Position) <= LiveBountyRange * LiveBountyRange);
        });
        foreach (var (_, record) in loaded)
            if (players.Any(p => Vector3.DistanceSquared(p, positions[record]) <= SeenRange * SeenRange)) journal.Met.Add(record);
        var storedPositions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var platoon in world.Platoons.All)
            if (platoon.Stored is { } stored)
                foreach (var m in stored.Members)
                    if (cat.IsQuestCharacter(m.Cold.RecordId))
                    {
                        if (positions.TryAdd(m.Cold.RecordId, m.Position)) storedPositions.Add(m.Cold.RecordId);
                        CopyLocks(cat, m.Cold);
                    }

        var discovered = new HashSet<string>(StringComparer.Ordinal);
        var towns = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        var known = world.Player.Towns;
        for (int i = 0; i < data.Sites.Count; i++)
        {
            // Record is the placement's own TOWN (a world state's variant goes in Replacement), normally a root of the catalog's folding already;
            // a placed town some other town lists as its variant also counts for the towns it folds into.
            string placed = data.Sites[i].Record.Id;
            bool found = i < known.Length && (known[i] & TownKnowledge.Discovered) != 0;
            foreach (string town in cat.BaseTowns(placed).Prepend(placed))
            {
                towns.TryAdd(town, data.Sites[i].Position);
                if (found) discovered.Add(town);
            }
        }
        Vector3? centre = players.Count == 0 ? null : players.Aggregate(Vector3.Zero, (a, b) => a + b) / players.Count;
        var view = new LiveView(world, data, states, playerRecords, discovered, journal.Collected);
        // For the alerts: how far each loaded quest person and random bounty is from the nearest player character, and who of them is dead.
        float Nearest(Vector3 at) => players.Count == 0 ? float.MaxValue : players.Min(p => QuestSnapshot.Flat(p, at));
        var near = loadedAt.ToDictionary(kv => kv.Key, kv => Nearest(kv.Value), StringComparer.Ordinal);
        foreach (var b in bounties) near[SnapshotBuilder.LiveBountyId(b.RecordId, b.Name)] = Nearest(b.Position);
        var deadIds = loaded.Where(kv => dead.Contains(kv.Key)).Select(kv => kv.Value)
            .Concat(bounties.Where(b => b.Dead).Select(b => SnapshotBuilder.LiveBountyId(b.RecordId, b.Name))).ToHashSet(StringComparer.Ordinal);
        return new(view, positions, loaded, bounties, towns, centre, world.Tick, discovered, dead)
        {
            Near = near, DeadIds = deadIds, Carried = carried, StoredPositions = storedPositions,
            HiddenPlaces = PlaceLink.Hidden(cat.BySubject.Keys.Concat(cat.WantedBy.Keys).Concat(bounties.Select(b => b.RecordId))
                .Concat(journal.LiveBounties.Values.Select(n => n.RecordId)).Distinct(StringComparer.Ordinal)),
        };
    }

    /// <summary>
    /// A quest giver's dialogue locks into the journal (only the dialogues the steps rules read). No locks at all is known too: every dialogue as the
    /// data starts it.
    /// </summary>
    void CopyLocks(Catalog cat, CharacterCold cold)
    {
        if (!cat.GiverDialogues.TryGetValue(cold.RecordId, out var dialogues)) return;
        var copy = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (cold.DialogueLocks is { Count: > 0 } locks)
            foreach (string d in dialogues)
                if (locks.TryGetValue(d, out bool locked)) copy[d] = locked;
        if (!journal.Locks.ContainsKey(cold.RecordId)) journal.FreshGivers.Add(cold.RecordId);
        journal.Locks[cold.RecordId] = copy;
    }

    sealed class LiveView(World world, PopulationData data, IWorldStates? states, HashSet<string> playerRecords, HashSet<string> discovered,
        HashSet<string> collected) : IWorldView
    {
        public UniqueState StateOf(string recordId) => world.Uniques.StateOf(recordId);
        public bool IsTrue(string id) => states?.IsTrue(id) ?? false;
        public bool InPlayerFaction(string recordId) => playerRecords.Contains(recordId);
        public bool Discovered(string town) => discovered.Contains(town);
        public bool BountyCollected(string recordId) => collected.Contains(recordId);
        public bool ByPlayer(string recordId) => world.Uniques.Find(recordId)?.Player ?? false;
        /// <summary>A state the game cannot read (no WORLD_EVENT_STATE, or no live world states) never holds, so its answer here is never asked for.</summary>
        public bool PlayerInvolved(string id) => (states as WorldStates)?.Find(id) is not { } s || Involvement.Of(s, ByPlayer);
        public bool Hostile(string? factionId)
        {
            if (factionId is null || world.Player.Faction < 0) return false;
            int f = data.Relations.IndexOf(factionId);
            return f >= 0 && data.Relations.Get(world.Player.Faction, f) <= Meitou.Data.Gameplay.FactionRelations.HostileThreshold;
        }
    }
}
