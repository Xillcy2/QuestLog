using Meitou.Data;
using Meitou.Data.Fcs;
namespace QuestLog.Data;

/// <summary>Copies what the catalog reads from the merged game database (other records keep only their names).</summary>
public static class GameData
{
    static readonly HashSet<string> Read = ["DIALOGUE", "DIALOGUE_LINE", "DIALOG_ACTION", "DIALOGUE_PACKAGE", "SQUAD_TEMPLATE", "CHARACTER",
        "TOWN", "BIOMES", "BIOME_GROUP", "FACTION", "FACTION_CAMPAIGN", "WORLD_EVENT_STATE", "MAP_ITEM"];

    /// <summary>
    /// The game's record type names are PascalCase (DialogueLine): the catalog keeps the FCS names it reads by (DIALOGUE_LINE).
    /// </summary>
    static readonly Dictionary<FcsRecordType, string> FcsNames = new()
    {
        [FcsRecordType.Dialogue] = "DIALOGUE", [FcsRecordType.DialogueLine] = "DIALOGUE_LINE", [FcsRecordType.DialogAction] = "DIALOG_ACTION",
        [FcsRecordType.DialoguePackage] = "DIALOGUE_PACKAGE", [FcsRecordType.SquadTemplate] = "SQUAD_TEMPLATE", [FcsRecordType.Character] = "CHARACTER",
        [FcsRecordType.Town] = "TOWN", [FcsRecordType.Biomes] = "BIOMES", [FcsRecordType.BiomeGroup] = "BIOME_GROUP",
        [FcsRecordType.Faction] = "FACTION", [FcsRecordType.FactionCampaign] = "FACTION_CAMPAIGN",
        [FcsRecordType.WorldEventState] = "WORLD_EVENT_STATE", [FcsRecordType.MapItem] = "MAP_ITEM",
    };

    static string TypeName(FcsRecordType type) => FcsNames.TryGetValue(type, out var name) ? name : type.ToString();

    public static QData From(GameDatabase db)
    {
        var q = new QData();
        foreach (var r in db.Records.Values)
        {
            string type = TypeName(r.Type);
            if (!Read.Contains(type)) { q.AddName(r.StringId, r.Name); continue; }
            var x = new QRecord(r.StringId, type, r.Name, r.DefinedBy);
            foreach (var kv in r.Bools) x.Bools[kv.Key] = kv.Value;
            foreach (var kv in r.Ints) x.Ints[kv.Key] = kv.Value;
            foreach (var kv in r.Strings) x.Strings[kv.Key] = kv.Value;
            foreach (string list in r.ReferenceLists)
                x.Refs[list] = r.GetReferences(list)
                    .Select(g => new QRef(g.TargetStringId, g.Values.Value0, g.Values.Value1, g.Values.Value2)).ToList();
            q.Add(x);
        }
        return q;
    }
}
