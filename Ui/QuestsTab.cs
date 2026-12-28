using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Ui;

/// <summary>
/// The QUESTS tab (docs/design.md §8): added to the Overview at LoadUi, filled at bind, clicks from the screen host's Activated event.
/// </summary>
static class QuestsTab
{
    internal static int TabIndex = -1;
    /// <summary>The Overview's map page (found by name when the tab is added; the game's first page otherwise).</summary>
    internal static int MapTabIndex;
    static string folder = "";
    static Action<string> logError = _ => { };

    internal static void Install(Harmony h, string modFolder, Action<string> error)
    {
        folder = modFolder; logError = error;
        TabLayout.LoadTab(Path.Combine(folder, "QuestsTab.layout"));     // fail here (part off) rather than in game
        h.Patch(Hooks.LoadUi, postfix: new HarmonyMethod(typeof(QuestsTab), nameof(AfterLoadUi)));
        h.Patch(Hooks.Bind, postfix: new HarmonyMethod(typeof(QuestsTab), nameof(AfterBind)));
        NativeOverview.Install(h, error);
    }

    static void AfterLoadUi(object __instance)
    {
        try
        {
            if (Hooks.Screens!.GetValue(__instance) is not MyGuiScreenHost host
                || Hooks.Resources!.GetValue(__instance) is not MyGuiResources resources) return;
            Hooks.Ui = __instance; Hooks.Host = host;
            GameTabs.AddNow(__instance);                     // the game's own Clan, Market and Plots tabs first: they keep their numbers (Meitou 0.28)
            var overview = host.Layout("overview");
            var tab = TabLayout.Expanded(TabLayout.LoadTab(Path.Combine(folder, "QuestsTab.layout")), resources, overview.Version);
            var layout = TabLayout.WithTab(overview, tab, out int index);
            if (index <= GameTabs.HighestOwned())
                throw new InvalidOperationException($"the QUESTS tab would be page {index}, a page the game numbers as its own");
            TabIndex = index;
            MapTabIndex = Math.Max(0, TabLayout.IndexOf(layout, TabLayout.MapTabName));
            host.Replace("overview", layout);
            host.Activated -= OnEvent;
            host.Activated += OnEvent;
        }
        catch (Exception e) { TabIndex = -1; Parts.Tab = false; logError($"tab not added, using the QUESTS button: {e.GetBaseException().Message}"); }
    }

    internal static bool Available => Parts.Tab && TabIndex >= 0 && (!NativeOverview.Active || NativeOverview.HasTab);

    /// <summary>The QUESTS page now: the Faithful layout's page, or the native overview's (which moves past other mods' tabs).</summary>
    internal static int Page => NativeOverview.Active && NativeOverview.HasTab ? NativeOverview.Page : TabIndex;

    internal static bool Shown =>
        TabIndex >= 0 && Hooks.Host is { } h && h.IsOpen("overview") && h.GetTab("overview", TabLayout.TabControl) == Page;

    static void AfterBind(string id, UiBindings __result)
    {
        if (id != "overview" || !Shown) return;
        try
        {
            TabView.Fill(__result, CatalogStore.Current, CatalogStore.Status, Tracker.Published, UiState.Current, Options.Current);
        }
        catch (Exception e) { __result.Text["QuestDescription"] = "Quest log error: " + e.Message; logError($"bind: {e}"); }
    }

    internal static void Open()
    {
        if (Hooks.Host is not { } h || TabIndex < 0) return;
        if (NativeOverview.Active) NativeOverview.Refresh();
        h.Open("overview");
        h.SetTab("overview", TabLayout.TabControl, Page);
    }

    static void OnEvent(MyGuiEvent e)
    {
        if (e.Screen != "overview" || !Shown) return;
        Handle(e.Widget, e.Action, e.Text);
    }

    internal static void Handle(string widget, string action, string text)
    {
        var ui = UiState.Current;
        var snap = Tracker.Published;
        ui.Follow(snap);
        int page = Array.IndexOf(TabView.JournalPages, widget);
        if (page >= 0)
        {
            ui.Switch((JournalPage)page);
            return;
        }
        if (widget == "QuestEntries" && ui.Page == JournalPage.Discover)
        {
            if (action == "select" && text == DialogueNotes.Recent)
            {
                ui.FullIndex = !ui.FullIndex;
                ui.Category = null;
                ui.ChallengesOpen = false;
                ui.Entry = null;
            }
            else if (action == "select" && text.StartsWith(TabView.CategoryPrefix, StringComparison.Ordinal)
                && Enum.TryParse<QuestGroup>(text[TabView.CategoryPrefix.Length..], out var group))
            {
                ui.Category = ui.Category == group ? null : group;
                ui.ChallengesOpen = false;
                ui.Entry = null;
            }
            else if (action == "select" && text == TabView.ChallengesRow)
            {
                ui.Category = null;
                ui.ChallengesOpen = !ui.ChallengesOpen;
                ui.Entry = null;
            }
            else if (action == "select" && text != "undiscovered") ui.Entry = text;
            return;
        }

        switch (widget)
        {
            case "QuestEntries" when action is "select" or "accept":
                ui.Entry = text;
                if (action == "accept" && ui.Page == JournalPage.Journal && !text.StartsWith("task:", StringComparison.Ordinal)) MapPins.ShowOnMap(text);
                break;
            case "QuestTrackButton" when ui.Page == JournalPage.Discover:
                if (ui.FullIndex && ui.Entry?.StartsWith(DialogueNotes.RecentRow, StringComparison.Ordinal) == true)
                {
                    string key = ui.Entry[DialogueNotes.RecentRow.Length..];
                    if (snap.Heard.ContainsKey(key))
                    {
                        Inbox.Note(key, "", start: true);
                        ui.Switch(JournalPage.Journal);
                        ui.Entry = DialogueNotes.RowPrefix + key;
                    }
                    break;
                }
                if (ui.ChallengesOpen && Challenges.Find(ui.Entry) is { } combat && !snap.ChallengeProgress.ContainsKey(combat.Id))
                {
                    Inbox.AcceptChallenge(combat.Id);
                    ui.Switch(JournalPage.Journal);
                    break;
                }
                if (ui.ChallengesOpen && ui.Entry is { } selectedId && CatalogStore.Current is { } catalog
                    && snap.Find(catalog, selectedId) is { } challenge && TabView.CanPursue(snap, Options.Current, challenge))
                {
                    Inbox.Pursue(selectedId);
                    ui.Switch(JournalPage.Journal);
                }
                break;
            case "QuestTrackButton" when ui.Page == JournalPage.Journal && ui.Entry is { } id:
                if (id.StartsWith(DialogueNotes.RowPrefix, StringComparison.Ordinal))
                {
                    Inbox.Dismiss(id[DialogueNotes.RowPrefix.Length..]);
                    break;
                }
                bool track = !ui.Tracked(snap).Contains(id);
                ui.PendingTracks[id] = track;
                Inbox.Track(id, track);
                break;
            case "QuestMapButton" when ui.Page == JournalPage.Journal && ui.Entry is { } id: MapPins.ShowOnMap(id); break;
        }
    }
}
