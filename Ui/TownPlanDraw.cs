using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Meitou.Data.Ui;
using Meitou.Data.World;
using Meitou.Game.Ui;
using QuestLog.Data;
namespace QuestLog.Ui;

static partial class TownPlan
{
    /// <summary>
    /// One town's plan: its buildings that have a shape and are drawn, in drawing order (by kind, the larger first within a kind, so a big house
    /// never covers a small shop), and the world box round them; null when
    /// none. <paramref name="shape"/> gives a record's box in its own space ((true, null): none, not drawn; (false, _): still being read, then
    /// <paramref name="complete"/> is false and the town is built again next frame). A building with no full placement turns by its yaw alone.
    /// </summary>
    internal static PlanTown? Build(int index, IReadOnlyList<TownBuilding> buildings,
        Func<string, (bool Ready, (Vector2 Min, Vector2 Max)? Box)> shape,
        Func<string, BuildingRole> role, Func<TownBuilding, bool> ruin, out bool complete)
    {
        complete = true;
        var list = new List<PlanBuilding>();
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        for (int i = 0; i < buildings.Count; i++)
        {
            var b = buildings[i];
            var (ready, local) = shape(b.BuildingId);
            if (!ready) { complete = false; continue; }
            if (local is not { } l) continue;
            var kind = KindOf(b.IsGate || b.Function == TownBuildings.GateFunction, b.IsWall, b.HasInterior);
            var rotation = b.Resolved is { } r ? r.Placement.Rotation : Quaternion.CreateFromAxisAngle(Vector3.UnitY, b.Yaw);
            var box = BoxOf(l.Min, l.Max, b.Position, rotation);
            if (!Drawn(kind, box.Size)) continue;
            list.Add(new(b.Key, kind, role(b.Key), b.Name, box, ruin(b)));
            foreach (var c in Corners(box)) { min = Vector2.Min(min, c); max = Vector2.Max(max, c); }
        }
        return list.Count == 0 ? null : new(index, min, max, [.. list.OrderBy(x => (int)x.Kind).ThenByDescending(x => x.Box.Size.X * x.Box.Size.Y)]);
    }

    /// <summary>The white picture shipped in the mod folder (tools/make_town_picture.py), stretched, turned and tinted for every shape.</summary>
    internal const string Picture = "QuestLogTownMap.png";

    /// <summary>
    /// A loaded quest person for a dot: where (drawn position), the group colour, the tooltip, and a key that stays theirs (their character id).
    /// </summary>
    internal readonly record struct Person(Vector3 At, Vector4 Colour, string Tooltip, string Key);

    /// <summary>A building's control properties, made again only when the fade moves a 16th (window thread; docs/town-plan-design.md §8).</summary>
    sealed class Props { public int Step = -1; public IReadOnlyDictionary<string, string> Fill = null!, Edge = null!; }
    static readonly ConditionalWeakTable<PlanBuilding, Props> props = new();

