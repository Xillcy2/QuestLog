using System.Text.RegularExpressions;
namespace QuestLog.Data;

public enum PlaceKind { Town, Roams, Faction, Campaign }

/// <summary>A place a squad spawns: a town (by base town id), a biome it roams, a faction list or a campaign.</summary>
public sealed record Place(PlaceKind Kind, string Id, string Name);

/// <summary>Who answers with which dialogue, which squads each character is in, and where those squads live (analyze.py owners/places).</summary>
public sealed class Ownership
{
    /// <summary>Dialogue id -> the characters who answer with it (their own dialogue, a dialogue package, or a squad's).</summary>
    public Dictionary<string, HashSet<string>> DialogueSpeakers { get; } = new(StringComparer.Ordinal);
    /// <summary>Character id -> squad template ids.</summary>
    public Dictionary<string, HashSet<string>> SquadsOf { get; } = new(StringComparer.Ordinal);
    /// <summary>Squad template id -> the places it spawns.</summary>
    public Dictionary<string, HashSet<Place>> PlacesBySquad { get; } = new(StringComparer.Ordinal);
    /// <summary>Town id -> the placed towns it can stand for (see <see cref="BaseTowns"/>).</summary>
    readonly Dictionary<string, List<string>> basesOf = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> townNames = new(StringComparer.Ordinal);

    public static Ownership Build(QData d)
    {
        var o = new Ownership();
        var closure = PackageClosure(d);
        foreach (var s in d.OfType("SQUAD_TEMPLATE"))
        {
            var leaders = s.Ref("leader").Select(e => e.Target).ToList();
            var members = s.Ref("squad").Concat(s.Ref("squad2")).Select(e => e.Target).ToList();
            foreach (var c in leaders.Concat(members)) GetOrAdd(o.SquadsOf, c).Add(s.Id);
            foreach (var e in s.Ref("dialog leader"))
                foreach (var dialogue in closure.GetValueOrDefault(e.Target, []))
                    GetOrAdd(o.DialogueSpeakers, dialogue).UnionWith(leaders);
            foreach (var e in s.Ref("dialog squad"))
                foreach (var dialogue in closure.GetValueOrDefault(e.Target, []))
                    GetOrAdd(o.DialogueSpeakers, dialogue).UnionWith(members.Concat(leaders));
        }
        foreach (var c in d.OfType("CHARACTER"))
        {
            foreach (var e in c.Ref("dialogue package"))
                foreach (var dialogue in closure.GetValueOrDefault(e.Target, []))
                    GetOrAdd(o.DialogueSpeakers, dialogue).Add(c.Id);
            foreach (var e in c.Ref("dialogue")) GetOrAdd(o.DialogueSpeakers, e.Target).Add(c.Id);
        }
        o.BuildPlaces(d);
        return o;
    }

    static HashSet<string> GetOrAdd(Dictionary<string, HashSet<string>> map, string key)
    {
        if (!map.TryGetValue(key, out var s)) map[key] = s = new(StringComparer.Ordinal);
        return s;
    }

    HashSet<Place> PlacesOfSquad(string squad)
    {
        if (!PlacesBySquad.TryGetValue(squad, out var s)) PlacesBySquad[squad] = s = [];
        return s;
    }

