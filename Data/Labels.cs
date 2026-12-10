namespace QuestLog.Data;

/// <summary>Group names as the player reads them.</summary>
public static class Labels
{
    /// <summary>The group's list name ("Turn-ins").</summary>
    public static string Plural(QuestGroup g) => g == QuestGroup.TurnIns ? "Turn-ins" : g.ToString();

    /// <summary>One entry of the group ("bounty"), for messages and descriptions.</summary>
    public static string Singular(QuestGroup g) => g switch
    {
        QuestGroup.Storylines => "storyline",
        QuestGroup.Bounties => "bounty",
        QuestGroup.TurnIns => "turn-in point",
        QuestGroup.Recruits => "recruit",
        QuestGroup.Factions => "faction task",
        QuestGroup.Exploration => "map",
        _ => g.ToString().ToLowerInvariant(),
    };
}