    /// <summary>
    /// The plan's shapes, put right after the map image so the game's markers and labels and the pins draw over them, plus a "Gate" label on standing
    /// gates; the game's icon of each drawn town faded and the painted map darkened by <paramref name="fade"/>. Only towns and buildings on the
    /// panel. Returns the buildings drawn (where a pin is: <see cref="PlaceAt"/>). Nothing changes at fade 0.
    /// </summary>
    internal static List<PlanBuilding> Draw(List<UiControl> controls, int image, UiRect viewport, UiRect bounds, IEnumerable<PlanTown> towns,
        float fade, float ui)
    {
        var drawn = new List<PlanBuilding>();
        int step = (int)MathF.Round(fade * 16);
        if (step <= 0) return drawn;       // fully clear shapes would still take the hover and show tooltips over bare map
        float dim = 1 - 0.45f * fade, perUnit = MapGeometry.PixelsPerUnit(bounds), edge = 1.5f * ui;
        controls[image] = controls[image] with { Properties = With(controls[image].Properties, "Colour", Palette.Rgba(new(dim, dim, dim, 1))) };
        var shapes = new List<UiControl>();
        var labels = new List<UiControl>();
        foreach (var town in towns)
        {
            var lo = Screen(bounds, town.Min);
            var hi = Screen(bounds, town.Max);
            if (!Overlaps(new(lo.X, lo.Y, hi.X - lo.X, hi.Y - lo.Y), viewport)) continue;
            FadeIcon(controls, "map-town-" + town.Index, 1 - 0.75f * fade);
            FadeIcon(controls, "map-town-" + town.Index + "-new", 1 - 0.75f * fade);
            foreach (var b in town.Buildings)
            {
                var size = b.Box.Size * perUnit;
                if (MathF.Max(size.X, size.Y) < 2) continue;
                var c = Screen(bounds, b.Box.Centre);
                float reach = size.Length() / 2;
                if (!Overlaps(new(c.X - reach, c.Y - reach, 2 * reach, 2 * reach), viewport)) continue;
                var p = PropsOf(b, step);
                var box = new UiRect(c.X - size.X / 2, c.Y - size.Y / 2, size.X, size.Y);
                if (b.Kind is PlanKind.House or PlanKind.Gate && !b.Ruin)
                    shapes.Add(Shape($"questlog-plan-{b.Key}-edge", new(box.X - edge, box.Y - edge, box.Width + 2 * edge, box.Height + 2 * edge),
                        p.Edge, false, viewport));
                shapes.Add(Shape("questlog-plan-" + b.Key, box, p.Fill, b.Kind != PlanKind.Wall, viewport));
                if (b.Kind == PlanKind.Gate && !b.Ruin) GateLabel(labels, $"questlog-plan-{b.Key}-label", c, size, b.Box.Angle, fade, ui, viewport);
                drawn.Add(b);
            }
        }
        controls.InsertRange(image + 1, shapes.Concat(labels));
        return drawn;
    }

    /// <summary>
    /// Loaded quest people as small dots in their group colour on a dark edge, after the last control clipped to the map (over the game's markers,
    /// under the pins and buttons).
    /// </summary>
    internal static void DrawPeople(List<UiControl> controls, UiRect viewport, UiRect bounds, IEnumerable<Person> people, float fade, float ui)
    {
        if (fade <= 0) return;
        int at = controls.FindLastIndex(c => c.Clip is { } clip && clip.Equals(viewport));
        if (at < 0) return;
        float size = 18 * ui, edge = 23 * ui;
        var dots = new List<UiControl>();
        foreach (var person in people)
        {
            var c = Screen(bounds, new(person.At.X, person.At.Z));
            if (!viewport.Contains(c.X, c.Y)) continue;
            var colour = person.Colour;
            colour.W *= fade;
            dots.Add(Dot($"questlog-person-{person.Key}-edge", new(c.X - edge / 2, c.Y - edge / 2, edge, edge), new(0, 0, 0, 0.85f * fade),
                null, viewport));
            dots.Add(Dot($"questlog-person-{person.Key}", new(c.X - size / 2, c.Y - size / 2, size, size), colour, person.Tooltip, viewport));
        }
        controls.InsertRange(at + 1, dots);
    }

    /// <summary>Where a world X/Z point is among the drawn buildings: the smallest house or gate holding it ("in the bar"); null when none.</summary>
    internal static string? PlaceAt(IEnumerable<PlanBuilding> drawn, Vector2 at)
    {
        PlanBuilding? best = null;
        foreach (var b in drawn)
            if (b.Kind is PlanKind.House or PlanKind.Gate && Inside(b.Box, at)
                && (best is null || b.Box.Size.X * b.Box.Size.Y < best.Box.Size.X * best.Box.Size.Y))
                best = b;
        return best is null ? null : PlaceLabel(best);
    }

