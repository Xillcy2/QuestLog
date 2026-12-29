using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
namespace QuestLog.Ui;

/// <summary>
/// Places are found up close (the "Discover places" setting). The game, as Kenshi does, puts a place on the map once one of the player's characters
/// is within 1.7 km of a town's middle, 850 m of most other places and 425 m of ruins and nests, and it counts the camera as one more character up to
/// 225 m from the nearest of them (PopulationSystem.Discover, DiscoverRangeOf, AddFocusViewers). So a squad starting in The Hub "discovered" seven
/// places around it on its first second, and maps whose places those were turned done. With the setting at a distance, a place is found when a
/// character comes within that distance of its edge (its radius, TownData.Radius: a town 250 m, a village 94 m, ruins 88 m, most others 125 m),
/// never farther than the game would find it, and the camera does not count. Coming within 40 m of a place's middle explores it, as before; what was
/// found before stays found. Transpilers swap the game's two range calls and its camera call for this class's (since Meitou 0.28, which finds places
/// per player faction: the camera in GatherViewers, the towns' range in DiscoverSite, the nests' in DiscoverNest since 0.57); with the setting at "As in
/// Kenshi" they call the game's own.
/// </summary>
static class CloseDiscovery
{
    /// <summary>A wild nest's radius: TownData.Radius of a type-Nest town (the nests' check passes only the type, never the nest's record).</summary>
    const float NestRadius = 1250;
    static Func<TownType, float>? gameRange;
    static Action<PopulationSystem, World, PlayerFaction>? gameFocus;

    static readonly MethodInfo TownRangeMethod = AccessTools.Method(typeof(CloseDiscovery), nameof(TownRange));
    static readonly MethodInfo NestRangeMethod = AccessTools.Method(typeof(CloseDiscovery), nameof(NestRange));
    static readonly MethodInfo FocusMethod = AccessTools.Method(typeof(CloseDiscovery), nameof(FocusViewer));

    /// <summary>
    /// How far from its middle a place is found: <paramref name="game"/>, the game's own range, or <paramref name="within"/> of its edge when that is
    /// nearer (negative <paramref name="within"/>: the game's).
    /// </summary>
    internal static float Range(float game, float radius, float within) => within < 0 ? game : Math.Min(game, Math.Max(0, radius) + within);

    /// <summary>A placed town's range (in place of <c>DiscoverRangeOf(site.Town.Type)</c>).</summary>
    internal static float TownRange(TownData town) => Range(gameRange!(town.Type), town.Radius, Options.Current.DiscoverWithin);

    /// <summary>A wild nest's range (in place of <c>DiscoverRangeOf(TownType.Nest)</c>).</summary>
    internal static float NestRange(TownType type) => Range(gameRange!(type), NestRadius, Options.Current.DiscoverWithin);

    /// <summary>The camera as a viewer (in place of <c>AddFocusViewers(world, player)</c>): only when places are found as Kenshi does.</summary>
    internal static void FocusViewer(PopulationSystem population, World world, PlayerFaction player)
    {
        if (Options.Current.DiscoverWithin < 0) gameFocus!(population, world, player);
    }

    internal static void Install(Harmony harmony)
    {
        gameRange = AccessTools.MethodDelegate<Func<TownType, float>>(Hooks.DiscoverRangeOf!);
        gameFocus = AccessTools.MethodDelegate<Action<PopulationSystem, World, PlayerFaction>>(Hooks.AddFocusViewers!);
        // All three bodies are checked first, so the rule is never half on: one town range, one nest range and one camera call between them.
        int towns = 0, nests = 0, cameras = 0;
        foreach (var method in Methods)
        {
            var (t, n, c) = Swap(PatchProcessor.GetOriginalInstructions(method));
            (towns, nests, cameras) = (towns + t, nests + n, cameras + c);
        }
        if (towns != 1 || nests != 1 || cameras != 1)
            throw new InvalidOperationException($"PopulationSystem's discovery is not as this QuestLog knows it ({towns} town ranges, {nests} nest ranges, "
                + $"{cameras} camera viewers; 1 of each expected)");
        foreach (var method in Methods) harmony.Patch(method, transpiler: new HarmonyMethod(typeof(CloseDiscovery), nameof(Transpile)));
    }

    /// <summary>The game's discovery methods this patches (Meitou 0.57): GatherViewers, DiscoverSite, DiscoverNest.</summary>
    internal static MethodInfo[] Methods => [Hooks.GatherViewers!, Hooks.DiscoverSite!, Hooks.DiscoverNest!];

    /// <summary>
    /// One discovery method's body with its range and camera calls swapped (<see cref="Swap"/>). Throws when it has none of them (the game rewrote it):
    /// Harmony then leaves it alone; <see cref="Install"/> checks all three bodies before it patches any.
    /// </summary>
    internal static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var (towns, nests, cameras) = Swap(code);
        if (towns + nests + cameras == 0) throw new InvalidOperationException("nothing of PopulationSystem's discovery to swap");
        return code;
    }

    /// <summary>
    /// Swaps <paramref name="code"/>'s range and camera calls in place and counts them. The towns' range is asked with <c>site.Town.Type</c>: the
    /// <c>get_Type</c> before it is dropped, so <see cref="TownRange"/> gets the town itself (its radius).
    /// </summary>
    internal static (int Towns, int Nests, int Cameras) Swap(List<CodeInstruction> code)
    {
        var getType = AccessTools.PropertyGetter(typeof(TownData), nameof(TownData.Type));
        int towns = 0, nests = 0, cameras = 0;
        for (int i = 0; i < code.Count; i++)
        {
            if (code[i].Calls(Hooks.DiscoverRangeOf!))
            {
                if (i > 0 && code[i - 1].Calls(getType))
                {
                    code[i - 1].opcode = OpCodes.Nop;       // keeps its labels, if any
                    code[i - 1].operand = null;
                    code[i].operand = TownRangeMethod;
                    towns++;
                }
                else
                {
                    code[i].operand = NestRangeMethod;
                    nests++;
                }
                code[i].opcode = OpCodes.Call;
            }
            else if (code[i].Calls(Hooks.AddFocusViewers!))
            {
                code[i].opcode = OpCodes.Call;
                code[i].operand = FocusMethod;
                cameras++;
            }
        }
        return (towns, nests, cameras);
    }
}
