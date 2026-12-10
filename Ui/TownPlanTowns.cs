using Meitou.Data.World;
using Meitou.Simulation.Locks;
using QuestLog.Data;
namespace QuestLog.Ui;

/// <summary>
/// Each town's plan, kept across frames (window thread only; docs/town-plan-design.md §8). Made again when the game swapped one of the town's
/// buildings (a town override lays a building out afresh, by reference), the roles were read again, the ruins changed (the snapshot publishes a new
/// list for each change and each world: compared by reference, as its revision counter restarts with each world), or a shape was still being read.
/// </summary>
static class TownPlanTowns
{
    sealed record Kept(TownBuilding[] Source, PlanTown? Town, bool Complete, int Roles, IReadOnlyList<RuinedBuilding> Ruins);
    static readonly Dictionary<int, Kept> kept = [];
    static IReadOnlyList<RuinedBuilding>? ruinsSeen;
    static Dictionary<string, bool> ruinState = new(StringComparer.Ordinal);

    internal static PlanTown? Get(int index, IReadOnlyList<TownBuilding> buildings, IReadOnlyList<RuinedBuilding> ruins)
    {
        int roles = TownShapes.RolesVersion;
        if (kept.TryGetValue(index, out var k) && k.Complete && k.Roles == roles && ReferenceEquals(k.Ruins, ruins) && Same(k.Source, buildings))
            return k.Town;
        if (!ReferenceEquals(ruins, ruinsSeen))
        {
            var state = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var r in ruins) state[r.Building.Key] = r.Destroyed;
            (ruinState, ruinsSeen) = (state, ruins);
        }
        var source = new TownBuilding[buildings.Count];
        for (int i = 0; i < source.Length; i++) source[i] = buildings[i];
        var town = TownPlan.Build(index, source, TownShapes.Shape, TownShapes.RoleOf,
            b => ruinState.TryGetValue(b.Key, out bool d) ? d : b.Destroyed, out bool complete);
        kept[index] = new(source, town, complete, roles, ruins);
        return town;
    }

    static bool Same(TownBuilding[] a, IReadOnlyList<TownBuilding> b)
    {
        if (a.Length != b.Count) return false;
        for (int i = 0; i < a.Length; i++)
            if (!ReferenceEquals(a[i], b[i])) return false;
        return true;
    }
}