    static Props PropsOf(PlanBuilding b, int step)
    {
        var p = props.GetValue(b, _ => new Props());
        if (p.Step == step) return p;
        var colour = Colour(b);
        colour.W *= step / 16f;
        var fill = new Dictionary<string, string> { ["ImageTexture"] = Picture, ["Colour"] = Palette.Rgba(colour) };
        if (b.Box.Angle != 0) fill["ImageAngle"] = b.Box.Angle.ToString(CultureInfo.InvariantCulture);
        if (b.Kind != PlanKind.Wall) { fill[UiTooltips.Type] = "4"; fill[UiTooltips.Data] = Tooltip(b); }
        var dark = new Dictionary<string, string> { ["ImageTexture"] = Picture,
            ["Colour"] = Palette.Rgba(new(0.08f, 0.07f, 0.06f, 0.9f * step / 16f)) };
        if (b.Box.Angle != 0) dark["ImageAngle"] = fill["ImageAngle"];
        (p.Step, p.Fill, p.Edge) = (step, fill, dark);
        return p;
    }

    static UiControl Shape(string name, UiRect box, IReadOnlyDictionary<string, string> properties, bool pickable, UiRect clip) =>
        new(name, "ImageBox", box, "", "", "", true, properties, default, Pickable: pickable, Clip: clip);

    static UiControl Dot(string name, UiRect box, Vector4 colour, string? tooltip, UiRect clip)
    {
        var p = new Dictionary<string, string>
        {
            ["ImageResource"] = "Kenshi_MapMarkers", ["ImageGroup"] = "Character", ["ImageName"] = "Character", ["Colour"] = Palette.Rgba(colour),
        };
        if (tooltip is not null) { p[UiTooltips.Type] = "4"; p[UiTooltips.Data] = tooltip; }
        return new(name, "ImageBox", box, "", "", "", true, p, default, Pickable: tooltip is not null, Clip: clip);
    }

    /// <summary>
    /// The label row's height, and the least short side (screen px) of a gate that holds its label inside: "Gate" is ~35 x 16 px, so it fits turned
    /// any way.
    /// </summary>
    const float LabelHeight = 22, GateHoldsLabel = 40;

    /// <summary>
    /// A standing gate's "Gate": inside the gate in dark text when the gate is big enough on screen (the mockups), else just above its turned box in
    /// white with the game's black shadow, as the game labels places (white text on the white gate could not be read).
    /// </summary>
    static void GateLabel(List<UiControl> list, string name, Vector2 centre, Vector2 size, float angle, float fade, float ui, UiRect clip)
    {
        if (MathF.Min(size.X, size.Y) >= GateHoldsLabel * ui)
        {
            AddLabel(list, name, "Gate", new(centre.X, centre.Y - LabelHeight * ui / 2), new(0.12f, 0.11f, 0.1f, fade), null, ui, clip);
            return;
        }
        float halfHeight = size.X / 2 * MathF.Abs(MathF.Sin(angle)) + size.Y / 2 * MathF.Abs(MathF.Cos(angle));
        AddLabel(list, name, "Gate", new(centre.X, centre.Y - halfHeight - (LabelHeight + 2) * ui), new(0.95f, 0.95f, 0.95f, fade),
            new(0, 0, 0, fade), ui, clip);
    }

    /// <summary>
    /// A label as the game labels map places: the text, and (when <paramref name="shadow"/> is given) the same text in it a pixel down and right
    /// under it.
    /// </summary>
    static void AddLabel(List<UiControl> list, string name, string text, Vector2 topCentre, Vector4 colour, Vector4? shadow, float ui, UiRect clip)
    {
        float width = 200 * ui, height = LabelHeight * ui;
        var p = new Dictionary<string, string> { ["FontName"] = "Kenshi_StandardFont_Medium", ["TextAlign"] = "HCenter Top" };
        var box = new UiRect(topCentre.X - width / 2, topCentre.Y, width, height);
        if (shadow is { } dark)
            list.Add(new(name + "-shadow", "TextBox", box with { X = box.X + 1, Y = box.Y + 1 }, text, "", "", true, p, default, dark,
                Pickable: false, TextScale: ui, Clip: clip));
        list.Add(new(name, "TextBox", box, text, "", "", true, p, default, colour, Pickable: false, TextScale: ui, Clip: clip));
    }

