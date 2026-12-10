using QuestLog.Data;

namespace QuestLog.Live;

/// <summary>Uses world snapshots so each change is announced once, even when paused UI clicks are queued.</summary>
static class JournalMessages
{
    internal static IEnumerable<string> Changes(Catalog catalog, QuestSnapshot before, QuestSnapshot after,
        IReadOnlyList<QuestEntry> completed, Options options)
    {
        if (before.IsEmpty || before.Session != after.Session) yield break;

        foreach (var challenge in Challenges.All)
            if (after.ChallengeProgress.ContainsKey(challenge.Id) && !before.ChallengeProgress.ContainsKey(challenge.Id))
                yield return $"Challenge added: {challenge.Title}";

        var finished = completed.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        foreach (string id in after.Started.Concat(after.Pursued).Concat(after.Carried.Keys).Concat(after.Tracked)
                     .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (finished.Contains(id) || after.Find(catalog, id) is not { } entry || !CanAnnounce(entry)) continue;
            if (after.StatusOf(entry, after.Marked) is QuestStatus.Done or QuestStatus.Unavailable) continue;

            bool newlyTracked = after.Tracked.Contains(id) && !before.Tracked.Contains(id);
            bool newlyAdded = !before.Started.Contains(id) && !before.Pursued.Contains(id) && !before.Carried.ContainsKey(id) && !before.Tracked.Contains(id);
            if (newlyTracked) yield return $"Quest tracked: {after.TitleOf(entry)}";
            else if (newlyAdded) yield return $"Quest added: {after.TitleOf(entry)}";
        }

        foreach (var entry in completed)
            if (CanAnnounce(entry)) yield return $"Quest completed: {after.TitleOf(entry)}";

        bool CanAnnounce(QuestEntry entry) => options.Shows(entry.Group) && after.IsShown(entry, options.Spoilers);
    }
}
