using System.Numerics;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using WorldSession = Meitou.Game.Host.WorldSession;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Ui;

/// <summary>Pins for tracked entries and the selected one on the world map, plus Show on map (docs/design.md §9).</summary>
static class MapPins
{
    /// <summary>A pin; <paramref name="Now"/>: at the person's drawn position this frame (only then can it say which building they are in).</summary>
    internal sealed record Pin(string EntryId, QuestGroup Group, Vector3 World, bool Home, bool Tracked, string Tooltip, string Label, string Where,
        bool Now = false, bool Focused = false);
    /// <summary>A tracked bounty pins this many of its turn-in points: the nearest to the squad (or to the target).</summary>
    internal const int TurnInPins = 3;
    /// <summary>The pin's size (a third larger than the game's 32 px marker) and its label's, at 1080p.</summary>
    const float PinSize = 32 * 1.35f, LabelWidth = 300, LabelHeight = 22;
    static Vector2? pendingCentre;

    internal static Vector4 Colour(QuestGroup g, bool tracked) => tracked ? Palette.Of(g) : Palette.Of(g) with { W = 0.6f };

    /// <summary>
    /// The pins: tracked entries, the nearest turn-in points of each tracked bounty, and the selected entry; only entries the spoiler setting shows
    /// (a pin would give a hidden place away), and nobody whose place is hidden. A loaded person's pin is at
    /// <paramref name="live"/> (their drawn position this frame, by record id)
    /// when given, else the tracker's last-seen or home position.
    /// </summary>
    internal static List<Pin> Pins(Catalog cat, QuestSnapshot snap, IReadOnlySet<string> tracked, string? selected, SpoilerMode mode,
        IReadOnlyDictionary<string, Vector3>? live = null)
    {
        var pins = new List<Pin>();
        var added = new HashSet<string>(StringComparer.Ordinal);
        void Add(QuestEntry e, bool isTracked, string note = "")
        {
            if (!snap.IsShown(e, mode) || snap.HidesPlace(e) || !added.Add(e.Id)) return;
            Vector3? here = live is not null && e.Subject.Length > 0 && live.TryGetValue(e.Subject, out var now) ? now : null;
            if ((here ?? snap.PositionOf(e, mode)) is not { } at) return;
            var s = snap.States.GetValueOrDefault(e.Id);
            bool atHome = here is null && s?.LivePosition is null && s?.LastSeen is null && (e.HomeTowns.Count > 0 || e.Revealed.Count > 0);
            string where = here is not null ? "Currently here" : atHome
                ? $"Known town: {(e.Where.Length > 0 ? e.Where : "see map")}" : "Last seen here";
            // A turn-in point is titled by its town, which the game already writes there: its pin names its people.
            string title = e.Group == QuestGroup.TurnIns && snap.PeopleNamesOf(e, cat) is { Length: > 0 } names ? names : snap.TitleOf(e);
            var tip = new List<string> { e.Group == QuestGroup.TurnIns ? $"{snap.TitleOf(e)} turn-in point" : title, $"Where:\t{where}" };
            if (e.Wants.Length > 0) tip.Add($"Wants:\t{e.Wants}");
            string gives = e.Group == QuestGroup.Exploration ? snap.RevealsText(e, cat, mode) : e.Gives;
            if (gives.Length > 0) tip.Add($"Gives:\t{gives}");
            if (note.Length > 0) tip.Add(note);
            pins.Add(new(e.Id, e.Group, at, atHome, isTracked, string.Join("\n", tip), title, where, here is not null));
        }
        foreach (var id in tracked.Order(StringComparer.Ordinal))
        {
            if (snap.Find(cat, id) is not { } e) continue;
            var points = e.Group == QuestGroup.Bounties
                ? snap.TurnInPointsFor(e, cat, snap.PlayerCentre ?? snap.PositionOf(e, mode)).Where(p => snap.IsShown(p, mode)).ToList() : [];
            int more = points.Count - TurnInPins;
            Add(e, true, more > 0 ? $"Turn-ins:\tthe nearest {TurnInPins} pinned, {more} more in the quest log" : "");
            foreach (var p in points.Take(TurnInPins)) Add(p, true);
        }
        if (selected is not null && snap.Find(cat, selected) is { } sel && snap.IsShown(sel, mode))
        {
            var destination = QuestActivity.Of(cat, snap, sel, mode, tracked, snap.Marked).Destination;
            var target = destination ?? sel;
            Add(target, tracked.Contains(selected), destination is null ? "" : "Next step: turn in your bounty");
            int i = pins.FindIndex(pin => pin.EntryId == target.Id);
            if (i >= 0) pins[i] = pins[i] with { Focused = true };
        }
        return pins;
    }

