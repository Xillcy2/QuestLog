using System.Numerics;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Simulation;
using Meitou.Game.Ui;
using WorldSession = Meitou.Game.Host.WorldSession;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Ui;

/// <summary>A line in the inventory when the shown character carries someone wanted (docs/design.md §10).</summary>
static class CarryLine
{
    /// <summary>The tooltip lists this many turn-in points, nearest first.</summary>
    const int TurnInsInTip = 3;

    /// <summary>
    /// The line and its tooltip for carrying <paramref name="carried"/>, or null when nobody wants them: a bounty (half for a body) with the nearest
    /// turn-in point to <paramref name="from"/> (the carrier), or the quest givers who want them; else a random bounty seen on them.
    /// </summary>
    internal static (string Line, string Tip)? Text(Catalog cat, QuestSnapshot snap, CharacterId carried,
        Vector3? from = null, string? carriedName = null)
    {
        if (snap.Loaded.TryGetValue(carried, out var npc))
        {
            var subjectOf = cat.BySubject.GetValueOrDefault(npc.RecordId, []);
            var bounty = subjectOf.FirstOrDefault(e => e.Group == QuestGroup.Bounties);
            var givers = cat.WantedBy.GetValueOrDefault(npc.RecordId, []);
            if (bounty is not null || givers.Count > 0)
            {
                string name = (bounty ?? subjectOf.FirstOrDefault()) is { } subject ? snap.TitleOf(subject)
                    : carriedName is { Length: > 0 } ? carriedName : "this person";
                var tip = new List<string>();
                string line;
                if (bounty is not null)
                {
                    line = $"Carrying {name}: {BountyText(bounty.Bounty, npc.Dead)}" + Nearest(cat, snap, bounty, from, out var points);
                    tip.Add($"Wanted by {bounty.PostedBy}");
                    tip.AddRange(points.Take(TurnInsInTip).Select(p => $"Turn in: {p.Where}"
                        + (snap.PeopleNamesOf(p, cat) is { Length: > 0 } names ? $" ({names})" : "")));
                }
                else line = $"Carrying {name}: wanted by {snap.TitleOf(givers[0])}" + (givers.Count > 1 ? $" (+{givers.Count - 1} more)" : "");
                tip.AddRange(givers.Select(g => $"{snap.TitleOf(g)} wants them"
                    + (snap.HidesPlace(g) ? "" : $" ({(g.Where.Length > 0 ? g.Where : "no fixed home")})")));
                return (line, string.Join("\n", tip));
            }
        }
        if (snap.Bounties.TryGetValue(carried, out var live))
        {
            // Not in the list while their place is hidden, but the player has them here.
            string id = SnapshotBuilder.LiveBountyId(live.RecordId, live.Name);
            var entry = snap.Find(cat, id) ?? (snap.HiddenPlaces.Contains(live.RecordId)
                ? SnapshotBuilder.LiveEntry(id, live.RecordId, live.Name, live.Amount, live.Factions) : null);
            string nearest = entry is null ? "" : Nearest(cat, snap, entry, from, out _);
            return ($"Carrying {live.Name}: {BountyText(live.Amount, live.Dead)} ({live.Factions}){nearest}", $"Wanted by {live.Factions}");
        }
        return null;
    }

    static string BountyText(long amount, bool dead) => dead ? $"{Money.Format(amount / 2)} bounty for the body" : $"{Money.Format(amount)} bounty";

    /// <summary>". Nearest turn-in: Admag (2.3 km)" for the nearest point the spoiler setting shows; "" when there is none.</summary>
    static string Nearest(Catalog cat, QuestSnapshot snap, QuestEntry bounty, Vector3? from, out List<QuestEntry> points)
    {
        var mode = Options.Current.Spoilers;
        points = snap.TurnInPointsFor(bounty, cat, from).Where(p => snap.IsShown(p, mode)).ToList();
        if (points.Count == 0) return "";
        var p0 = points[0];
        string far = from is { } a && snap.PositionOf(p0, mode) is { } b ? $" ({Distance.Format(QuestSnapshot.Flat(a, b))})" : "";
        return $". Nearest turn-in: {p0.Where}{far}";
    }

    /// <summary>The carried character's own name, from this frame's snapshot (null when the session isn't there).</summary>
    static string? CarriedName(CharacterId id) =>
        Hooks.Ui is { } ui && Hooks.Session?.GetValue(ui) is WorldSession session
            ? session.CurrentSnapshot.Characters.FirstOrDefault(c => c.Id == id)?.Name : null;

    internal static void Install(Harmony h) => h.Patch(Hooks.AddInventorySummary, postfix: new HarmonyMethod(typeof(CarryLine), nameof(After)));

    static void After(List<UiControl> controls, CharacterSnapshot lead)
    {
        if (!Options.Current.CarryLine || lead.Carrying.IsNone || CatalogStore.Current is not { } cat) return;
        try
        {
            if (Text(cat, Tracker.Published, lead.Carrying, lead.Position, CarriedName(lead.Carrying)) is not { } t
                || controls.FirstOrDefault(c => c.Name == "datapanel") is not { } panel) return;
            float h = Math.Max(18, panel.Bounds.Height * 0.08f);
            var box = new UiRect(panel.Bounds.X, panel.Bounds.Y + panel.Bounds.Height - h, panel.Bounds.Width, h);
            controls.Add(new UiControl("questlog-carry", "TextBox", box, t.Line, "", "", true, new Dictionary<string, string>
            {
                ["FontName"] = "Kenshi_StandardFont_Medium", ["TextAlign"] = "Left VCenter", ["TextColour"] = Palette.Rgb(Palette.Gold),
                [UiTooltips.Text] = t.Tip,
            }, default, Pickable: true));
        }
        catch (Exception e) { QuestLogMod.Context?.LogError($"carry line: {e.Message}"); }
    }
}
