using System.Reflection;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Crime;
using QuestLog.Live;

namespace QuestLog.Ui;

static class ChallengeHooks
{
    internal static MethodInfo? Target() => AccessTools.Method(typeof(ArrestSystem), nameof(ArrestSystem.PayBounty),
        [typeof(World), typeof(CharacterId), typeof(CharacterId)]);

    internal static void Patch(Harmony harmony)
    {
        var target = Target() ?? throw new MissingMethodException("ArrestSystem.PayBounty");
        harmony.Patch(target, postfix: new HarmonyMethod(typeof(ChallengeHooks), nameof(Paid)));
    }

    internal static void Install(ModContext context)
    {
        try { Patch(context.Harmony); }
        catch (Exception e) { context.LogError($"Bounty challenge unavailable: {e.Message}"); }
    }

    static void Paid(int __result)
    {
        if (__result > 0) Inbox.CreditBounty();
    }
}
