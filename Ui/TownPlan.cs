using System.Numerics;
using Meitou.Data.Ui;
using QuestLog.Data;
namespace QuestLog.Ui;

/// <summary>
/// A building's shape on the map: the box round its collision outline in world X/Z (centre, width along the building's own X, depth along its own Z),
/// turned by <see cref="Angle"/> radians clockwise as the map shows it (+X right, +Z down), as the game's <c>ImageAngle</c> turns a picture
/// (DebugOverlay.ImageRotated: x cos - y sin, x sin + y cos about the box centre).
/// </summary>
internal readonly record struct PlanBox(Vector2 Centre, Vector2 Size, float Angle);

/// <summary>What a building is on the plan; also the drawing order (later kinds over earlier ones).</summary>
internal enum PlanKind { Other, Wall, House, Gate }

/// <summary>One building as the plan draws it (docs/town-plan-design.md §3-4). <paramref name="Key"/> is <c>TownBuilding.Key</c>.</summary>
internal sealed record PlanBuilding(string Key, PlanKind Kind, BuildingRole Role, string Name, PlanBox Box, bool Ruin);

/// <summary>One town's plan: its town index (the map's town list), the world box round its buildings, its buildings in drawing order.</summary>
internal sealed record PlanTown(int Index, Vector2 Min, Vector2 Max, IReadOnlyList<PlanBuilding> Buildings);

/// <summary>The town plan on the world map (docs/town-plan-design.md). Everything in this class is pure and tested offline.</summary>
static partial class TownPlan
{
    /// <summary>
    /// The game's deepest scale per UI scale (screen px per canvas px, docs/game/ui-screens.md "Map"), and how much deeper the plan lets you go.
    /// </summary>
    internal const float GameMax = 1.5f, DeepFactor = 10;
    /// <summary>The plan fades in from this many times the game's deepest zoom, and is fully shown at the second.</summary>
    internal const float FadeFrom = 2, FadeTo = 4;
    /// <summary>The game's wheel step (scale per notch), and the factor one notch zooms by past the game's limit.</summary>
    internal const float WheelNotch = 0.075f, NotchFactor = 1.25f;

    /// <summary>How far the plan is shown, 0..1, at map scale <paramref name="scale"/> (screen px per canvas px).</summary>
    internal static float Fade(float scale, float ui) => Math.Clamp((scale / (GameMax * ui) - FadeFrom) / (FadeTo - FadeFrom), 0, 1);

    /// <summary>
    /// The map view's zoom limit for the plan: <see cref="DeepFactor"/> x the game's (zoom 1 fits the whole map in the viewport's shorter side).
    /// </summary>
    internal static float DeepMaxZoom(UiRect viewport, float ui) =>
        DeepFactor * GameMax * ui * MapGeometry.Canvas / Math.Min(viewport.Width, viewport.Height);

    /// <summary>
    /// The scale a zoom step goes to. The game adds <see cref="WheelNotch"/> per wheel notch and its least scale per button press, fine up to its own
    /// limit (<paramref name="limit"/>); past it the same step multiplies by <see cref="NotchFactor"/> per notch's worth, so the 10 x range takes
    /// about 10 notches.
    /// Crossing the limit either way lands on it first.
    /// </summary>
    internal static float ZoomStep(float current, float requested, float limit)
    {
        const float near = 1e-4f;
        if (requested > current)
            return current < limit - near ? Math.Min(requested, limit) : current * MathF.Pow(NotchFactor, (requested - current) / WheelNotch);
        if (requested < current)
            return current <= limit + near ? requested : Math.Max(limit, current * MathF.Pow(NotchFactor, (requested - current) / WheelNotch));
        return requested;
    }

    /// <summary>
    /// Buildings that are neither houses, walls nor gates are drawn only from this size (world units, longest side): stalls and towers, not stools.
    /// </summary>
    internal const float MinOtherSize = 90;

    internal static PlanKind KindOf(bool gate, bool wall, bool house) =>
        gate ? PlanKind.Gate : wall ? PlanKind.Wall : house ? PlanKind.House : PlanKind.Other;

    internal static bool Drawn(PlanKind kind, Vector2 size) => kind != PlanKind.Other || MathF.Max(size.X, size.Y) >= MinOtherSize;

    internal static string? RoleName(BuildingRole role) => role switch
    {
        BuildingRole.Bar => "Bar", BuildingRole.Weapons => "Weapon shop", BuildingRole.Armour => "Armour shop",
        BuildingRole.General => "General store", BuildingRole.Food => "Food shop", BuildingRole.Drugs => "Drink and drug shop",
        BuildingRole.Robotics => "Robotics shop", BuildingRole.Medical => "Medical shop", BuildingRole.Books => "Book and blueprint shop",
        BuildingRole.Headquarters => "Headquarters", BuildingRole.Barracks => "Barracks", _ => null,
    };

    /// <summary>A plain roof, which every role's colour is toned toward, and how much of the role's strength its roof keeps: the badge says what it
    /// is, the roof only hints.</summary>
    static readonly Vector3 Roof = new(0.56f, 0.51f, 0.45f);
    internal const float RoofTint = 0.5f;
    /// <summary>
    /// TownColours' default colour per role (its "Vivid" table), toned toward the ground so people markers stand out (owner: muted).
    /// </summary>
    static readonly Dictionary<BuildingRole, Vector3> RoleColours = new()
    {
        [BuildingRole.Bar] = new(1f, 0.55f, 0.05f), [BuildingRole.Weapons] = new(1f, 0.12f, 0.08f), [BuildingRole.Armour] = new(0.15f, 0.4f, 1f),
        [BuildingRole.General] = new(1f, 1f, 0f), [BuildingRole.Food] = new(0.25f, 1f, 0.15f), [BuildingRole.Drugs] = new(1f, 0.3f, 0.7f),
        [BuildingRole.Robotics] = new(0f, 0.9f, 0.9f), [BuildingRole.Medical] = new(1f, 1f, 1f), [BuildingRole.Books] = new(0.7f, 0.2f, 1f),
        [BuildingRole.Headquarters] = new(1f, 0.8f, 0f), [BuildingRole.Barracks] = new(0.45f, 0.55f, 0.75f),
    };

