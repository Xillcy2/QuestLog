using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace QuestLog.Data;

/// <summary>What a town building is used for, by its residents. None: a home, a wall, a tower.</summary>
public enum BuildingRole { None, Bar, Weapons, Armour, General, Food, Robotics, Medical, Books, Headquarters, Barracks, Drugs }

/// <summary>
/// Which building is what, from the game's own rules (copied from the owner's TownColours mod, Roles.cs, 2026-11-04, so the plan's colours match the
/// town's; mods can't share code): every town's residents are housed as the game houses them (<see cref="ResidentHomes.Assign"/>), then each building
/// takes its role from the squads living in it: a bar (designation 3, or a bar building), a shop by what its vendor lists mostly stock, a faction
/// headquarters (designation 8), a barracks or armoury (2, 5).
/// </summary>
public static class TownRoles
{
    const int DesignationShop = 1, DesignationBarracks = 2, DesignationBar = 3, DesignationArmoury = 5, DesignationHeadquarters = 8;

    /// <summary>
    /// Each town as it is now: the town it is (its replacement, if a town override took its place) and a copy of its buildings, taken on the sim
    /// thread (<see cref="TownShapes.Capture"/>), so the rules can run on a worker while the game lays buildings out afresh in place.
    /// </summary>
    public sealed record TownNow(TownData Town, TownBuilding[] Buildings);

    /// <summary>
    /// Copies every town's current record and buildings (by index: read where the game cannot change them meanwhile, the sim thread).
    /// </summary>
    public static List<TownNow> Capture(PopulationData data)
    {
        var list = new List<TownNow>(data.Sites.Count);
        foreach (var site in data.Sites)
        {
            var copy = new TownBuilding[site.Buildings.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = site.Buildings[i];
            list.Add(new(site.Town, copy));
        }
        return list;
    }

    /// <summary>Every town building with a role, by its key (<see cref="TownBuilding.Key"/>), from towns copied by <see cref="Capture"/>.</summary>
    public static Dictionary<string, BuildingRole> Build(PopulationData data, IReadOnlyList<TownNow> towns)
    {
        var result = new Dictionary<string, BuildingRole>(StringComparer.Ordinal);
        string? player = data.PlayerFaction >= 0 ? data.Factions[data.PlayerFaction].Id : null;
        foreach (var site in towns)
        {
            if (site.Buildings.Length == 0) continue;
            var town = site.Town;
            int factionIndex = town.Faction is { } fid ? data.FactionIndex(fid) : -1;
            var faction = factionIndex >= 0 ? data.Factions[factionIndex] : null;
            List<(TownBuilding Building, SquadTemplate Template)> housed;
            try { housed = ResidentHomes.Assign(data.Db, town, faction, site.Buildings, player); }
            catch { continue; }
            foreach (var group in housed.GroupBy(h => h.Building.Key))
            {
                var building = group.First().Building;
                var role = Of(data.Db, group.Select(h => h.Template).ToList(), building.IsBar);
                if (role != BuildingRole.None) result[building.Key] = role;
            }
        }
        return result;
    }

    /// <summary>The role of a building with these residents.</summary>
    public static BuildingRole Of(GameDatabase db, IReadOnlyList<SquadTemplate> residents, bool isBar)
    {
        if (isBar || residents.Any(t => t.BuildingDesignation == DesignationBar)) return BuildingRole.Bar;
        var shops = residents.Where(t => t.HasShop).ToList();
        if (shops.Count > 0) return ShopRole(db, shops.SelectMany(t => t.Vendors));
        if (residents.Any(t => t.BuildingDesignation == DesignationHeadquarters)) return BuildingRole.Headquarters;
        if (residents.Any(t => t.BuildingDesignation is DesignationBarracks or DesignationArmoury)) return BuildingRole.Barracks;
        if (residents.Any(t => t.BuildingDesignation == DesignationShop)) return BuildingRole.General;
        return BuildingRole.None;
    }

    /// <summary>
    /// The kind of shop: what its vendor lists hold most of (each list entry counts once); a draw or nothing reads as a general store.
    /// </summary>
    public static BuildingRole ShopRole(GameDatabase db, IEnumerable<RecordLink> vendorLists)
    {
        var counts = new Dictionary<BuildingRole, int>();
        void Add(BuildingRole role, int n) { if (n > 0) counts[role] = counts.GetValueOrDefault(role) + n; }
        foreach (var link in vendorLists)
        {
            if (db.Find(link.Id) is not { Type: FcsRecordType.VendorList } list) continue;
            Add(BuildingRole.Weapons, list.GetReferences("weapons").Count + list.GetReferences("crossbows").Count);
            Add(BuildingRole.Armour, list.GetReferences("clothing").Count);
            Add(BuildingRole.Robotics, list.GetReferences("robotics").Count);
            Add(BuildingRole.Books, list.GetReferences("blueprints").Count + list.GetReferences("armour blueprints").Count
                + list.GetReferences("crossbow blueprints").Count + list.GetReferences("maps").Count);
            Add(BuildingRole.General, list.GetReferences("containers").Count);
            foreach (var item in list.GetReferences("items")) Add(ItemRole(db.Find(item.TargetStringId)), 1);
        }
        if (counts.Count == 0) return BuildingRole.General;
        int best = counts.Values.Max();
        var top = counts.Where(c => c.Value == best).Select(c => c.Key).ToList();
        return top.Count == 1 ? top[0] : BuildingRole.General;
    }

    /// <summary>
    /// An item's kind of shop, by its <c>item function</c>: 1-2 first aid and splints, 3 and 15 food, 8 rum and drugs, 11 blueprints, 12 robotics
    /// kits.
    /// </summary>
    static BuildingRole ItemRole(GameRecord? item) => item?.GetInt("item function") switch
    {
        1 or 2 => BuildingRole.Medical,
        3 or 15 => BuildingRole.Food,
        8 => BuildingRole.Drugs,
        11 => BuildingRole.Books,
        12 => BuildingRole.Robotics,
        _ => BuildingRole.General,
    };
}
