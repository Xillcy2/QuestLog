namespace QuestLog.Data;

/// <summary>Finds successive records for the same lead, while leaving each record available for live tracking.</summary>
static class QuestContinuations
{
    internal static IReadOnlyDictionary<string, string> Find(QData data, Ownership ownership, IEnumerable<QuestEntry> entries, int dead)
    {
        var leads = entries.Where(e => e.Listed && !e.Internal && !e.NameAtSpawn && e.Tasks.Count > 0
            && e.Group is QuestGroup.Storylines or QuestGroup.Recruits or QuestGroup.Factions)
            .ToDictionary(e => (e.Group, e.Subject));
        var edges = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var lead in leads.Values)
        {
            // Every squad containing this record must require the death of the same predecessor.
            var predecessors = ownership.SquadsOf.GetValueOrDefault(lead.Subject, [])
                .Select(squad => Predecessor(data, squad)).Distinct(StringComparer.Ordinal).ToList();
            if (predecessors is not [string previous] || previous == lead.Subject
                || !leads.TryGetValue((lead.Group, previous), out var before)
                || data.NameOf(previous) != data.NameOf(lead.Subject)
                || before.FactionId != lead.FactionId || before.Cost != lead.Cost
                || !before.Tasks.SelectMany(t => t.Dialogues).SequenceEqual(lead.Tasks.SelectMany(t => t.Dialogues), StringComparer.Ordinal))
                continue;
            if (!data.Find(previous)!.Bools.GetValueOrDefault("unique") || !data.Find(lead.Subject)!.Bools.GetValueOrDefault("unique"))
                continue;
            edges.Add(lead.Id, before.Id);
        }

        var successors = edges.ToLookup(edge => edge.Value, edge => edge.Key, StringComparer.Ordinal);
        var roots = new Dictionary<string, string>(StringComparer.Ordinal);
        // Walk only straight chains. Siblings may spawn together and cycles have no first record.
        foreach (var start in successors.Where(group => !edges.ContainsKey(group.Key)))
        {
            var current = start.Key;
            while (successors[current].Take(2).ToArray() is [var next])
            {
                roots.Add(next, start.Key);
                current = next;
            }
        }
        return roots;

        string? Predecessor(QData d, string squad)
        {
            if (d.Find(squad)?.Ref("world state") is not [{ V0: not 0 } gate]
                || d.Find(gate.Target) is not { Type: "WORLD_EVENT_STATE" } state
                || state.Refs.Any(pair => pair.Key != "NPC is" && pair.Value.Count > 0)
                || state.Ref("NPC is") is not [var npc] || npc.V0 != dead)
                return null;
            return npc.Target;
        }
    }
}