    /// <summary>
    /// The drawn position of every loaded quest person this frame, by record id (empty when the session or the snapshot is not there).
    /// </summary>
    internal static Dictionary<string, Vector3> LivePositions(object ui)
    {
        var live = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        var snap = Tracker.Published;
        if (snap.Loaded.Count == 0 || Hooks.Get(Hooks.Session, ui) is not WorldSession session) return live;
        var drawn = Hooks.DrawnPositions(ui);
        foreach (var c in session.CurrentSnapshot.Characters)
            if (snap.Loaded.TryGetValue(c.Id, out var npc) && !snap.HiddenPlaces.Contains(npc.RecordId)) live[npc.RecordId] = drawn(c);
        return live;
    }

    internal static void Install(Harmony h)
    {
        NativeMap.Prepare();
        h.Patch(Hooks.BuildNativeFrame, postfix: new HarmonyMethod(typeof(MapPins), nameof(AfterNative)));
        h.Patch(Hooks.AddMapContent, postfix: new HarmonyMethod(typeof(MapPins), nameof(After)));
    }

    static void AfterNative(object __instance, UiRect viewport, ref UiRect imageBounds, object icons, object labels) =>
        NativeMap.Draw(viewport, imageBounds, icons, labels, controls => After(__instance, "overview", controls), e => QuestLogMod.Context?.LogError($"map pins: {e.Message}"));

    internal static QuestEntry? FocusEntry(Catalog cat, QuestSnapshot snap, QuestEntry entry, SpoilerMode mode,
        IReadOnlySet<string> pinned, IReadOnlySet<string> marked)
    {
        if (!snap.IsShown(entry, mode)) return null;
        return QuestActivity.Of(cat, snap, entry, mode, pinned, marked).Destination ?? entry;
    }

    internal static Vector3? Focus(Catalog cat, QuestSnapshot snap, QuestEntry entry, SpoilerMode mode,
        IReadOnlySet<string> pinned, IReadOnlySet<string> marked) =>
        FocusEntry(cat, snap, entry, mode, pinned, marked) is { } destination ? snap.PositionOf(destination, mode) : null;

    /// <summary>Opens the map centred on the entry (zoomed in to town level on the next frame).</summary>
    internal static void ShowOnMap(string entryId)
    {
        var snap = Tracker.Published;
        var mode = Options.Current.Spoilers;
        var state = UiState.Current;
        if (CatalogStore.Current is not { } cat || snap.Find(cat, entryId) is not { } entry
            || FocusEntry(cat, snap, entry, mode, state.Tracked(snap), state.Marked(snap)) is not { } destination
            || snap.PositionOf(destination, mode) is not { } at || Hooks.Host is not { } host) return;
        if (Hooks.Ui is { } ui && LivePositions(ui).TryGetValue(destination.Subject, out var current)) at = current;
        state.MapObjective = entryId;
        pendingCentre = MapGeometry.Normal(at);
        host.Open("overview");
        host.SetTab("overview", TabLayout.TabControl, QuestsTab.MapTabIndex);
    }

    static void After(object __instance, string id, List<UiControl> controls)
    {
        if (id != "overview" || CatalogStore.Current is not { } cat) return;
        try
        {
            int image = controls.FindIndex(c => c.Name == "MapImage");
            if (image < 0) return;
            var bounds = controls[image].Bounds; var viewport = controls[image].Clip ?? bounds;
            if (pendingCentre is { } centre && Hooks.MapShown!.GetValue(__instance) is true && Hooks.MapView!.GetValue(__instance) is UiMapView view)
            {
                // The map opens showing the whole world, where centring changes nothing: zoom in to 0.4 of the view's limit: with the town plan on,
                // its postfix (Priority.High, earlier) raised the limit to 10 x the game's, so this is 4 x, where the plan is fully shown and a town
                // fits the panel (docs/town-plan-design.md §2); with it off, 0.4 of the game's deepest, where villages show. Then centre.
                float target = Math.Max(view.Zoom, view.MaxZoom * 0.4f);
                if (target > view.Zoom)
                    view.ZoomAt(viewport, new(viewport.X + viewport.Width / 2, viewport.Y + viewport.Height / 2), target / view.Zoom);
                view.CentreOn(centre);
                pendingCentre = null;
            }
            if (!Options.Current.MapPins) return;
            var snap = Tracker.Published;
            var pins = Pins(cat, snap, UiState.Current.Tracked(snap), UiState.Current.MapObjective, Options.Current.Spoilers, LivePositions(__instance));
            Draw(controls, image, viewport, bounds, pins, Hooks.UiScaleOf(__instance), TownPlanPart.On ? TownPlanPart.PlaceAt : null);
        }
        catch (Exception e) { QuestLogMod.Context?.LogError($"map pins: {e.Message}"); }
    }

