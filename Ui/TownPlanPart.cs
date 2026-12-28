using System.Numerics;
using HarmonyLib;
using Meitou.Data.Gameplay;
using Meitou.Data.Ui;
using Meitou.Game.Host;
using Meitou.Game.Ui;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using Meitou.Modding;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Ui;

/// <summary>
/// The town plan part (docs/town-plan-design.md): the map's zoom limit raised to 10 x the game's, wheel steps past the old limit multiplied, and
/// discovered towns drawn as plans with loaded quest people as dots. Window thread only; reads the published snapshot, the map's town list and the
/// tracker's snapshot; read only. An error turns the part off (the game's own limit applies again from the next frame).
/// </summary>
static class TownPlanPart
{
    static volatile bool failed;
    /// <summary>The buildings drawn this frame (window thread): where a pin is (<see cref="PlaceAt"/>).</summary>
    static List<PlanBuilding> drawn = [];

    /// <summary>The plan is shown and the deeper zoom is in force.</summary>
    internal static bool On => Parts.Plan && !failed && Options.Current.TownPlan;

    /// <summary>
    /// The zoom prefix, and the map postfix ahead of the pins' (Priority.High): the pins read this frame's zoom limit and buildings.
    /// </summary>
    internal static void Install(Harmony h)
    {
        h.Patch(Hooks.MapScaleAt, prefix: new HarmonyMethod(typeof(TownPlanPart), nameof(Step)));
        h.Patch(Hooks.AddMapContent, postfix: new HarmonyMethod(typeof(TownPlanPart), nameof(After)) { priority = Priority.High });
        NativeMap.Prepare();
        h.Patch(Hooks.BuildNativeFrame, postfix: new HarmonyMethod(typeof(TownPlanPart), nameof(AfterNative)) { priority = Priority.High });
    }

    /// <summary>
    /// Starts reading shapes now; each world reads its roles once it runs (<see cref="RoleWatch"/>). Any error turns off only this part.
    /// </summary>
    internal static void StartData(ModContext c)
    {
        try
        {
            if (TownShapes.FindInstall(c.Folder) is not { } install) { failed = true; c.LogError("town plan off (Kenshi folder not found)"); return; }
            // The game's painter throws on a picture it cannot find (UiPainter.LoadTexture), which would break the whole map: no picture, no plan.
            if (TownPlan.Pictures.FirstOrDefault(p => !File.Exists(Path.Combine(c.Folder, p))) is { } missing)
            {
                failed = true;
                c.LogError($"town plan off ({missing} missing from the mod folder)");
                return;
            }
            _ = TownShapes.Start(install, c.Population, c.Log, c.LogError);
            c.AddSystem("QuestLog.TownPlan", b => new RoleWatch(b.Data, c), SystemAnchor.End);
        }
        catch (Exception e) { failed = true; c.LogError($"town plan off ({e.GetBaseException().Message})"); }
    }

    /// <summary>
    /// Reads the towns' roles when they can change: on the world's first tick (a save sets its town overrides and layouts after the world is built)
    /// and when a town is replaced or a building laid out afresh (its ruins revision). Reads only, in the serial inputs step; the rules run on a
    /// worker from a copy.
    /// </summary>
    sealed class RoleWatch(PopulationData data, ModContext c) : ITickSystem
    {
        long ruins = -1;
        TownData?[] replacements = [];

        public void Inputs(World world, IReadOnlyList<SimCommand> commands)
        {
            try
            {
                bool changed = world.Fixtures.RuinsRevision != ruins || replacements.Length != data.Sites.Count;
                for (int i = 0; !changed && i < replacements.Length; i++) changed = !ReferenceEquals(replacements[i], data.Sites[i].Replacement);
                if (!changed) return;
                ruins = world.Fixtures.RuinsRevision;
                replacements = [.. data.Sites.Select(s => s.Replacement)];
                _ = TownShapes.ReadRoles(data, TownRoles.Capture(data), c.Log, c.LogError);
            }
            catch (Exception e) { Fail(e); }
        }
    }

    /// <summary>Where a world point is in this frame's plan ("in the bar"); null when no plan shows there.</summary>
    internal static string? PlaceAt(Vector3 at) => TownPlan.PlaceAt(drawn, new(at.X, at.Z));

    static void Step(object __instance, ref float scale)
    {
        if (!On) return;
        try
        {
            float current = (float)Hooks.MapScale!.GetValue(__instance)!;
            scale = TownPlan.ZoomStep(current, scale, TownPlan.GameMax * Hooks.UiScaleOf(__instance));
        }
        catch (Exception e) { Fail(e); }
    }

    static void After(object __instance, string id, List<UiControl> controls)
    {
        if (id == "overview") Show(__instance, controls, native: false);
    }

    /// <summary>
    /// The Meitou UI's map: the same shapes, handed to the game's own map tab (<see cref="NativeMap"/>). The game sets its zoom limit in this call and reads the wheel after
    /// it, so the limit raised here holds for this frame's zoom step.
    /// </summary>
    static void AfterNative(object __instance, UiRect viewport, ref UiRect imageBounds, object icons, object labels) =>
        NativeMap.Draw(viewport, imageBounds, icons, labels, controls => Show(__instance, controls, native: true), Fail);

