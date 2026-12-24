using Meitou.Modding;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog;

/// <summary>
/// QuestLog's group on the game's Settings &gt; Mod settings page (<c>ModContext.AddSettings</c>). The game sets these properties on the window thread
/// (also while paused) and keeps the player's values in meitou.user.json; each change is copied into <see cref="Options.Current"/> at once, which is
/// what every part reads. The property names are the saved keys: rename one and its saved value is lost.
/// </summary>
public sealed class SettingsPage
{
    internal static readonly string[] SpoilerChoices = ["Places I've found", "People I've met", "Everything"];
    internal static readonly string[] KeyChoices = ["U", "O", "P", "G", "N", "Off"];
    internal static readonly string[] DiscoverChoices = ["Within 150 m", "Within 50 m", "Within 300 m", "As in Kenshi (up to 1.7 km)"];
    /// <summary>What each of <see cref="DiscoverChoices"/> is in world units (-1: as Kenshi does).</summary>
    internal static readonly float[] DiscoverUnits = [1500, 500, 3000, -1];

    [Setting("Show entries", Options = ["Places I've found", "People I've met", "Everything"],
        Hint = "Places: once its home town is found. People: once you talked to them or were within 30 m. Map pins follow the same setting.")]
    public string Spoilers { get; set; } = SpoilerChoices[0];

    [Setting("Open key", Options = ["U", "O", "P", "G", "N", "Off"],
        Hint = "Opens the QUESTS tab, and closes it again. A key you bound to a game action stays the game's.")]
    public string OpenKey { get; set; } = "U";

    [Setting("Show QUESTS button on world view", Hint = "When the Overview tab is unavailable, use the open key instead. Keep a key enabled for access.")]
    public bool ShowWorldButton { get; set; } = true;

    [Setting("Map pins", Hint = "Tracked entries and the selected one on the world map. A tracked bounty also pins its 3 nearest turn-in points.")]
    public bool MapPins { get; set; } = true;

    [Setting("Town plan on the map", Hint = "Zoom the world map past its usual limit: towns you have found show their buildings, gates and quest people.")]
    public bool TownPlan { get; set; } = true;

    [Setting("Nearby alerts", Hint = "A message when a tracked person comes within 250 m of your squad, and when a tracked bounty's target dies.")]
    public bool NearbyAlerts { get; set; } = true;

    [Setting("Discover places", Options = ["Within 150 m", "Within 50 m", "Within 300 m", "As in Kenshi (up to 1.7 km)"],
        Hint = "How close one of your characters must come to the edge of a town, camp or ruin before it goes on your map. Kenshi finds a town from "
            + "1.7 km away and lets the camera find places too. Places already found stay found.")]
    public string DiscoverWithin { get; set; } = "Within 150 m";

    [Setting("Quest journal messages", Hint = "A message when a quest is added, tracked or completed.")]
    public bool DoneMessages { get; set; } = true;

    [Setting("Outlines with Alt", Hint = "While Alt is held, quest characters near the camera get an outline in their group's colour.")]
    public bool Outlines { get; set; } = true;

    [Setting("Inventory carrying line", Hint = "The inventory says who wants the person you carry, the bounty and the nearest turn-in point.")]
    public bool CarryLine { get; set; } = true;

    [Setting("List storylines", Hint = "Quest givers and what they want.")]
    public bool Storylines { get; set; } = true;

    [Setting("List bounties", Hint = "Wanted people, from the data and those near your squad.")]
    public bool Bounties { get; set; } = true;

    [Setting("List turn-in points", Hint = "Where wanted people and prisoners are taken, one per town.")]
    public bool TurnIns { get; set; } = true;

    [Setting("List recruits", Hint = "Unique characters who can join you.")]
    public bool Recruits { get; set; } = true;

    [Setting("List faction tasks", Hint = "Faction ranks and what they ask.")]
    public bool Factions { get; set; } = true;

    [Setting("List maps", Hint = "Map items and the places they reveal.")]
    public bool Exploration { get; set; } = true;

    /// <summary>The settings as the parts read them.</summary>
    public Options ToOptions() => new()
    {
        Spoilers = (SpoilerMode)Math.Max(0, Array.IndexOf(SpoilerChoices, Spoilers)),
        OpenKey = OpenKey, ShowWorldButton = ShowWorldButton, MapPins = MapPins, TownPlan = TownPlan, NearbyAlerts = NearbyAlerts, DoneMessages = DoneMessages, Outlines = Outlines,
        CarryLine = CarryLine, DiscoverWithin = DiscoverUnits[Math.Max(0, Array.IndexOf(DiscoverChoices, DiscoverWithin))],
        Groups = [.. new (QuestGroup Group, bool On)[] { (QuestGroup.Storylines, Storylines), (QuestGroup.Bounties, Bounties), (QuestGroup.TurnIns, TurnIns),
            (QuestGroup.Recruits, Recruits), (QuestGroup.Factions, Factions), (QuestGroup.Exploration, Exploration) }
            .Where(g => g.On).Select(g => g.Group.ToString())],
    };

    /// <summary>
    /// Registers the page and publishes its values (the player's saved ones are set before AddSettings returns); every change is published again.
    /// The defaults, with an error line, when the page refuses the settings (a default not among its options): the mod still runs.
    /// </summary>
    public static Options Register(ModContext c)
    {
        try
        {
            var page = new SettingsPage();
            var group = c.AddSettings(page);
            group.Changed += _ => Options.Current = page.ToOptions();
            return page.ToOptions();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            c.LogError($"Mod settings page refused QuestLog's settings ({e.Message}): using the defaults");
            return new();
        }
    }
}
