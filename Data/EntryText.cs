namespace QuestLog.Data;

/// <summary>"Wants" and "Gives" lines generated from dialogue facts (no hand-written quest text).</summary>
public static class EntryText
{
    const int MaxNames = 5;

    /// <summary>
    /// The records' names as the player reads them (spawn tokens removed), distinct, at most <see cref="MaxNames"/>: "A or B or C, or 2 others" /
    /// "A, B, C and 2 more".
    /// </summary>
    static string Names(QData d, IEnumerable<string> ids, string join)
    {
        var names = ids.Distinct(StringComparer.Ordinal).Select(id => RecordNames.Clean(d.NameOf(id))).Distinct(StringComparer.Ordinal).ToList();
        string text = string.Join(join, names.Take(MaxNames));
        int more = names.Count - MaxNames;
        if (more <= 0) return text;
        return join == " or " ? $"{text}, or {more} other{(more > 1 ? "s" : "")}" : $"{text} and {more} more";
    }

    public static string Wants(QData d, IEnumerable<Facts> facts)
    {
        var asks = facts.SelectMany(f => f.Req).ToList();
        var gives = facts.SelectMany(f => f.Rew).ToList();
        var parts = new List<string>();
        var carry = asks.Where(r => r.Kind == ReqKind.Carry).Select(r => r.What).ToList();
        if (carry.Count > 0) parts.Add($"Bring {Names(d, carry, " or ")} (carried in)");
        var items = asks.Where(r => r.Kind == ReqKind.Item).Select(r => r.What).ToList();
        if (items.Count > 0) parts.Add($"Have {Names(d, items, " or ")}");
        long money = asks.Where(r => r is { Kind: ReqKind.Condition, What: "PLAYERMONEY" }).Select(r => (long)r.Value).DefaultIfEmpty(0).Max();
        if (money > 0) parts.Add($"Have {Money.Format(money)}");
        if (asks.Any(r => r is { Kind: ReqKind.Condition, What: "FACTION_RANK" })) parts.Add("Needs a faction rank");
        long cost = gives.Where(r => r is { Kind: RewKind.Action, What: "TAKE_MONEY" }).Select(r => (long)r.Value).DefaultIfEmpty(0).Max();
        if (cost > 0) parts.Add($"Costs {Money.Format(cost)}");
        return string.Join(". ", parts);
    }

    public static string Gives(QData d, IEnumerable<Facts> facts)
    {
        var gives = facts.SelectMany(f => f.Rew).ToList();
        var parts = new List<string>();
        var items = gives.Where(r => r.Kind == RewKind.Give).Select(r => r.What).ToList();
        if (items.Count > 0) parts.Add(Names(d, items, ", "));
        foreach (var g in gives.Where(r => r.Kind == RewKind.Relations).GroupBy(r => r.What, StringComparer.Ordinal).Take(MaxNames))
            parts.Add($"{RecordNames.Clean(d.NameOf(g.Key))} {g.First().Value:+0;-0}");
        long money = gives.Where(r => r is { Kind: RewKind.Action, What: "GIVE_MONEY" }).Select(r => (long)r.Value).DefaultIfEmpty(0).Max();
        if (money > 0) parts.Add(Money.Format(money));
        bool Does(params string[] actions) => gives.Any(r => r.Kind == RewKind.Action && actions.Contains(r.What));
        if (Does("PAY_BOUNTY")) parts.Add("bounty paid");
        if (Does("INCREASE_FACTION_RANK")) parts.Add("faction rank up");
        if (Does("JOIN_SQUAD_FAST", "JOIN_SQUAD_WITH_EDIT")) parts.Add("joins your squad");
        return string.Join("; ", parts);
    }
}
