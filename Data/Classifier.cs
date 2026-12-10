namespace QuestLog.Data;

/// <summary>What kind of task a dialogue is (the scan's categories: analyze.py classify, analyze2.py per character).</summary>
public enum Category
{
    BountyTurnIn, DeliverPerson, ReactsToCarriedPerson, DeliverItem, Recruit, FactionRank, GivesItem, GivesMoney, ErrandOrContract, WarOrPeace,
    WorldStateGated, PrisonerSlaveService, BodyguardContract, HireForMoney,
}

public sealed record Classified(IReadOnlySet<Category> Categories, IReadOnlyList<Facts> Facts)
{
    public IEnumerable<Req> Req => Facts.SelectMany(f => f.Req);
    public IEnumerable<Rew> Rew => Facts.SelectMany(f => f.Rew);
    public IEnumerable<Gate> Gates => Facts.SelectMany(f => f.Gates);
}

/// <summary>Walks a dialogue tree and names what kind of task it is (quest-scan/analyze.py classify, analyze2.py tweaks).</summary>
public static class Classifier
{
    static readonly HashSet<string> DeliverPersonRewards = ["give", "GIVE_MONEY", "relations", "AFFECT_RELATIONS", "INCREASE_FACTION_RANK",
        "unlock", "JOIN_SQUAD_WITH_EDIT", "JOIN_SQUAD_FAST", "PAY_BOUNTY", "END_WAR"];
    static readonly HashSet<string> DeliverItemRewards = ["give", "GIVE_MONEY", "relations", "AFFECT_RELATIONS", "unlock",
        "JOIN_SQUAD_WITH_EDIT", "JOIN_SQUAD_FAST", "INCREASE_FACTION_RANK"];
    static readonly HashSet<string> PrisonerServices = ["CHOOSE_SLAVES_SELLING", "CHOOSE_SLAVES_BUYING", "CHOOSE_PRISONER_BAIL",
        "PLAYER_SELL_PRISONERS"];

    /// <summary>The root and every node reachable through "lines", each once, depth first.</summary>
    public static IReadOnlyList<QRecord> Walk(QData d, QRecord root)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        var output = new List<QRecord>();
        stack.Push(root.Id);
        while (stack.Count > 0)
        {
            string id = stack.Pop();
            if (!seen.Add(id) || d.Find(id) is not { } r) continue;
            output.Add(r);
            foreach (var e in r.Ref("lines")) stack.Push(e.Target);
        }
        return output;
    }

    /// <summary>
    /// A dialogue the character can only say while imprisoned (its first line needs IS_IMPRISONED): the "recruit a prisoner" dialogues some mods
    /// give every civilian. Its trade lines are not a service the character offers (on the owner's load order 55 Holy Nation townsfolk read as
    /// prisoner buyers through one such dialogue), so it makes nobody a turn-in person.
    /// </summary>
    public static bool SpokenAsPrisoner(Classified c) =>
        c.Facts.Count > 0 && c.Facts[0].Req.Any(r => r is { Kind: ReqKind.Condition, What: "IS_IMPRISONED", Value: not 0 });

    /// <summary>The characters the nodes are limited to ("is character").</summary>
    public static HashSet<string> Restrict(IEnumerable<QRecord> nodes) =>
        nodes.SelectMany(n => n.Ref("is character")).Select(e => e.Target).ToHashSet(StringComparer.Ordinal);

    public static Classified Classify(QData d, IReadOnlyList<QRecord> nodes)
    {
        var facts = nodes.Select(n => LineFacts.Of(d, n)).ToList();
        var asks = facts.SelectMany(f => f.Req).Select(x => x.Key).ToHashSet();
        var gives = facts.SelectMany(f => f.Rew).Select(x => x.Key).ToHashSet();
        var categories = new HashSet<Category>();
        if ((asks.Contains("CARRYING_BOUNTY_ALIVE") || asks.Contains("CARRYING_BOUNTY_DEAD")) &&
            (gives.Contains("PAY_BOUNTY") || gives.Contains("ARREST_TARGETS_CARRIED_PERSON") || gives.Contains("ENSLAVE_TARGETS_CARRIED_PERSON")))
            categories.Add(Category.BountyTurnIn);
        if (asks.Contains("carry")) categories.Add(gives.Overlaps(DeliverPersonRewards) ? Category.DeliverPerson : Category.ReactsToCarriedPerson);
        if (asks.Contains("item") && gives.Overlaps(DeliverItemRewards)) categories.Add(Category.DeliverItem);
        if (gives.Contains("JOIN_SQUAD_WITH_EDIT") || gives.Contains("JOIN_SQUAD_FAST")) categories.Add(Category.Recruit);
        if (gives.Contains("INCREASE_FACTION_RANK") || asks.Contains("FACTION_RANK")) categories.Add(Category.FactionRank);
        if (gives.Contains("give")) categories.Add(Category.GivesItem);
        if (gives.Contains("GIVE_MONEY")) categories.Add(Category.GivesMoney);
        if (gives.Contains("delivery") || gives.Contains("contract")) categories.Add(Category.ErrandOrContract);
        if (gives.Contains("END_WAR") || gives.Contains("DECLARE_WAR")) categories.Add(Category.WarOrPeace);
        if (facts.Any(f => f.Gates.Count > 0)) categories.Add(Category.WorldStateGated);
        if (gives.Overlaps(PrisonerServices)) categories.Add(Category.PrisonerSlaveService);
        return new Classified(categories, facts);
    }

    /// <summary>The categories used per character (analyze2.py): bodyguard contracts named, paid recruits as hires, errands dropped.</summary>
    public static HashSet<Category> ForCharacter(QData d, IReadOnlyList<QRecord> nodes, Classified c)
    {
        var categories = new HashSet<Category>(c.Categories);
        categories.Remove(Category.ErrandOrContract);
        if (nodes.Any(n => n.Ref("AI contract").Any(e => d.NameOf(e.Target) == "Bodyguard"))) categories.Add(Category.BodyguardContract);
        if (categories.Contains(Category.Recruit) && c.Rew.Any(x => x is { Kind: RewKind.Action, What: "TAKE_MONEY" }))
        {
            categories.Remove(Category.Recruit);
            categories.Add(Category.HireForMoney);
        }
        return categories;
    }
}
