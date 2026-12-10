using QuestLog.Data;
namespace QuestLog.Live;

public enum SpoilerMode { Places, People, Everything }

/// <summary>Whether an entry shows under the spoiler setting (docs/design.md §6).</summary>
public static class Spoilers
{
    /// <summary>
    /// Everything shows every entry. People: once its subject, one of its targets or one of its people was met. Places: once a home town is
    /// discovered, or by the People rule when it has no home in the data. A map shows under every setting: it is not a person, and its
    /// undiscovered places are named only under Everything (<see cref="QuestSnapshot.RevealsText"/>). A random bounty shows unless the setting is
    /// People.
    /// </summary>
    public static bool Shown(QuestEntry e, SpoilerMode mode, Func<string, bool> discovered, IReadOnlySet<string> met)
    {
        if (mode == SpoilerMode.Everything || e.Group == QuestGroup.Exploration) return true;
        bool isMet = met.Contains(e.Subject) || e.Targets.Any(met.Contains) || e.People.Any(met.Contains);
        if (mode == SpoilerMode.People) return isMet;
        if (e.Live) return true;          // listed only while its character is near the squad (or tracked): it gives away no place
        return isMet || e.HomeTowns.Any(discovered);
    }
}
