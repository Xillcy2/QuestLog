using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using Meitou.Content;
using Meitou.Simulation.Navigation;
using Meitou.Simulation.Population;
using Meitou.Simulation;
namespace QuestLog.Data;

/// <summary>
/// What the town plan needs from the game data (docs/town-plan-design.md §3), worked out on worker tasks: each building record's box in its own space
/// (its collision outline's bounds by the game's <see cref="BuildingFootprints"/>; its model's boxes when it has no collision), and each town
/// building's role (<see cref="TownRoles"/>). The window thread only calls <see cref="Shape"/>, <see cref="RoleOf"/> and <see cref="RolesVersion"/>.
/// Measured on the owner's 727-mod order: 451 records, all read in under 1 s, ~3 MB.
/// </summary>
static class TownShapes
{
    static readonly object gate = new();
    static BuildingFootprints? reader;
    static readonly ConcurrentDictionary<string, (Vector2 Min, Vector2 Max)?> boxes = new(StringComparer.Ordinal);
    static readonly ConcurrentDictionary<string, byte> asked = new(StringComparer.Ordinal);
    static volatile IReadOnlyDictionary<string, BuildingRole> roles = new Dictionary<string, BuildingRole>();
    static int rolesVersion;
    static long rolesAsked, rolesShown;
    static volatile string shapesStatus = "not started", rolesStatus = "roles not read yet";
    internal static string Status => $"{shapesStatus}, {rolesStatus}";

    /// <summary>
    /// Goes up each time new roles are published (a world's first tick, a town replaced or laid out afresh): the plans are made again.
    /// </summary>
    internal static int RolesVersion => Volatile.Read(ref rolesVersion);

    internal static BuildingRole RoleOf(string key) => roles.GetValueOrDefault(key);

    /// <summary>
    /// A record's box: (true, box) once read (box null: no outline or model, not drawn); (false, null) while it is read. A record nobody asked for
    /// yet is read now, on a worker.
    /// </summary>
    internal static (bool Ready, (Vector2 Min, Vector2 Max)? Box) Shape(string recordId)
    {
        if (boxes.TryGetValue(recordId, out var box)) return (true, box);
        if (reader is { } r && asked.TryAdd(recordId, 0)) Task.Run(() => boxes[recordId] = Read(r, recordId));
        return (false, null);
    }

    /// <summary>
    /// The Kenshi folder: two up from the mod's (Kenshi\mods\QuestLog), else wherever the game's own search finds it; null when neither works.
    /// </summary>
    internal static GameInstall? FindInstall(string modFolder)
    {
        try
        {
            string root = Path.GetFullPath(Path.Combine(modFolder, "..", ".."));
            return GameInstall.IsValid(root) ? GameInstall.Open(root) : GameInstall.Locate();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>
    /// Reads the box of every town building record not read yet. Called at start; a record laid out later is read when the plan first asks
    /// (<see cref="Shape"/>).
    /// </summary>
    internal static Task Start(GameInstall install, PopulationData data, Action<string> log, Action<string> logError)
    {
        BuildingFootprints r;
        lock (gate) r = reader ??= new BuildingFootprints(install, data.Db, null);
        return Task.Run(() =>
        {
            try
            {
                var clock = Stopwatch.StartNew();
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var site in data.Sites)
                    // by index: the game may swap an entry meanwhile
                    for (int i = 0; i < site.Buildings.Count; i++) ids.Add(site.Buildings[i].BuildingId);
                var mine = ids.Where(id => asked.TryAdd(id, 0)).ToList();
                foreach (var id in mine) r.Ready(id);                       // starts every read on the pool at once (measured: 451 records in 0.8 s)
                foreach (var id in mine) boxes[id] = Read(r, id);
                shapesStatus = $"{boxes.Values.Count(b => b is not null)} of {boxes.Count} building types shaped";
                log($"town plan: {shapesStatus} ({clock.ElapsedMilliseconds} ms)");
            }
            catch (Exception e)
            {
                shapesStatus = "shapes failed: " + e.GetBaseException().Message;
                logError("town plan data " + shapesStatus);
            }
        });
    }

    /// <summary>
    /// Works out every town building's role on a worker from towns copied on the sim thread (<see cref="TownRoles.Capture"/>), and publishes them
    /// unless a later read already did (a generation number: reads can finish out of order).
    /// </summary>
    internal static Task ReadRoles(PopulationData data, IReadOnlyList<TownRoles.TownNow> towns, Action<string> log, Action<string> logError)
    {
        long generation = Interlocked.Increment(ref rolesAsked);
        return Task.Run(() =>
        {
            try
            {
                var clock = Stopwatch.StartNew();
                var next = TownRoles.Build(data, towns);
                lock (gate)
                {
                    if (generation < rolesShown) return;
                    rolesShown = generation;
                    roles = next;
                    Interlocked.Increment(ref rolesVersion);
                    rolesStatus = $"{next.Count} buildings with a role";
                }
                log($"town plan: {rolesStatus} ({clock.ElapsedMilliseconds} ms)");
            }
            catch (Exception e)
            {
                rolesStatus = "roles failed: " + e.GetBaseException().Message;
                logError("town plan data " + rolesStatus);
            }
        });
    }

    static (Vector2 Min, Vector2 Max)? Read(BuildingFootprints r, string id)
    {
        try { return (r.Wait(id) ?? r.Plot(id))?.Bounds; }
        catch (Exception) { return null; }      // an unreadable collision or model file: that building is left out
    }
}
