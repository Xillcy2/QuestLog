using System.Collections;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Ui;

/// <summary>
/// Keeps what quest givers say to you (docs/design.md §7). The player's open conversation says an NPC line through <c>DialogueSystem.Say</c>, which
/// shows it in the window (the conversation's text); a line with no replies Say hands on to <c>SayAsBubble</c>: the conversation ends and the line
/// is said as a speech bubble, never as the conversation's text. NPC-to-NPC lines are captured at ShowBubble within earshot. Both run inside the
/// dialogue system's step or, for a choice made while paused, on the host thread: so they only queue into the inbox.
/// </summary>
static class HeardLines
{
    internal static void Install(Harmony h)
    {
        h.Patch(Hooks.Say, postfix: new HarmonyMethod(typeof(HeardLines), nameof(After)));
        h.Patch(AccessTools.Method(typeof(Meitou.Simulation.Dialogue.DialogueSystem), "ShowBubble"),
            postfix: new HarmonyMethod(typeof(HeardLines), nameof(Overheard)));
    }

    static void Overheard(World __0, object __1, CharacterId __2, string __3)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(__3) || CatalogStore.Current is not { } cat ||
                Hooks.ConversationRoot?.GetValue(__1) is not DialogueNode root ||
                Hooks.ConversationNpc?.GetValue(__1) is not CharacterId npc ||
                !__0.Characters.TryResolveNext(npc, out int giver) || __0.Characters.Cold(giver) is not { IsPlayer: false } source ||
                !__0.Characters.TryResolveNext(__2, out int speaker)) return;
            var chars = __0.Characters;
            if (chars.Cold(speaker) is not { IsPlayer: false }) return;
            string owner = source.RecordId;
            var matches = cat.BySubject.GetValueOrDefault(owner, []).Where(e => StartsLead(e, root.StringId)).ToArray();

            var hot = chars.Previous;
            if (!hot[speaker].Alive) return;
            for (int i = 0; i < chars.HighWater; i++)
            {
                if (!hot[i].Alive || chars.Cold(i) is not { IsPlayer: true } ||
                    !InEarshot(hot[i].Position, hot[speaker].Position)) continue;
                if (matches.Length == 0)
                {
                    var key = NoteKey(__0, npc, root);
                    if (cat.Offers.ContainsKey(root.StringId)) Inbox.Note(key, __3);
                    else Inbox.Remember(key, __3);
                    break;
                }
                Inbox.Heard(owner, __2 == npc ? __3 : $"{Name(__0, __2)}: {__3}");
                foreach (var entry in matches) Inbox.Learn(entry.Id);
                break;
            }
        }
        catch (Exception e) { QuestLogMod.Context?.LogError($"overheard quest: {e.Message}"); }
    }

    internal static bool InEarshot(System.Numerics.Vector3 player, System.Numerics.Vector3 speaker) =>
        System.Numerics.Vector3.DistanceSquared(player, speaker) <= Tracker.SeenRange * Tracker.SeenRange;

    /// <summary>The last lines (no replies): a prefix and a postfix on SayAsBubble, a part of its own (<see cref="Parts"/>).</summary>
    internal static void InstallLastLines(Harmony h) => h.Patch(Hooks.SayAsBubble, prefix: new HarmonyMethod(typeof(HeardLines), nameof(BeforeBubble)),
        postfix: new HarmonyMethod(typeof(HeardLines), nameof(AfterBubble)));

    /// <summary>A line shown in the window: its text is the conversation's. A line with no replies went the bubble way instead (nothing to keep here).</summary>
    static void After(World world, object c, DialogueNode line, CharacterId speaker)
    {
        try
        {
            if (line.Children.Count == 0) return;
            Keep(world, c, speaker, Hooks.ConversationText!.GetValue(c) as string ?? "");
        }
        catch (Exception e) { QuestLogMod.Context?.LogError($"heard lines: {e.Message}"); }
    }

    /// <summary>The speaker's bubble on show before the last line is said (null: none), to tell the line's own bubble from one already showing.</summary>
    static void BeforeBubble(object __instance, CharacterId speaker, out object? __state)
    {
        __state = null;
        try { __state = BubbleOf(__instance, speaker); }
        catch (Exception e) { QuestLogMod.Context?.LogError($"heard last lines: {e.Message}"); }
    }

    /// <summary>
    /// The last line: its text is the speaker's new bubble. None (the line has no text, or the speaker is not in the world): nothing heard, but the
    /// quest giver still counts as met, as for a line in the window.
    /// </summary>
    static void AfterBubble(object __instance, World world, object c, CharacterId speaker, object? __state)
    {
        try
        {
            Keep(world, c, speaker, NewBubbleText(__state, BubbleOf(__instance, speaker)));
        }
        catch (Exception e) { QuestLogMod.Context?.LogError($"heard last lines: {e.Message}"); }
    }

    /// <summary>The speaker's entry in DialogueSystem._shown (a boxed (text, until, ...) tuple), or null.</summary>
    internal static object? BubbleOf(object dialogue, CharacterId speaker) =>
        Hooks.Shown!.GetValue(dialogue) is IDictionary shown ? shown[speaker] : null;

    /// <summary>The text of the bubble the line put up: <paramref name="now"/>'s first item when it is there and not the one shown before; else "".</summary>
    internal static string NewBubbleText(object? before, object? now) =>
        now is ITuple { Length: > 0 } entry && !now.Equals(before) && entry[0] is string text ? text : "";

    /// <summary>Files a line said in the conversation <paramref name="c"/> (<see cref="Filing"/>).</summary>
    static void Keep(World world, object c, CharacterId speaker, string text)
    {
        if (CatalogStore.Current is not { } cat || Hooks.ConversationNpc!.GetValue(c) is not CharacterId npc) return;
        string? owner = QuestPerson(world, cat, npc);
        string? talker = speaker == npc ? owner : QuestPerson(world, cat, speaker);
        string? name = speaker != npc && owner is not null && text.Length > 0 ? Name(world, speaker) : null;
        var (heard, met) = Filing(owner, talker, name, text);
        foreach (var (record, line) in heard) Inbox.Heard(record, line);
        foreach (string record in met) Inbox.Met(record);

        // Discovery needs a player-facing line in a dialogue tied to the giver's actual task.
        if (text.Length == 0 || !world.Characters.TryResolveNext(speaker, out int speaking)
            || world.Characters.Cold(speaking) is not { IsPlayer: false }
            || Hooks.ConversationRoot?.GetValue(c) is not DialogueNode root
            || Hooks.ConversationPlayer?.GetValue(c) is not CharacterId player
            || !world.Characters.TryResolveNext(player, out int slot) || world.Characters.Cold(slot) is not { IsPlayer: true })
            return;
        var entries = owner is null ? [] : cat.BySubject.GetValueOrDefault(owner, []).Where(e => StartsLead(e, root.StringId)).ToArray();
        foreach (var entry in entries) Inbox.Learn(entry.Id);
        if (entries.Length == 0)
        {
            var key = NoteKey(world, npc, root);
            if (cat.Offers.ContainsKey(root.StringId)) Inbox.Note(key, text);
            else Inbox.Remember(key, text);
        }
    }

    /// <summary>
    /// What a line files (a pure rule, for tests). A line is kept with the conversation's NPC (<paramref name="owner"/>, the quest giver's record id;
    /// null when the NPC is no quest person), even when one of their squad speaks it (an interjector, named <paramref name="speakerName"/>): then
    /// it is written "Name: line". When the NPC is no quest giver but the speaker is (<paramref name="talker"/>), the line is kept with the speaker.
    /// Both count as met, also for a line with no text.
    /// </summary>
    internal static (List<(string Record, string Text)> Heard, List<string> Met) Filing(string? owner, string? talker, string? speakerName, string text)
    {
        var heard = new List<(string Record, string Text)>();
        var met = new List<string>();
        if (owner is not null)
        {
            string kept = speakerName is { Length: > 0 } && text.Length > 0 ? $"{speakerName}: {text}" : text;
            if (kept.Length > 0) heard.Add((owner, kept));
            met.Add(owner);
        }
        if (talker is not null && talker != owner)
        {
            if (owner is null && text.Length > 0) heard.Add((talker, text));
            met.Add(talker);
        }
        return (heard, met);
    }

    internal static string NoteKey(World world, CharacterId npc, DialogueNode root) =>
        DialogueNotes.Key(root.StringId, npc.ToString(), Name(world, npc) is { Length: > 0 } name ? name : "Unknown speaker");

    internal static bool StartsLead(QuestEntry entry, string dialogue) =>
        entry.Group is QuestGroup.Storylines or QuestGroup.Factions
        && entry.Tasks.Any(task => task.Dialogues.Contains(dialogue));

    /// <summary>The character's record id as a quest person (not the player's, in the catalog), or null.</summary>
    static string? QuestPerson(World world, Catalog cat, CharacterId id) =>
        world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { IsPlayer: false } cold
            && cat.BySubject.ContainsKey(cold.RecordId)
            ? cold.RecordId : null;

    static string? Name(World world, CharacterId id) =>
        world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { } cold ? cold.Name : null;
}
