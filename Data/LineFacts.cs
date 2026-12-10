namespace QuestLog.Data;

/// <summary>What a requirement is: a person carried in, an item had, or a dialogue condition (its code name in <see cref="Req.What"/>).</summary>
public enum ReqKind { Carry, Item, Condition }

/// <summary>
/// What a reward is: a dialogue action (its code name in <see cref="Rew.What"/>), an item given, a relations change, an unlocked line, ...
/// </summary>
public enum RewKind { Action, Give, Relations, Unlock, Campaign, Delivery, Contract }

/// <summary>Something one dialogue line asks of the player.</summary>
public sealed record Req(ReqKind Kind, string What, int Value = 0)
{
    /// <summary>The key the Python scan used: a condition's code name, else the kind ("carry", "item").</summary>
    public string Key => Kind == ReqKind.Condition ? What : Kind.ToString().ToLowerInvariant();
}

/// <summary>Something one dialogue line gives or does.</summary>
public sealed record Rew(RewKind Kind, string What, int Value = 0)
{
    /// <summary>The key the Python scan used: an action's code name, else the kind ("give", "relations", "unlock", ...).</summary>
    public string Key => Kind == RewKind.Action ? What : Kind.ToString().ToLowerInvariant();
}

public sealed record Gate(string State, bool Value);
public sealed record Facts(IReadOnlyList<Req> Req, IReadOnlyList<Rew> Rew, IReadOnlyList<Gate> Gates, string Text);

/// <summary>What one dialogue node asks of the player and gives back (quest-scan/analyze.py line_facts).</summary>
public static class LineFacts
{
    /// <summary>Dialogue condition codes the catalog reads (DIALOG_ACTION "condition name"), by code.</summary>
    public static readonly IReadOnlyDictionary<int, string> Conditions = new Dictionary<int, string>
    {
        [1] = "RELATIONS", [2] = "PLAYERMONEY", [3] = "REPUTATION", [4] = "CARRYING_BOUNTY_ALIVE", [5] = "CARRYING_BOUNTY_DEAD",
        [7] = "IMPRISONED_BY_TARGET", [8] = "IMPRISONED_BY_OTHER", [10] = "FACTION_RANK", [12] = "PLAYER_TECH_LEVEL",
        [13] = "NUM_DIALOG_EVENT_REPEATS", [14] = "IS_IMPRISONED", [20] = "MET_TARGET_BEFORE", [36] = "IS_PLAYER",
        [40] = "BOUNTY_AMOUNT_PERCEIVED", [46] = "CARRYING_SOMEONE_TO_ENSLAVE",
        [47] = "BOUNTY_AMOUNT_ACTUAL", [66] = "CAN_AFFORD_BOUNTY", [73] = "TOWN_LEVEL_CURRENT_LOCATION", [74] = "PLAYERS_BEST_TOWN_LEVEL",
        [76] = "TARGET_CHARACTER_EXISTS", [77] = "IS_RECRUITABLE",
    };

    /// <summary>Dialogue action codes the catalog reads (DIALOG_ACTION "action name"), by code.</summary>
    public static readonly IReadOnlyDictionary<int, string> Actions = new Dictionary<int, string>
    {
        [1] = "TRADE", [2] = "TALK_TO_LEADER", [3] = "JOIN_SQUAD_WITH_EDIT", [4] = "AFFECT_RELATIONS", [5] = "AFFECT_REPUTATION", [6] = "ATTACK",
        [8] = "TAKE_MONEY", [9] = "GIVE_MONEY", [10] = "PAY_BOUNTY", [13] = "DECLARE_WAR", [14] = "END_WAR", [18] = "JOIN_SQUAD_FAST",
        [24] = "GIVE_TARGET_MY_SLAVES", [29] = "ARREST_TARGET", [30] = "ARREST_TARGETS_CARRIED_PERSON", [32] = "ASSIGN_BOUNTY", [33] = "CRIME_ALARM",
        [35] = "INCREASE_FACTION_RANK", [36] = "LOCK_THIS_DIALOG", [40] = "ENSLAVE_TARGETS_CARRIED_PERSON", [41] = "CHOOSE_SLAVES_SELLING",
        [42] = "CHOOSE_SLAVES_BUYING", [43] = "CHOOSE_PRISONER_BAIL", [45] = "CHOOSE_RECRUITING", [46] = "CHOOSE_HIRING_CONTRACT",
        [48] = "CHOOSE_ANIMALS_BUYING", [49] = "CLEAR_BOUNTY", [50] = "PLAYER_SELL_PRISONERS", [53] = "REMOVE_SLAVE_STATUS",
    };

    static readonly string[] ItemLists = ["target has item", "target has item type"], UnlockLists = ["unlocks", "unlock but keep me"];

    /// <summary>The node's text: the shortest "text*" key with a value (the same pick as the scan).</summary>
    public static string Text(QRecord r) =>
        r.Strings.Where(kv => kv.Key.StartsWith("text", StringComparison.Ordinal) && kv.Value.Length > 0)
            .OrderBy(kv => kv.Key.Length).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value).FirstOrDefault() ?? "";

    public static Facts Of(QData d, QRecord r)
    {
        var req = new List<Req>(); var rew = new List<Rew>(); var gate = new List<Gate>();
        foreach (var e in r.Ref("target carrying character")) req.Add(new(ReqKind.Carry, e.Target));
        foreach (var list in ItemLists)
            foreach (var e in r.Ref(list)) req.Add(new(ReqKind.Item, e.Target));
        foreach (var e in r.Ref("world state")) gate.Add(new(e.Target, e.V0 != 0));
        foreach (var e in r.Ref("conditions"))
            if (d.Find(e.Target) is { } a && Conditions.TryGetValue(a.Ints.GetValueOrDefault("condition name"), out var name))
                req.Add(new(ReqKind.Condition, name, e.V0));
        foreach (var e in r.Ref("effects"))
            if (d.Find(e.Target) is { } a && Actions.TryGetValue(a.Ints.GetValueOrDefault("action name"), out var name))
                rew.Add(new(RewKind.Action, name, e.V0));
        foreach (var e in r.Ref("give item")) rew.Add(new(RewKind.Give, e.Target, e.V0));
        foreach (var e in r.Ref("change relations")) rew.Add(new(RewKind.Relations, e.Target, e.V0));
        foreach (var list in UnlockLists)
            foreach (var e in r.Ref(list)) rew.Add(new(RewKind.Unlock, e.Target));
        foreach (var e in r.Ref("trigger campaign")) rew.Add(new(RewKind.Campaign, e.Target));
        foreach (var e in r.Ref("delivery AI package")) rew.Add(new(RewKind.Delivery, e.Target));
        foreach (var e in r.Ref("AI contract")) rew.Add(new(RewKind.Contract, e.Target, e.V0));
        return new(req, rew, gate, Text(r));
    }
}