    /// <summary>Pins whose markers would overlap on screen, merged: the first pin (a tracked one before the selected) leads.</summary>
    internal static List<List<Pin>> Clusters(IEnumerable<Pin> pins, Func<Vector3, Vector2> screen, float size)
    {
        var clusters = new List<(Vector2 At, List<Pin> Pins)>();
        foreach (var pin in pins)
        {
            var at = screen(pin.World);
            int i = clusters.FindIndex(c => Vector2.Distance(c.At, at) < size * 0.6f);
            if (i >= 0) clusters[i].Pins.Add(pin);
            else clusters.Add((at, [pin]));
        }
        return [.. clusters.Select(c => c.Pins)];
    }

    /// <summary>
    /// The pins as map controls, put after the game's own markers (the last control clipped to the map) so they draw on top of town icons:
    /// the game's own marker image ("Character" where the person was seen, "SmallPlace" at a home town) a third larger than the game's,
    /// in the group's colour, with the entry's name under it as the game labels towns (black shadow). Pins at one spot become one pin
    /// ("Moll +2") whose tooltip lists them all. Pure: tested offline. With a plan shown, a lone pin away from home says where the person is now
    /// ("Moll - in the bar"); a last-seen pin does not (they may have moved). A pin at a home town sits on the town's middle, where the game writes
    /// the town's name under its icon: its label goes above the marker instead, so the two names don't overlap.
    /// </summary>
    internal static void Draw(List<UiControl> controls, int image, UiRect viewport, UiRect bounds, IEnumerable<Pin> pins, float ui,
        Func<Vector3, string?>? place = null)
    {
        int at = Math.Max(image, controls.FindLastIndex(c => c.Clip is { } clip && clip.Equals(viewport)));
        float size = PinSize * ui, labelWidth = LabelWidth * ui, labelHeight = LabelHeight * ui;
        Vector2 Screen(Vector3 w) => MapGeometry.Screen(bounds, new(w.X, w.Z));
        foreach (var group in Clusters(pins.OrderByDescending(pin => pin.Focused), Screen, size).OrderBy(group => group[0].Focused))
        {
            var pin = group[0];
            var c0 = Screen(pin.World);
            float markerSize = pin.Focused ? size * 1.3f : size;
            var box = new UiRect(c0.X - markerSize / 2, c0.Y - markerSize / 2, markerSize, markerSize);
            if (box.Intersect(viewport).Width <= 0 || box.Intersect(viewport).Height <= 0) continue;
            var c = pin.Focused ? Palette.Gold : Colour(pin.Group, group.Any(p => p.Tracked)) with { W = 0.72f };
            string marker = group.All(p => p.Home) ? "SmallPlace" : "Character";      // a place where they live, or a person where they were seen
            string tooltip = group.Count == 1 ? pin.Tooltip
                : $"{group.Count} quests here\n" + string.Join("\n", group.Select(p => $"{p.Label}:\t{Labels.Singular(p.Group)}, {p.Where}"));
            var props = new Dictionary<string, string>
            {
                ["ImageResource"] = "Kenshi_MapMarkers", ["ImageGroup"] = marker, ["ImageName"] = marker,
                ["Colour"] = Palette.Rgba(c), [UiTooltips.Type] = "4", [UiTooltips.Data] = tooltip,
            };
            string name = "questlog-pin-" + pin.EntryId;
            controls.Insert(++at, new UiControl(name, "ImageBox", box, "", "", "", true, props, default, Pickable: true, Clip: viewport));
            var text = new Dictionary<string, string> { ["FontName"] = "Kenshi_StandardFont_Medium", ["TextAlign"] = "HCenter Top" };
            bool home = group.All(p => p.Home);
            var label = new UiRect(c0.X - labelWidth / 2, home ? c0.Y - markerSize / 2 - labelHeight : c0.Y + markerSize / 2, labelWidth, labelHeight);
            string caption = group.Count > 1 ? $"{pin.Label} +{group.Count - 1}"
                : pin.Now && place?.Invoke(pin.World) is { } there ? $"{pin.Label} - {there}" : pin.Label;
            controls.Insert(++at, new UiControl(name + "-shadow", "TextBox", label with { X = label.X + 1, Y = label.Y + 1 }, caption, "", "", true,
                text, default, new Vector4(0, 0, 0, c.W), Pickable: false, TextScale: ui, Clip: viewport));
            controls.Insert(++at, new UiControl(name + "-label", "TextBox", label, caption, "", "", true,
                text, default, c, Pickable: false, TextScale: ui, Clip: viewport));
        }
    }
}