    /// <summary>Each package's dialogues, its parents' included; packages named "Unfinished" are skipped.</summary>
    static Dictionary<string, List<string>> PackageClosure(QData d)
    {
        var packages = d.OfType("DIALOGUE_PACKAGE");
        var parents = packages.ToDictionary(p => p.Id, p => p.Ref("inheritsFrom").Select(e => e.Target).ToList(), StringComparer.Ordinal);
        var dialogs = packages.ToDictionary(p => p.Id, p => p.Ref("dialogs").Select(e => e.Target).ToList(), StringComparer.Ordinal);
        var full = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var p in parents.Keys)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var stack = new Stack<string>();
            var acc = new List<string>();
            stack.Push(p);
            while (stack.Count > 0)
            {
                string q = stack.Pop();
                if (!seen.Add(q)) continue;
                if (d.Find(q) is { } r && r.Name.Contains("Unfinished", StringComparison.Ordinal)) continue;
                acc.AddRange(dialogs.GetValueOrDefault(q, []));
                foreach (var parent in parents.GetValueOrDefault(q, [])) stack.Push(parent);
            }
            full[p] = acc;
        }
        return full;
    }

    void BuildPlaces(QData d)
    {
        FoldTowns(d);
        foreach (var t in d.OfType("TOWN"))
        {
            var places = BaseTowns(t.Id).Select(b => new Place(PlaceKind.Town, b, d.NameOf(b))).ToList();
            foreach (var list in TownSquadLists)
                foreach (var e in t.Ref(list))
                    foreach (var place in places) PlacesOfSquad(e.Target).Add(place);
        }
        foreach (var kind in new[] { "BIOMES", "BIOME_GROUP" })
            foreach (var b in d.OfType(kind))
                foreach (var e in b.Ref("homeless spawns")) PlacesOfSquad(e.Target).Add(new(PlaceKind.Roams, b.Id, b.Name));
        foreach (var f in d.OfType("FACTION"))
            foreach (var list in FactionSquadLists)
                foreach (var e in f.Ref(list)) PlacesOfSquad(e.Target).Add(new(PlaceKind.Faction, f.Id, f.Name));
        foreach (var c in d.OfType("FACTION_CAMPAIGN"))
            foreach (var e in c.Ref("squads to use")) PlacesOfSquad(e.Target).Add(new(PlaceKind.Campaign, c.Id, c.Name));
    }

    static readonly string[] TownSquadLists = ["residents", "bar squads", "roaming squads", "default resident"];
    static readonly string[] FactionSquadLists = ["squads", "residents", "bar squads", "roaming squads", "default resident"];

    /// <summary>
    /// Which placed towns each TOWN record can stand for. A town lists its variants in "override town" (Bast: "Bast (override) HN takeover", ...),
    /// and the overhauls make those lists a web: variants list each other in loops, a generic variant ("Fishing Village (override)") is listed by
    /// several real towns, and some "(override)" records are listed by no town at all (switched on from outside the records, or left by a mod) yet
    /// list others themselves. So every town nobody lists starts a walk down the lists, and stands for its anchor: a real town for itself; a stray
    /// "(override)" record for the real town(s) its name names ("The Hub (override) shek" -> "The Hub"), else itself. Each town reached stands for
    /// the anchors of every walk that reaches it, stray ones dropped when a real one also reaches it; a loop no walk reaches stays itself. Sorted
    /// real towns first, then by id.
    /// (The Python scan followed one lister back, which ends at another variant inside a loop.)
    /// </summary>
    void FoldTowns(QData d)
    {
        var towns = d.OfType("TOWN");
        foreach (var t in towns) townNames[t.Id] = t.Name;
        var byId = towns.ToDictionary(t => t.Id, StringComparer.Ordinal);
        var listed = towns.SelectMany(t => t.Ref("override town").Select(e => e.Target)).Where(byId.ContainsKey).ToHashSet(StringComparer.Ordinal);
        var realByName = towns.Where(t => !IsVariantName(t.Name)).GroupBy(t => t.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(t => t.Id).ToList(), StringComparer.OrdinalIgnoreCase);
        List<string> Anchors(QRecord t) =>
            !IsVariantName(t.Name) ? [t.Id] : realByName.TryGetValue(VariantMark.Split(t.Name)[0].Trim(), out var named) ? named : [t.Id];

        foreach (var root in towns.Where(t => !listed.Contains(t.Id)))
        {
            var anchors = Anchors(root);
            var seen = new HashSet<string>(StringComparer.Ordinal) { root.Id };
            var stack = new Stack<string>([root.Id]);
            while (stack.Count > 0)
            {
                string id = stack.Pop();
                if (!basesOf.TryGetValue(id, out var bases)) basesOf[id] = bases = [];
                foreach (var a in anchors) if (!bases.Contains(a)) bases.Add(a);
                foreach (var e in byId[id].Ref("override town"))
                    if (byId.ContainsKey(e.Target) && seen.Add(e.Target)) stack.Push(e.Target);
            }
        }
        // A loop no walk reaches: by its name, else itself (BaseTowns' default).
        foreach (var t in towns.Where(t => !basesOf.ContainsKey(t.Id) && IsVariantName(t.Name)))
        {
            var named = Anchors(t);
            if (named.Count != 1 || named[0] != t.Id) basesOf[t.Id] = [.. named];
        }
        bool Variant(string town) => IsVariantName(townNames.GetValueOrDefault(town, ""));
        foreach (var bases in basesOf.Values)
        {
            if (bases.Any(b => !Variant(b))) bases.RemoveAll(Variant);
            bases.Sort(TownOrder);
        }
    }

    static readonly Regex VariantMark = new(@"[(\[]\s*override", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static bool IsVariantName(string name) => VariantMark.IsMatch(name);

    /// <summary>
    /// A town's name for the player: a variant record's name without its "(override) ..." part ("Hamlet (override) half rebuilt" -> "Hamlet").
    /// </summary>
    public static string PlaceName(string townName) =>
        IsVariantName(townName) && VariantMark.Split(townName)[0].Trim() is { Length: > 0 } real ? real : townName;

    /// <summary>Real towns before "(override)" records, then by id: the first is the town's name in the log.</summary>
    int TownOrder(string a, string b)
    {
        int byName = IsVariantName(townNames.GetValueOrDefault(a, "")).CompareTo(IsVariantName(townNames.GetValueOrDefault(b, "")));
        return byName != 0 ? byName : string.CompareOrdinal(a, b);
    }

    /// <summary>The placed towns a TOWN record stands for (itself when it is one, or when no placed town reaches it).</summary>
    public IReadOnlyList<string> BaseTowns(string townId) => basesOf.TryGetValue(townId, out var b) ? b : [townId];

    /// <summary>Every place a character's squads spawn.</summary>
    public IReadOnlyList<Place> PlacesOf(string character) =>
        SquadsOf.GetValueOrDefault(character, []).SelectMany(s => PlacesBySquad.GetValueOrDefault(s, [])).Distinct().ToList();

    /// <summary>
    /// A character's faction as the game spawns them (MeitouClient PopulationSystem.BuildOne: the squad template's faction, else the town's): the
    /// faction of a squad it is in (one it leads first, then by squad id), else its home town's, else its own record's. Most town people have no
    /// faction on their record (349 of 458 turn-in people on the owner's load order), and without this a bounty desk matches no faction's bounties.
    /// </summary>
    public string? FactionOf(QData d, string character) => FactionOf(d, d.Find(character), character);

    /// <summary><see cref="FactionOf(QData, string)"/> for a record in hand (it need not be in <paramref name="d"/>).</summary>
    public string? FactionOf(QData d, QRecord? record, string character)
    {
        var squad = SquadsOf.GetValueOrDefault(character, []).Order(StringComparer.Ordinal).Select(d.Find).OfType<QRecord>()
            .OrderBy(s => s.Ref("leader").Any(e => e.Target == character) ? 0 : 1)
            .Select(s => s.Ref("faction").FirstOrDefault()?.Target).FirstOrDefault(f => f is not null);
        if (squad is not null) return squad;
        return HomeTowns(character).Select(d.Find).OfType<QRecord>().Select(t => t.Ref("faction").FirstOrDefault()?.Target)
            .FirstOrDefault(f => f is not null) ?? record?.Ref("faction").FirstOrDefault()?.Target;
    }

    /// <summary>The base towns among <see cref="PlacesOf"/>.</summary>
    public IReadOnlyList<string> HomeTowns(string character)
    {
        var towns = PlacesOf(character).Where(p => p.Kind == PlaceKind.Town).Select(p => p.Id).Distinct(StringComparer.Ordinal).ToList();
        towns.Sort(TownOrder);
        return towns;
    }
}
