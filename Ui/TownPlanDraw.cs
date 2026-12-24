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

    /// <summary>A shaded roof (tools/make_town_icons.py), its ridge along the box's own X or Y: along the longer side. And a building's soft shadow.</summary>
    const string RoofX = "QuestLogMap-roof-x.png", RoofY = "QuestLogMap-roof-y.png", ShadowPicture = "QuestLogMap-shadow.png";

    /// <summary>A role's badge: its icon on a dark disc ringed in the role's colour; null for a building with nothing to say.</summary>
    internal static string? Badge(PlanBuilding b) => b.Ruin ? null : b.Kind == PlanKind.Gate ? BadgeOf("gate")
        : b.Kind == PlanKind.House && RoleName(b.Role) is not null ? BadgeOf(b.Role.ToString().ToLowerInvariant()) : null;
    static string BadgeOf(string name) => $"QuestLogMap-{name}.png";

    /// <summary>Every picture the plan draws: with one missing from the mod folder the plan stays off (the game's painter throws on it).</summary>
    internal static IEnumerable<string> Pictures => Enum.GetValues<BuildingRole>().Where(role => RoleName(role) is not null)
        .Select(role => BadgeOf(role.ToString().ToLowerInvariant())).Concat([Picture, RoofX, RoofY, ShadowPicture, BadgeOf("gate")]);

    /// <summary>A badge's least and greatest size at 1080p; between them it follows its building.</summary>
    const float BadgeMin = 20, BadgeMax = 42;

    /// <summary>
    /// A loaded quest person for a dot: where (drawn position), the group colour, the tooltip, and a key that stays theirs (their character id).
    /// </summary>
    internal readonly record struct Person(Vector3 At, Vector4 Colour, string Tooltip, string Key);

    /// <summary>A building's control properties, made again only when the fade moves a 16th (window thread; docs/town-plan-design.md §8).</summary>
    sealed class Props { public int Step = -1; public IReadOnlyDictionary<string, string> Fill = null!, Edge = null!, Shadow = null!; }
    static readonly ConditionalWeakTable<PlanBuilding, Props> props = new();

    /// <summary>
    /// The plan's shapes, put right after the map image so the game's markers and labels and the pins draw over them, a badge on each building with a
    /// role and on standing gates; the game's icon of each drawn town faded and the painted map darkened by <paramref name="fade"/>. Only towns and buildings on the
    /// panel. Returns the buildings drawn (where a pin is: <see cref="PlaceAt"/>). Nothing changes at fade 0.
    /// <paramref name="native"/>: the Meitou UI's map draws its picture without the control's colour, so a dark sheet over it does the darkening.
    /// </summary>
    internal static List<PlanBuilding> Draw(List<UiControl> controls, int image, UiRect viewport, UiRect bounds, IEnumerable<PlanTown> towns,
        float fade, float ui, bool native = false)
    {
        var drawn = new List<PlanBuilding>();
        int step = (int)MathF.Round(fade * 16);
        if (step <= 0) return drawn;       // fully clear shapes would still take the hover and show tooltips over bare map
        float dim = 1 - 0.45f * fade, perUnit = MapGeometry.PixelsPerUnit(bounds), edge = 1.5f * ui;
        controls[image] = controls[image] with { Properties = With(controls[image].Properties, "Colour", Palette.Rgba(new(dim, dim, dim, 1))) };
        var shapes = new List<UiControl>();
        if (native)
            shapes.Add(Shape("questlog-plan-sheet", viewport, new Dictionary<string, string>
                { ["ImageTexture"] = Picture, ["Colour"] = Palette.Rgba(new(0, 0, 0, 1 - dim)) }, false, viewport));
        var roofs = new List<UiControl>();
        var badges = new List<(UiControl Control, Vector2 At, float Size)>();
        foreach (var town in towns)
        {
            var lo = Screen(bounds, town.Min);
            var hi = Screen(bounds, town.Max);
            if (!Overlaps(new(lo.X, lo.Y, hi.X - lo.X, hi.Y - lo.Y), viewport)) continue;
            FadeIcon(controls, "map-town-" + town.Index, 1 - fade);
            FadeIcon(controls, "map-town-" + town.Index + "-new", 1 - fade);
            RaiseLabel(controls, "map-town-" + town.Index + "-label", MathF.Max(lo.Y - 30 * ui, viewport.Y + 6 * ui), fade);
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
                {
                    // The shadow picture's solid part is 3/4 of it; every shadow lies under every roof.
                    float drop = 3 * ui, soft = MathF.Min(size.X, size.Y) * 0.12f + 3 * ui, sx = (size.X + soft) * 4 / 3, sy = (size.Y + soft) * 4 / 3;
                    shapes.Add(Shape($"questlog-plan-{b.Key}-shadow", new(c.X + drop - sx / 2, c.Y + drop - sy / 2, sx, sy), p.Shadow, false, viewport));
                    roofs.Add(Shape($"questlog-plan-{b.Key}-edge", new(box.X - edge, box.Y - edge, box.Width + 2 * edge, box.Height + 2 * edge),
                        p.Edge, false, viewport));
                }
                roofs.Add(Shape("questlog-plan-" + b.Key, box, p.Fill, b.Kind != PlanKind.Wall, viewport));
                if (Badge(b) is { } picture)
                {
                    float d = Math.Clamp(MathF.Min(size.X, size.Y) * 0.62f, BadgeMin * ui, BadgeMax * ui);
                    // A badge that would sit on another is left out: the first (the smaller kinds and larger houses come first) stays readable.
                    if (!badges.Any(o => Vector2.Distance(o.At, c) < (o.Size + d) * 0.42f))
                        badges.Add((Shape($"questlog-plan-{b.Key}-badge", new(c.X - d / 2, c.Y - d / 2, d, d), new Dictionary<string, string>
                            { ["ImageTexture"] = picture, ["Colour"] = Palette.Rgba(new(1, 1, 1, step / 16f)) }, false, viewport), c, d));
                }
                drawn.Add(b);
            }
        }
        controls.InsertRange(image + 1, shapes.Concat(roofs).Concat(badges.Select(b => b.Control)));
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
        var fill = new Dictionary<string, string> { ["ImageTexture"] = b.Kind is PlanKind.House or PlanKind.Gate && !b.Ruin
            ? b.Box.Size.X >= b.Box.Size.Y ? RoofX : RoofY : Picture, ["Colour"] = Palette.Rgba(colour) };
        if (b.Box.Angle != 0) fill["ImageAngle"] = b.Box.Angle.ToString(CultureInfo.InvariantCulture);
        if (b.Kind != PlanKind.Wall) { fill[UiTooltips.Type] = "4"; fill[UiTooltips.Data] = Tooltip(b); }
        var dark = new Dictionary<string, string> { ["ImageTexture"] = Picture,
            ["Colour"] = Palette.Rgba(new(0.08f, 0.07f, 0.06f, 0.9f * step / 16f)) };
        if (b.Box.Angle != 0) dark["ImageAngle"] = fill["ImageAngle"];
        var shadow = new Dictionary<string, string>(dark) { ["ImageTexture"] = ShadowPicture, ["Colour"] = Palette.Rgba(new(0, 0, 0, 0.6f * step / 16f)) };
        (p.Step, p.Fill, p.Edge, p.Shadow) = (step, fill, dark, shadow);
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

    /// <summary>The town's name (and its shadow) as the game labels it, moved up to <paramref name="y"/> with the fade: over the plan, not on it.</summary>
    static void RaiseLabel(List<UiControl> controls, string name, float y, float fade)
    {
        int i = controls.FindIndex(c => c.Name == name);
        if (i < 0) return;
        float up = (y - controls[i].Bounds.Y) * fade;
        for (int k = 0; k < controls.Count; k++)
            if (controls[k].Name.StartsWith(name, StringComparison.Ordinal))
                controls[k] = controls[k] with { Bounds = controls[k].Bounds with { Y = controls[k].Bounds.Y + up } };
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
    /// A key to the badges in the map's top-left corner: one row per role among the buildings drawn (and gates), over the game's markers and under
    /// the pins. Not pickable, so the map still pans under it.
    /// </summary>
    internal static void DrawLegend(List<UiControl> controls, UiRect viewport, IReadOnlyList<PlanBuilding> drawn, float fade, float ui,
        bool native = false)
    {
        if (fade <= 0 || drawn.Count == 0) return;
        int at = controls.FindLastIndex(c => c.Clip is { } clip && clip.Equals(viewport));
        if (at < 0) return;
        var rows = drawn.Where(b => !b.Ruin && b.Kind == PlanKind.House && RoleName(b.Role) is not null).DistinctBy(b => b.Role).OrderBy(b => b.Role)
            .Select(b => (Name: RoleName(b.Role)!, Picture: Badge(b)!)).ToList();
        if (drawn.FirstOrDefault(b => b.Kind == PlanKind.Gate && !b.Ruin) is { } gate) rows.Add(("Gate", Badge(gate)!));
        if (rows.Count == 0) return;
        float pad = 8 * ui, row = LegendRow * ui, badge = 20 * ui, width = LegendWidth * ui, line = MathF.Max(1, ui);
        var panel = new UiRect(viewport.X + pad, viewport.Y + pad, width, rows.Count * row + pad);
        UiControl Plate(string name, UiRect box, Vector4 colour) =>
            Shape(name, box, new Dictionary<string, string> { ["ImageTexture"] = Picture, ["Colour"] = Palette.Rgba(colour) }, false, viewport);
        var legend = new List<UiControl>
        {
            Plate("questlog-legend-rim", new(panel.X - line, panel.Y - line, panel.Width + 2 * line, panel.Height + 2 * line), new(0.45f, 0.39f, 0.3f, 0.8f * fade)),
            Plate("questlog-legend", panel, new(0.08f, 0.07f, 0.06f, 0.92f * fade)),
        };
        for (int i = 0; i < rows.Count; i++)
        {
            float y = panel.Y + pad / 2 + i * row;
            var (name, picture) = rows[i];
            legend.Add(Shape($"questlog-legend-{i}", new(panel.X + pad, y + (row - badge) / 2, badge, badge),
                new Dictionary<string, string> { ["ImageTexture"] = picture, ["Colour"] = Palette.Rgba(new(1, 1, 1, fade)) }, false, viewport));
            var text = new Dictionary<string, string> { ["FontName"] = "Kenshi_StandardFont_Medium", ["TextAlign"] = "Left VCenter" };
            // The Meitou UI's map centres every label at the top of its box: a box about as wide as the text starts it beside the badge.
            float left = panel.X + pad + badge + pad;
            var box = native ? new UiRect(left, y + 4 * ui, NativeWidth(name) * ui, row) : new UiRect(left, y, panel.X + width - left, row);
            legend.Add(new($"questlog-legend-{i}-label", "TextBox", box,
                name, "", "", true, text, default, Palette.Ink with { W = fade }, Pickable: false, TextScale: ui, Clip: viewport));
        }
        controls.InsertRange(at + 1, legend);
    }

    /// <summary>The key's row height and width at 1080p.</summary>
    const float LegendRow = 24, LegendWidth = 196;

    /// <summary>About how wide <paramref name="text"/> is in the Meitou UI map's 12 px label font, at 1080p.</summary>
    static float NativeWidth(string text) =>
        text.Sum(ch => ch switch { ' ' or 'i' or 'l' or 'I' or '.' => 3.2f, 'r' or 't' or 'f' or 'j' => 4.6f, 'm' or 'w' or 'M' or 'W' => 10.2f, _ => char.IsUpper(ch) ? 7.6f : 7.1f });
}
