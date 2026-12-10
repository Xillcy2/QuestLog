using Meitou.Data.Gameplay;
using Meitou.Simulation.Factions;
namespace QuestLog.Live;

/// <summary>
/// Whether the player had a hand in a WORLD_EVENT_STATE that holds. The game answers a state by the unique table: <c>NPC is</c> / <c>NPC is NOT</c>
/// fates (dead, imprisoned), relations to the player, variables (Meitou.Simulation.Factions.WorldStates.IsTrue). A state about someone's fate is the
/// player's when at least one of those people is dead or captive by the player (the unique's player flag): a war, a raid or a town's guards decide
/// fates too. A state about the player's standing, the living or nothing in particular is the player's.
/// </summary>
public static class Involvement
{
    /// <param name="byPlayer">Whether the player killed, caught or holds a unique (by CHARACTER record id).</param>
    public static bool Of(WorldEventStateData s, Func<string, bool> byPlayer)
    {
        bool aboutFates = false;
        foreach (var (character, state) in s.NpcIs)
        {
            if (state == (int)UniqueState.Alive) continue;
            aboutFates = true;
            if (byPlayer(character)) return true;
        }
        foreach (var (character, state) in s.NpcIsNot)
        {
            if (state != (int)UniqueState.Alive) continue;        // "not alive": dead or captive
            aboutFates = true;
            if (byPlayer(character)) return true;
        }
        return !aboutFates;
    }
}
