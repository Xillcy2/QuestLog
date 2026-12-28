using System.Reflection;
using HarmonyLib;
namespace QuestLog.Ui;

/// <summary>
/// The Overview tabs the game itself appends to <c>TabsMain</c> (Meitou 0.28: Clan at index 7, Market at 8, constants in the game's ClanTab and
/// MarketTab, and Plots at 9 in PlotsTab; each added by its own <c>AddTab</c> the first time the Overview is bound). The QUESTS tab goes after them: added before them, it would
/// take the Clan tab's number, and the game would show, hide and leave the Clan tab by that number. So at LoadUi the game's own AddTab is called first
/// (it does nothing when the tab is there already), and the QUESTS tab is refused a number the game owns.
/// </summary>
static class GameTabs
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly string[] Owners = ["ClanTab", "MarketTab", "PlotsTab"];

    /// <summary>Lets the game append its own Overview tabs to <paramref name="player"/>'s layout now (the interface: PlayerInterface).</summary>
    internal static void AddNow(object player)
    {
        if (AccessTools.Property(player.GetType(), "FactionWindow")?.GetValue(player) is not { } window) return;
        foreach (string owner in Owners)
            if (AccessTools.Property(window.GetType(), owner)?.GetValue(window) is { } tab)
                AccessTools.Method(tab.GetType(), "AddTab", Type.EmptyTypes)?.Invoke(tab, null);
    }

    /// <summary>The highest tab number the game gives a tab of its own (-1: none found).</summary>
    internal static int HighestOwned()
    {
        int highest = -1;
        var assembly = Hooks.Interface?.Assembly;
        foreach (string owner in Owners)
            if (assembly?.GetType($"Meitou.Game.Ui.{owner}")?.GetField("Index", Any) is { IsLiteral: true } index && index.GetRawConstantValue() is int n)
                highest = Math.Max(highest, n);
        return highest;
    }
}
