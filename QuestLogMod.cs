using Meitou.Modding;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
using QuestLog.Ui;

namespace QuestLog;

/// <summary>QuestLog: a quest log tab in the Overview window, built from the game data. Challenge rewards are credited by the simulation tracker.</summary>
public sealed class QuestLogMod : IMod
{
    internal static ModContext? Context;

    public void Initialize(ModContext c)
    {
        Context = c;
        // The settings are on the game's Settings > Mod settings page (kept in meitou.user.json).
        Options.Current = SettingsPage.Register(c);
        CatalogStore.Start(c.Data, c.Log, c.LogError);
        c.AddSystem("QuestLog.Tracker", b => new Tracker(b), SystemAnchor.End);
        c.AddDebugCommand("QuestLog", _ => DebugLine());
        Parts.Install(c);
        ChallengeHooks.Install(c);
        if (Parts.Plan) TownPlanPart.StartData(c);
        var o = Options.Current;
        c.Log($"ready: spoilers {o.Spoilers}, open key {o.OpenKey}, settings on the Mod settings page; parts {Parts.Summary}");
    }

    static string DebugLine()
    {
        var snap = Tracker.Published;
        return $"{CatalogStore.Status} | snapshot tick {snap.Tick}, {snap.Loaded.Count} quest NPCs loaded, {snap.Tracked.Count} tracked, "
            + $"{snap.Live.Count} random bounties, {snap.Steps.Count} entries with known steps | town plan: {(Parts.Plan ? TownShapes.Status : "off")}"
            + $" | Bounty Dossiers: {PlaceLink.State}";
    }
}