    /// <summary>
    /// How much of its TownColours colour a role keeps (the rest is the ground's): the common roles quiet, so the rare useful ones stand out.
    /// Counted on the owner's 730-mod load order (1,200 buildings with a role): General 372, Barracks 294, Bar 241, Headquarters 109, Armour 105,
    /// Weapons 38, Food 16, Robotics 8, Books 7, Medical 6, Drugs 4. The hues stay TownColours' (owner decision), so the map matches the tinted
    /// towns.
    /// </summary>
    static readonly Dictionary<BuildingRole, float> Strength = new()
    {
        [BuildingRole.General] = 0.3f, [BuildingRole.Barracks] = 0.45f, [BuildingRole.Bar] = 0.55f, [BuildingRole.Headquarters] = 0.55f,
        [BuildingRole.Armour] = 0.55f, [BuildingRole.Weapons] = 0.6f, [BuildingRole.Food] = 0.75f, [BuildingRole.Robotics] = 0.75f,
        [BuildingRole.Books] = 0.75f, [BuildingRole.Medical] = 0.75f, [BuildingRole.Drugs] = 0.75f,
    };

    /// <summary>A gate: the walls' stone, a little paler.</summary>
    static readonly Vector4 GateColour = new(0.68f, 0.68f, 0.67f, 1);

    /// <summary>A building's fill colour at full fade.</summary>
    internal static Vector4 Colour(PlanBuilding b)
    {
        if (b.Ruin) return new(0.35f, 0.31f, 0.27f, 0.6f);
        if (b.Kind == PlanKind.Gate) return GateColour;
        if (b.Kind == PlanKind.Wall) return new(0.54f, 0.54f, 0.53f, 1);
        if (RoleColours.TryGetValue(b.Role, out var vivid))
        {
            float keep = Strength.GetValueOrDefault(b.Role, 0.55f) * RoofTint;
            return new(vivid * keep + Roof * (1 - keep), 1);
        }
        return b.Kind == PlanKind.House ? new(Roof, 1) : new(0.6f, 0.56f, 0.5f, 0.3f);
    }

    /// <summary>The map tooltip (type 4: a title line, then "label\tvalue" rows).</summary>
    internal static string Tooltip(PlanBuilding b)
    {
        string title = b.Kind == PlanKind.Gate ? "Gate" : RoleName(b.Role) ?? b.Name;
        string text = title == b.Name ? title : $"{title}\nBuilding:\t{b.Name}";
        return b.Ruin ? text + "\nState:\tRuin" : text;
    }

    /// <summary>Where someone inside the building is, for a pin's label ("in the bar"); null for walls and other buildings.</summary>
    internal static string? PlaceLabel(PlanBuilding b) => b.Kind switch
    {
        PlanKind.Gate => "at the gate",
        PlanKind.House => "in the " + (RoleName(b.Role) ?? RecordNames.Clean(b.Name)).ToLowerInvariant(),
        _ => null,
    };

    /// <summary>
    /// The box of a building whose outline spans <paramref name="localMin"/>..<paramref name="localMax"/> in its own X/Z, placed as the game places
    /// it.
    /// </summary>
    internal static PlanBox BoxOf(Vector2 localMin, Vector2 localMax, Vector3 position, Quaternion rotation)
    {
        var q = rotation.LengthSquared() < 1e-12f ? Quaternion.Identity : Quaternion.Normalize(rotation);
        var middle = (localMin + localMax) / 2;
        var offset = Vector3.Transform(new Vector3(middle.X, 0, middle.Y), q);
        var axis = Vector3.Transform(Vector3.UnitX, q);
        return new(new(position.X + offset.X, position.Z + offset.Z), localMax - localMin, MathF.Atan2(axis.Z, axis.X));
    }

    /// <summary>The box's four corners in world X/Z.</summary>
    internal static Vector2[] Corners(PlanBox b)
    {
        float c = MathF.Cos(b.Angle), s = MathF.Sin(b.Angle), w = b.Size.X / 2, d = b.Size.Y / 2;
        Vector2 At(float u, float v) => b.Centre + new Vector2(u * c - v * s, u * s + v * c);
        return [At(-w, -d), At(w, -d), At(w, d), At(-w, d)];
    }

    /// <summary>Whether a world X/Z point is inside the box.</summary>
    internal static bool Inside(PlanBox b, Vector2 point)
    {
        var d = point - b.Centre;
        float c = MathF.Cos(b.Angle), s = MathF.Sin(b.Angle);
        float u = d.X * c + d.Y * s, v = -d.X * s + d.Y * c;
        return MathF.Abs(u) <= b.Size.X / 2 && MathF.Abs(v) <= b.Size.Y / 2;
    }

    /// <summary>A world X/Z point on screen, for the map image drawn at <paramref name="bounds"/>.</summary>
    internal static Vector2 Screen(UiRect bounds, Vector2 world) => MapGeometry.Screen(bounds, world);
}
