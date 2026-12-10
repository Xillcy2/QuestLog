using QuestLog.Data;
namespace QuestLog.Live;

/// <summary>
/// The tracker's messages about tracked entries: a tracked person comes within <see cref="Tracker.AlertRange"/> of one of the player's characters
/// (said again only after they were farther than <see cref="Tracker.AlertReset"/>), and a tracked bounty's target dies (the body still pays half).
/// Entries the spoiler setting hides say nothing, and nobody whose place is hidden is said to be near.
/// The memory is the tracker's (a load starts it again); pure: tested offline.
/// </summary>
public sealed class Alerts
{
    readonly HashSet<string> near = new(StringComparer.Ordinal), dead = new(StringComparer.Ordinal);

    /// <param name="distances">Loaded quest people (record id) and random bounties (entry id) -> world units to the nearest player character.</param>
    /// <param name="deadIds">Those of them that are dead.</param>
    /// <param name="firstRun">A world's first check: deaths already there are noted quietly (a nearby person is still said).</param>
    public List<string> Check(Catalog cat, QuestSnapshot snap, IReadOnlyDictionary<string, float> distances, IReadOnlySet<string> deadIds,
        bool firstRun)
    {
        var messages = new List<string>();
        var said = new HashSet<string>(StringComparer.Ordinal);      // one message per person (tracked as a storyline and as a bounty)
        foreach (string id in snap.Tracked.Order(StringComparer.Ordinal))
        {
            if (snap.Find(cat, id) is not { } e || e.Group is QuestGroup.TurnIns or QuestGroup.Exploration || !snap.IsShown(e, snap.Mode)) continue;
            string key = e.Live ? e.Id : e.Subject;
            if (key.Length == 0) continue;
            bool finished = snap.States.TryGetValue(id, out var s) && s.Status is QuestStatus.Done or QuestStatus.Unavailable;
            // While their place is hidden they are never "near", so once it is known the message still comes. A death names no place.
            float d = 0;
            if (snap.HidesPlace(e)) near.Remove(id);
            else if (distances.TryGetValue(key, out d) && d <= Tracker.AlertRange)
            {
                if (near.Add(id) && !finished && !deadIds.Contains(key) && said.Add(key))
                    messages.Add($"Tracked nearby: {snap.TitleOf(e)} ({Labels.Singular(e.Group)}), {Distance.Format(d)} away");
            }
            else if (!distances.TryGetValue(key, out d) || d > Tracker.AlertReset) near.Remove(id);
            if (e.Group == QuestGroup.Bounties && deadIds.Contains(key) && dead.Add(id) && !firstRun && !finished)
                messages.Add($"{snap.TitleOf(e)} is dead: carry the body to a turn-in point for {Money.Format(e.Bounty / 2)}, half the bounty");
        }
        near.RemoveWhere(id => !snap.Tracked.Contains(id));
        dead.RemoveWhere(id => !snap.Tracked.Contains(id));
        return messages;
    }
}
