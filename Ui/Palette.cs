using System.Globalization;
using System.Numerics;
using QuestLog.Data;
namespace QuestLog.Ui;

/// <summary>
/// The colours the parts share, so a group looks the same in the tab, on a map pin, in an Alt outline and as a person's dot: storylines and
/// faction tasks gold, bounties red, turn-ins green, recruits blue, maps grey (at most 4 outline colours: each is one more mask pass).
/// The town plan's building colours are its own (<see cref="TownPlan"/>).
/// </summary>
static class Palette
{
    public static readonly Vector4 Gold = new(0.91f, 0.76f, 0.30f, 1);
    public static readonly Vector4 Red = new(0.90f, 0.32f, 0.22f, 1);
    public static readonly Vector4 Green = new(0.36f, 0.71f, 0.45f, 1);
    public static readonly Vector4 Blue = new(0.45f, 0.65f, 0.95f, 1);
    public static readonly Vector4 Grey = new(0.75f, 0.75f, 0.75f, 1);
    /// <summary>Text on the dark description panel: the main colour, and the quieter one for labels and finished entries.</summary>
    public static readonly Vector4 Ink = new(0.93f, 0.89f, 0.80f, 1);
    public static readonly Vector4 Muted = new(0.66f, 0.62f, 0.55f, 1);
    /// <summary>A step of a task: done green, open gold, later the muted grey (description panel).</summary>
    public static readonly Vector4 StepDone = new(0.52f, 0.80f, 0.50f, 1), StepOpen = new(0.95f, 0.78f, 0.36f, 1);

    // The lists are light parchment with near-black text (Kenshi_ListBoxItem), and the game draws a selected row in light grey
    // (0.63 0.60 0.58): these are made for that ground, and none of them is that grey, so a finished row never looks selected.
    /// <summary>A list's secondary text (the place after a tracked entry's name).</summary>
    public static readonly Vector4 ListNote = new(0.38f, 0.31f, 0.24f, 1);
    /// <summary>A finished or unavailable row: faded, but darker than the selected row's grey.</summary>
    public static readonly Vector4 ListFaded = new(0.16f, 0.13f, 0.11f, 1);
    /// <summary>The selected row's name: a deep red, so the selection shows (the game's own selection is a faint grey).</summary>
    public static readonly Vector4 ListSelected = new(0.32f, 0.075f, 0.03f, 1);
    /// <summary>A tracked entry's name and its "*" in the ENTRIES list: a dark olive gold, far from the selection's red.</summary>
    public static readonly Vector4 ListTracked = new(0.40f, 0.33f, 0.02f, 1);

    public static Vector4 Of(QuestGroup g) => g switch
    {
        QuestGroup.Storylines or QuestGroup.Factions => Gold,
        QuestGroup.Bounties => Red,
        QuestGroup.TurnIns => Green,
        QuestGroup.Recruits => Blue,
        _ => Grey,
    };

    /// <summary>A colour tag for game text ("#e8c24d"); the text after it takes the colour.</summary>
    public static string Tag(Vector4 c) =>
        "#" + string.Concat(new[] { c.X, c.Y, c.Z }
            .Select(v => ((int)MathF.Round(Math.Clamp(v, 0, 1) * 255)).ToString("x2", CultureInfo.InvariantCulture)));

    /// <summary>A text colour property ("r g b").</summary>
    public static string Rgb(Vector4 c) => FormattableString.Invariant($"{c.X} {c.Y} {c.Z}");

    /// <summary>A control's "Colour" property ("r g b a").</summary>
    public static string Rgba(Vector4 c) => FormattableString.Invariant($"{c.X} {c.Y} {c.Z} {c.W}");

    /// <summary>A control's "Colour" property read back; null when it is not three or four numbers (three: opaque).</summary>
    public static Vector4? ParseRgba(string? text)
    {
        var parts = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is not (3 or 4)) return null;
        var v = new float[4];
        v[3] = 1;
        for (int i = 0; i < parts.Length; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return null;
        return new(v[0], v[1], v[2], v[3]);
    }
}

/// <summary>Where a world point is on the map (PlayerInterface.Map.cs): the map spans 2 x <see cref="Extent"/> in world X and Z, world (0, 0) at its
/// centre, +X right and +Z down; its canvas is <see cref="Canvas"/> pixels across.</summary>
static class MapGeometry
{
    internal const float Extent = 147456, Canvas = 4096;

    /// <summary>A world X/Z point as 0..1 across the map.</summary>
    internal static Vector2 Normal(Vector2 xz) => new((xz.X + Extent) / (2 * Extent), (xz.Y + Extent) / (2 * Extent));

    internal static Vector2 Normal(Vector3 world) => Normal(new Vector2(world.X, world.Z));

    /// <summary>A world X/Z point on screen, for the map image drawn at <paramref name="bounds"/>.</summary>
    internal static Vector2 Screen(Meitou.Data.Ui.UiRect bounds, Vector2 xz)
    {
        var n = Normal(xz);
        return new(bounds.X + n.X * bounds.Width, bounds.Y + n.Y * bounds.Height);
    }

    /// <summary>Screen pixels per world unit for the map image drawn at <paramref name="bounds"/>.</summary>
    internal static float PixelsPerUnit(Meitou.Data.Ui.UiRect bounds) => bounds.Width / (2 * Extent);
}
