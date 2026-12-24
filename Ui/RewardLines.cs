using HarmonyLib;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Ui;

/// <summary>
/// Sees a quest giver hand over a task's reward (docs/steps.md): a postfix on <c>DialogueSystem.MarkUsed</c>, which runs for every line said in a
/// conversation (the NPC's lines, the player's replies, greeting bubbles) right before its effects. When the line is one of a giver's dialogue's
/// reward lines and the one listening is a player character, the dialogue counts as done for that giver (journal). Runs on the sim thread or, for a
/// choice made while paused, the host thread: it only queues into the inbox.
/// </summary>
static class RewardLines
{
    internal static void Install(Harmony h) => h.Patch(Hooks.MarkUsed, postfix: new HarmonyMethod(typeof(RewardLines), nameof(After)));

    static void After(World world, object c, DialogueNode line)
    {
        try
        {
            if (CatalogStore.Current is not { } cat || Hooks.ConversationRoot!.GetValue(c) is not DialogueNode root
                || Hooks.ConversationNpc!.GetValue(c) is not CharacterId npc || Hooks.ConversationPlayer!.GetValue(c) is not CharacterId player)
                return;
            if (!IsPlayer(world, player)) return;
            var owner = Giver(world, cat, npc);
            if (cat.Offers.TryGetValue(root.StringId, out var offer))
            {
                var entries = owner is null ? [] : cat.BySubject.GetValueOrDefault(owner, [])
                    .Where(e => HeardLines.StartsLead(e, root.StringId)).ToArray();
                bool start = offer.Starts.Contains(line.StringId);
                if (entries.Length == 0)
                    Inbox.Note(HeardLines.NoteKey(world, npc, root), "", start, offer.Rewards.Contains(line.StringId));
                else if (start)
                    foreach (var entry in entries) Inbox.Pursue(entry.Id);
            }
            if (owner is { } giver && Counts(cat, giver, root.StringId, line.StringId, true))
                Inbox.Rewarded(giver, root.StringId);
        }
        catch (Exception e) { QuestLogMod.Context?.LogError($"reward lines: {e.Message}"); }
    }

    /// <summary>Whether the dialogue result is one the steps rules read (a pure check, for tests): a reward line of a giver's dialogue.</summary>
    internal static bool Counts(Catalog cat, string giver, string dialogue, string line, bool listenerIsPlayer) =>
        listenerIsPlayer && cat.GiverDialogues.TryGetValue(giver, out var list) && list.Contains(dialogue)
        && cat.Dialogues.TryGetValue(dialogue, out var info) && info.RewardLines.Contains(line);

    static string? Giver(World world, Catalog cat, CharacterId id) =>
        world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { IsPlayer: false } cold
            && cat.GiverDialogues.ContainsKey(cold.RecordId) ? cold.RecordId : null;

    static bool IsPlayer(World world, CharacterId id) =>
        world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { IsPlayer: true };
}