    static void Show(object __instance, List<UiControl> controls, bool native)
    {
        if (!Parts.Plan) return;
        if (failed) { PullBack(__instance, controls); return; }
        try
        {
            drawn = [];
            int image = controls.FindIndex(c => c.Name == "MapImage");
            // The game arranged the map this frame (it marks its image pickable and clips it to the panel) and set its own limit just before this.
            if (image < 0 || controls[image] is not { Pickable: true, Clip: { Width: > 0, Height: > 0 } viewport }
                || Hooks.MapView!.GetValue(__instance) is not UiMapView view) return;
            if (!Options.Current.TownPlan) { PullBack(__instance, controls); return; }
            float ui = Hooks.UiScaleOf(__instance);
            view.MaxZoom = TownPlan.DeepMaxZoom(viewport, ui);
            var bounds = controls[image].Bounds;
            float fade = TownPlan.Fade(bounds.Width / MapGeometry.Canvas, ui);
            if (fade <= 0 || Hooks.Get(Hooks.Session, __instance) is not WorldSession session
                || Hooks.MapTowns!.GetValue(__instance) is not Func<IReadOnlyList<TownSite>> mapTowns) return;
            var snapshot = session.CurrentSnapshot;
            var sites = mapTowns();
            var towns = new List<PlanTown>();
            for (int i = 0; i < sites.Count && i < snapshot.Towns.Count; i++)
            {
                var site = sites[i];
                bool shown = (snapshot.Towns[i] & TownKnowledge.Discovered) != 0 && site.Town.Type is not (TownType.NestMarker or TownType.Null);
                if (shown && site.Buildings.Count > 0 && NearPanel(bounds, viewport, site.Position)
                    && TownPlanTowns.Get(i, site.Buildings, snapshot.Ruins) is { } town)
                    towns.Add(town);
            }
            drawn = TownPlan.Draw(controls, image, viewport, bounds, towns, fade, ui, native);
            TownPlan.DrawPeople(controls, viewport, bounds, People(__instance, snapshot), fade, ui);
            TownPlan.DrawLegend(controls, viewport, drawn, fade, ui, native);
        }
        catch (Exception e) { Fail(e); }
    }

    /// <summary>The setting off or the part failed: a zoom deeper than the game's limit (which the game set this frame) goes back to it.</summary>
    static void PullBack(object ui, List<UiControl> controls)
    {
        try
        {
            int image = controls.FindIndex(c => c.Name == "MapImage");
            if (image >= 0 && controls[image] is { Pickable: true, Clip: { Width: > 0, Height: > 0 } viewport }
                && Hooks.MapView?.GetValue(ui) is UiMapView view && view.Zoom > view.MaxZoom)
                view.ZoomAt(viewport, new(viewport.X + viewport.Width / 2, viewport.Y + viewport.Height / 2), 1);
        }
        catch (Exception) { }       // already off; the next wheel step clamps anyway
    }

    /// <summary>
    /// Loaded quest people the spoiler and group settings show, except those with a pin (tracked or selected), at their drawn position.
    /// </summary>
    static List<TownPlan.Person> People(object ui, WorldSnapshot snapshot)
    {
        var people = new List<TownPlan.Person>();
        var snap = Tracker.Published;
        if (snap.Loaded.Count == 0 || CatalogStore.Current is not { } cat) return people;
        var pinned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in UiState.Current.Tracked(snap).Append(UiState.Current.Entry ?? ""))
            if (snap.Find(cat, entry) is { } e) pinned.Add(e.Subject);      // their pin shows them (turn-in points are pinned at the town)
        var drawnAt = Hooks.DrawnPositions(ui);
        var options = Options.Current;
        foreach (var c in snapshot.Characters)
            if (!c.IsPlayer && snap.Loaded.TryGetValue(c.Id, out var npc) && !pinned.Contains(npc.RecordId)
                && Outlines.Shown(cat, snap, npc.RecordId, options))
                people.Add(new(drawnAt(c), Palette.Of(npc.Group), $"{c.Name}\nQuest:\t{Labels.Singular(npc.Group)}", c.Id.ToString()));
        return people;
    }

    /// <summary>World units from a town's centre: more than any town's reach, so no town with buildings on the panel is culled.</summary>
    const float TownReach = 6000;

    /// <summary>A first cull before a town's plan is made: its centre within <see cref="TownReach"/> of the panel.</summary>
    static bool NearPanel(UiRect bounds, UiRect viewport, Vector3 at)
    {
        var c = MapGeometry.Screen(bounds, new(at.X, at.Z));
        float reach = TownReach * MapGeometry.PixelsPerUnit(bounds);
        return c.X + reach > viewport.X && c.X - reach < viewport.X + viewport.Width
            && c.Y + reach > viewport.Y && c.Y - reach < viewport.Y + viewport.Height;
    }

    static void Fail(Exception e)
    {
        if (failed) return;
        failed = true;
        QuestLogMod.Context?.LogError($"town plan off ({e.GetBaseException().Message})");
    }
}
