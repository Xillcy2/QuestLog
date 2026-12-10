using System.Numerics;
using QuestLog.Data;

namespace QuestLog.Live;

internal enum Activity { TurnIn, InProgress, Pinned, Lead, Closed, Done }
internal sealed record CarriedBounty(Vector3 CarrierPosition, bool Dead, IReadOnlyDictionary<string, long> Unpaid);
internal sealed record QuestActivity(Activity State, QuestEntry? Destination = null, long? Payout = null, string Next = "")
{
    public static QuestActivity Of(Catalog cat, QuestSnapshot snap, QuestEntry entry, SpoilerMode mode,
        IReadOnlySet<string> pinned, IReadOnlySet<string> marked)
    {
        switch (snap.StatusOf(entry, marked))
        {
            case QuestStatus.Done: return new(Activity.Done);
            case QuestStatus.Unavailable: return new(Activity.Closed);
        }

        if (snap.Carried.TryGetValue(entry.Id, out var carried))
        {
            var nearest = cat.Listed.Where(p => p is { Group: QuestGroup.TurnIns, BountyDesk: true } && snap.IsShown(p, mode))
                .Select(p => (Point: p, At: snap.PositionOf(p, mode), Payout: snap.MembersOf(p, cat)
                    .Where(m => m.BountyDesk && m.FactionId is not null && snap.StatusOf(m, snap.Marked) == QuestStatus.Available)
                    .Select(m => carried.Unpaid.GetValueOrDefault(m.FactionId!))
                    .DefaultIfEmpty().Max()))
                .Where(p => p.At is not null && p.Payout > 0)
                .OrderBy(p => p.Point.Internal)
                .ThenBy(p => QuestSnapshot.Flat(p.At!.Value, carried.CarrierPosition))
                .ThenBy(p => p.Point.Id, StringComparer.Ordinal).FirstOrDefault();
            if (nearest.Point is { } point)
                return new(Activity.TurnIn, point, carried.Dead ? nearest.Payout / 2 : nearest.Payout, $"Turn in at {point.Title}");
            return new(Activity.InProgress, Next: "Find a friendly bounty desk that pays for this target.");
        }

        if (snap.Started.Contains(entry.Id))
        {
            var steps = snap.StepsOf(entry);
            int next = steps is null ? -1 : Array.IndexOf(steps, StepState.Open);
            return new(Activity.InProgress, Next: next >= 0 ? entry.Tasks[next].Wants : "Review the quest steps.");
        }

        if (pinned.Contains(entry.Id))
            return new(Activity.Pinned, Next: entry.Group == QuestGroup.Bounties ? "Find the wanted target." : entry.Wants);

        if (snap.Pursued.Contains(entry.Id))
            return new(Activity.InProgress, Next: entry.Group == QuestGroup.Bounties
                ? snap.HidesPlace(entry) ? "Ask a barkeep about the target." : "Find the wanted target."
                : "Speak to " + snap.TitleOf(entry) + ".");

        return new(Activity.Lead);
    }
}
