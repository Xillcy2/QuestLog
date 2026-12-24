using Meitou.Game.Host.Input;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog;

/// <summary>
/// The mod's settings as every part reads them: one object, replaced as a whole when a setting changes (<see cref="SettingsPage"/>, the game's
/// Settings &gt; Mod settings page).
/// </summary>
public sealed class Options
{
    public static volatile Options Current = new();

    public SpoilerMode Spoilers { get; set; } = SpoilerMode.Places;
    public bool ShowWorldButton { get; set; } = true;
    public bool MapPins { get; set; } = true;
    /// <summary>
    /// The town plan on the world map: zoom past the game's limit and discovered towns show their buildings (docs/town-plan-design.md).
    /// </summary>
    public bool TownPlan { get; set; } = true;
    public bool Outlines { get; set; } = true;
    public bool CarryLine { get; set; } = true;
    public bool DoneMessages { get; set; } = true;
    /// <summary>A message when a tracked person comes near your squad, and when a tracked bounty's target dies.</summary>
    public bool NearbyAlerts { get; set; } = true;
    /// <summary>
    /// How close to a place's edge one of the player's characters must come before the place is found (world units: 1500 is 150 m), or -1 to find
    /// places as Kenshi does (from up to 1.7 km, the camera counting too). See <see cref="Ui.CloseDiscovery"/>.
    /// </summary>
    public float DiscoverWithin { get; set; } = 1500;
    /// <summary>The key that opens the QUESTS tab ("U"), or "Off".</summary>
    public string OpenKey { get; set; } = "U";
    public List<string> Groups { get; set; } = [.. Enum.GetNames<QuestGroup>()];

    HashSet<QuestGroup>? shown;

    /// <summary>Whether the group is switched on (names compared without case; an unknown name is ignored).</summary>
    public bool Shows(QuestGroup g) =>
        (shown ??= Groups.Select(n => Enum.TryParse<QuestGroup>(n, ignoreCase: true, out var x) ? x : (QuestGroup?)null)
            .OfType<QuestGroup>().ToHashSet()).Contains(g);

    /// <summary>The open key, or null when it is off or not a key name.</summary>
    public Key? Hotkey => Enum.TryParse<Key>(OpenKey, ignoreCase: true, out var k) && OpenKey.Length == 1 ? k : null;

    /// <summary>The settings that differ from the defaults, as "name value".</summary>
    public IEnumerable<string> Changed()
    {
        var d = new Options();
        if (Spoilers != d.Spoilers) yield return $"spoilers {Spoilers}";
        foreach (var (name, now, then) in new[] { ("mapPins", MapPins, d.MapPins), ("townPlan", TownPlan, d.TownPlan), ("outlines", Outlines, d.Outlines),
            ("carryLine", CarryLine, d.CarryLine), ("doneMessages", DoneMessages, d.DoneMessages), ("nearbyAlerts", NearbyAlerts, d.NearbyAlerts) })
            if (now != then) yield return $"{name} {now}";
        if (DiscoverWithin != d.DiscoverWithin) yield return $"discoverWithin {DiscoverWithin.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        if (!string.Equals(OpenKey, d.OpenKey, StringComparison.OrdinalIgnoreCase)) yield return $"openKey {OpenKey}";
        foreach (var g in Enum.GetValues<QuestGroup>().Where(g => !Shows(g))) yield return $"{g} off";
    }
}
