using System.Reflection;
using HarmonyLib;
using Meitou.Modding;
namespace QuestLog.Ui;

/// <summary>
/// Installs each display part on its own (docs/design.md §3): a part whose members are missing logs and stays off; the others still run.
/// </summary>
static class Parts
{
    static readonly List<string> on = [], off = [];
    internal static bool Tab, Hotkey, Map, Outline, Carry, Heard, HeardLast, Plan, Rewards, Discovery;
    internal static string Summary => $"on [{string.Join(", ", on)}]" + (off.Count > 0 ? $", off [{string.Join(", ", off)}]" : "");

    /// <summary>
    /// A part: its name, the game members it needs (found by <see cref="Hooks.Find"/>), how it patches, and where its on/off is kept.
    /// </summary>
    internal sealed record Part(string Name, (string Name, object? Member)[] Needs, Action<Harmony> Install, Action<bool> SetOn);

    /// <summary>Every part. Shared with QuestLogCheck's offline "hooks" check.</summary>
    internal static List<Part> Table(string folder, Action<string> logError) =>
    [
        new("tab", [("PlayerInterface", Hooks.Interface), ("FaithfulScreens", Hooks.Screens), ("UiResources", Hooks.Resources),
            ("LoadUi", Hooks.LoadUi), ("BindFaithfulScreen", Hooks.Bind), ("session", Hooks.Session)],
            h => QuestsTab.Install(h, folder, logError), v => Tab = v),
        new("hotkey", [("UiKey", Hooks.UiKey), ("UiEditing", Hooks.UiEditing), ("UiVisible", Hooks.UiVisible), ("TitleOpen", Hooks.TitleOpen),
            ("ReservedKeys", Hooks.ReservedKeys), ("GameHotkeys.IsHotkey", Hooks.IsHotkey), .. PartLink(Hooks.IsHotkey)], Ui.Hotkey.Install,
            v => Hotkey = v),
        new("map pins", [("AddMapContent", Hooks.AddMapContent), ("BuildNativeFrame", Hooks.BuildNativeFrame), .. NativeMap.Needs(),
            ("WorldMap._mapView", Hooks.MapView), ("WorldMap.MapShown", Hooks.MapShown),
            ("LoadUi", Hooks.LoadUi), ("UiScale", Hooks.UiScale), ("session", Hooks.Session), ("drawn positions", Hooks.DrawnPosition),
            .. PlayerLink(Hooks.AddMapContent)], MapPins.Install, v => Map = v),
        new("town plan", [("AddMapContent", Hooks.AddMapContent), ("BuildNativeFrame", Hooks.BuildNativeFrame), .. NativeMap.Needs(),
            ("MapScaleAt", Hooks.MapScaleAt), ("MapScale", Hooks.MapScale),
            ("WorldMap._mapView", Hooks.MapView), ("MapTowns", Hooks.MapTowns), ("UiScale", Hooks.UiScale), ("session", Hooks.Session),
            ("drawn positions", Hooks.DrawnPosition), .. PlayerLink(Hooks.AddMapContent)], TownPlanPart.Install, v => Plan = v),
        new("outlines", [("HighlightTargets", Hooks.Highlight), ("session", Hooks.Session), .. PlayerLink(Hooks.Highlight)], Outlines.Install,
            v => Outline = v),
        new("carry line", [("AddInventorySummary", Hooks.AddInventorySummary)], CarryLine.Install, v => Carry = v),
        new("heard lines", [("DialogueSystem.Say", Hooks.Say), ("Conversation.Text", Hooks.ConversationText),
            ("Conversation.Npc", Hooks.ConversationNpc)], HeardLines.Install, v => Heard = v),
        // A line with no replies ends the conversation as a speech bubble, never through Say. Off: those last lines are not kept;
        // the others still are.
        new("heard last lines", [("DialogueSystem.SayAsBubble", Hooks.SayAsBubble), ("DialogueSystem._shown", Hooks.Shown),
            ("Conversation.Npc", Hooks.ConversationNpc)], HeardLines.InstallLastLines, v => HeardLast = v),
        // Off: steps still follow the givers' dialogue locks (the tracker reads them); only rewards seen given are not counted.
        new("reward lines", [("DialogueSystem.MarkUsed", Hooks.MarkUsed), ("Conversation.Root", Hooks.ConversationRoot),
            ("Conversation.Npc", Hooks.ConversationNpc), ("Conversation.Player", Hooks.ConversationPlayer)], RewardLines.Install, v => Rewards = v),
        // A game rule, not a display: places are found up close (the "Discover places" setting). Off: the game finds them as Kenshi does.
        new("close discovery", [("PopulationSystem.GatherViewers", Hooks.GatherViewers), ("PopulationSystem.DiscoverTowns", Hooks.DiscoverTowns),
            ("PopulationSystem.DiscoverNests", Hooks.DiscoverNests), ("PopulationSystem.DiscoverRangeOf", Hooks.DiscoverRangeOf),
            ("PopulationSystem.AddFocusViewers", Hooks.AddFocusViewers)], CloseDiscovery.Install, v => Discovery = v),
    ];

    /// <summary>
    /// The map and the pointer are parts of PlayerInterface: a postfix on a part's method reads the session on the part's player interface
    /// (<see cref="Hooks.Owner"/>), so the part needs its field holding it.
    /// </summary>
    static (string Name, object? Member)[] PlayerLink(MethodInfo? patched) =>
        patched is null ? [] : [($"{patched.DeclaringType?.Name}'s PlayerInterface", Hooks.PlayerOf(patched.DeclaringType))];

    /// <summary>A member of a PlayerInterface part read from the interface: the interface's property holding that part.</summary>
    static (string Name, object? Member)[] PartLink(MemberInfo? member) =>
        member is null ? [] : [($"PlayerInterface's {member.DeclaringType?.Name}", Hooks.PartOf(member.DeclaringType))];

    internal static void Install(ModContext c)
    {
        Hooks.Find();
        foreach (var part in Table(c.Folder, c.LogError)) part.SetOn(Try(c, part));
        c.AddUi(new FallbackWindow());      // draws nothing while the tab works; takes over if the tab fails now or later
        if (!Tab) on.Add("fallback window");
    }

    static bool Try(ModContext c, Part part)
    {
        var missing = Hooks.Missing(part.Needs);
        if (missing.Count > 0) { c.LogError($"{part.Name} off ({string.Join(", ", missing)} not found)"); off.Add(part.Name); return false; }
        try
        {
            part.Install(c.Harmony);
            on.Add(part.Name);
            return true;
        }
        catch (Exception e) { c.LogError($"{part.Name} off ({e.GetBaseException().Message})"); off.Add(part.Name); return false; }
    }
}
