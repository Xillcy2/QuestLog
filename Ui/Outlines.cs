using System.Numerics;
using HarmonyLib;
using Meitou.Game.Host;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Ui;

/// <summary>While Alt is held, quest NPCs near the camera are outlined in their group's colour (docs/design.md §10). Shown entries only, and nobody whose place is hidden.</summary>
static class Outlines
{
    /// <summary>
    /// The group colours of the map pins (<see cref="Palette"/>): at most 4, as each colour is one more mask pass. Maps have no person to outline.
    /// </summary>
    internal static Vector4 Colour(QuestGroup g) => Palette.Of(g == QuestGroup.Exploration ? QuestGroup.Storylines : g);

    internal static void Merge(List<(CharacterId Id, Vector4 Colour)> list, IReadOnlyDictionary<CharacterId, (QuestGroup Group, Vector3 At)> quest,
        Vector3 centre, float radius)
    {
        for (int i = 0; i < list.Count; i++)
            if (quest.TryGetValue(list[i].Id, out var q)) list[i] = (list[i].Id, Colour(q.Group));
        foreach (var (id, q) in quest)
            if (list.All(x => x.Id != id) && Vector2.Distance(new(q.At.X, q.At.Z), new(centre.X, centre.Z)) <= radius)
                list.Add((id, Colour(q.Group)));
    }

    internal static void Install(Harmony h) => h.Patch(Hooks.Highlight, postfix: new HarmonyMethod(typeof(Outlines), nameof(After)));

    static void After(object __instance, Vector3 centre, float radius, List<(CharacterId Id, Vector4 Colour)> __result)
    {
        if (!Options.Current.Outlines || CatalogStore.Current is not { } cat) return;
        try
        {
            var snap = Tracker.Published;
            if (snap.Loaded.Count == 0 || Hooks.Get(Hooks.Session, __instance) is not WorldSession session) return;
            var quest = new Dictionary<CharacterId, (QuestGroup, Vector3)>();
            var options = Options.Current;
            foreach (var c in session.CurrentSnapshot.Characters)
                if (snap.Loaded.TryGetValue(c.Id, out var npc) && Shown(cat, snap, npc.RecordId, options)) quest[c.Id] = (npc.Group, c.Position);
            Merge(__result, quest, centre, radius);
        }
        catch (Exception e) { QuestLogMod.Context?.LogError($"outlines: {e.Message}"); }
    }

    /// <summary>A quest person whose entries (or an entry that wants them carried in) the spoiler and group settings show.</summary>
    internal static bool Shown(Catalog cat, QuestSnapshot snap, string record, Options options) =>
        !snap.HiddenPlaces.Contains(record) && cat.BySubject.GetValueOrDefault(record, []).Concat(cat.WantedBy.GetValueOrDefault(record, []))
            .Any(e => options.Shows(e.Group) && snap.IsShown(e, options.Spoilers));
}