    /// <summary>The game's icon of a town, fainter by <paramref name="factor"/>; left as it is when its colour can't be read (one bad value must not
    /// switch the plan off).</summary>
    static void FadeIcon(List<UiControl> controls, string name, float factor)
    {
        int i = controls.FindIndex(c => c.Name == name);
        if (i < 0) return;
        var props = controls[i].Properties;
        if ((props.TryGetValue("Colour", out var text) ? Palette.ParseRgba(text) : Vector4.One) is not { } colour) return;
        colour.W *= factor;
        controls[i] = controls[i] with { Properties = With(props, "Colour", Palette.Rgba(colour)) };
    }

    static bool Overlaps(UiRect a, UiRect b) => a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    static IReadOnlyDictionary<string, string> With(IReadOnlyDictionary<string, string> properties, string key, string value) =>
        new Dictionary<string, string>(properties) { [key] = value };

    /// <summary>
    /// A key to the colours in the map's top-left corner: one row per role among the buildings drawn (and ruins), over the game's markers and under
    /// the pins. Not pickable, so the map still pans under it.
    /// </summary>
    internal static void DrawLegend(List<UiControl> controls, UiRect viewport, IReadOnlyList<PlanBuilding> drawn, float fade, float ui)
    {
        if (fade <= 0 || drawn.Count == 0) return;
        int at = controls.FindLastIndex(c => c.Clip is { } clip && clip.Equals(viewport));
        if (at < 0) return;
        var rows = drawn.Where(b => !b.Ruin && b.Kind == PlanKind.House && RoleName(b.Role) is not null).Select(b => b.Role).Distinct().Order()
            .Select(role => (RoleName(role)!, Colour(new PlanBuilding("", PlanKind.House, role, "", default, false)))).ToList();
        if (drawn.Any(b => b.Kind == PlanKind.Gate && !b.Ruin)) rows.Add(("Gate", GateColour));
        if (drawn.Any(b => b.Ruin)) rows.Add(("Ruin", Colour(new PlanBuilding("", PlanKind.House, BuildingRole.None, "", default, true))));
        if (rows.Count == 0) return;
        float pad = 8 * ui, row = LegendRow * ui, swatch = 12 * ui, width = LegendWidth * ui;
        var legend = new List<UiControl>
        {
            Shape("questlog-legend", new(viewport.X + pad, viewport.Y + pad, width, rows.Count * row + pad), new Dictionary<string, string>
                { ["ImageTexture"] = Picture, ["Colour"] = Palette.Rgba(new(0.08f, 0.07f, 0.06f, 0.75f * fade)) }, false, viewport),
        };
        for (int i = 0; i < rows.Count; i++)
        {
            float y = viewport.Y + pad + pad / 2 + i * row;
            var (name, colour) = rows[i];
            legend.Add(Shape($"questlog-legend-{i}", new(viewport.X + 2 * pad, y + (row - swatch) / 2, swatch, swatch),
                // opaque: a ruin's faint brown must show
                new Dictionary<string, string> { ["ImageTexture"] = Picture, ["Colour"] = Palette.Rgba(colour with { W = fade }) }, false, viewport));
            var text = new Dictionary<string, string> { ["FontName"] = "Kenshi_StandardFont_Medium", ["TextAlign"] = "Left VCenter" };
            legend.Add(new($"questlog-legend-{i}-label", "TextBox", new(viewport.X + 3 * pad + swatch, y, width - 3 * pad - swatch, row),
                name, "", "", true, text, default, Palette.Ink with { W = fade }, Pickable: false, TextScale: ui, Clip: viewport));
        }
        controls.InsertRange(at + 1, legend);
    }

    /// <summary>The key's row height and width at 1080p.</summary>
    const float LegendRow = 20, LegendWidth = 190;
}
