namespace QuestLog.Data;

/// <summary>The quest log's groups, in the tab's order.</summary>
public enum QuestGroup { Storylines, Bounties, TurnIns, Recruits, Factions, Exploration }

/// <summary>
/// One task a character offers: what it asks and what it gives (unrelated tasks are not merged), and the dialogue it comes from (more than one when
/// several dialogues read the same, e.g. a mod's copy of a vanilla one): the game's lock state of those dialogues says how far the player got
/// (<see cref="Live.Steps"/>).
/// </summary>
public sealed record QuestTask(string Wants, string Gives)
{
    /// <summary>The DIALOGUE ids this task is said in.</summary>
    public IReadOnlyList<string> Dialogues { get; init; } = [];
}

/// <summary>
/// What the steps rules need of one dialogue (a DIALOGUE record): whether it starts locked (data <c>locked</c>), the lines that hand over its reward
/// (an item, money, better relations, a rank, a recruit, a bounty paid), whether it can only close itself after a reward line (every line that
/// closes it, an "unlocks" list or "lock this dialogue", is a reward line or comes after one), and whether a line of another dialogue can close
/// it ("locks" lists, mostly the branch not taken). Only a dialogue that closes after a reward and that nothing else closes says, by being
/// closed, that its task was done: refusals, insults and the line that hands the task out close dialogues too.
/// </summary>
public sealed record DialogueInfo(bool StartsLocked, IReadOnlySet<string> RewardLines, bool ClosesAfterReward = false, bool ClosedByOthers = false);

/// <summary>
/// One quest log entry, built from data. Ids are stable across sessions: "&lt;group&gt;:&lt;record id&gt;[:&lt;town id&gt;]", a turn-in point
/// "TurnIns:town:&lt;town id&gt;" (<see cref="CatalogBuilder.TurnInPointId"/>), a live bounty "Bounties:live:&lt;record id&gt;:&lt;character&gt;".
/// </summary>
public sealed record QuestEntry
{
    public required string Id { get; init; }
    public required QuestGroup Group { get; init; }
    public required string Title { get; init; }
    /// <summary>The giver, the bounty target, the turn-in person, the recruit, or the map item (record id); "" for a turn-in point.</summary>
    public string Subject { get; init; } = "";
    public string? FactionId { get; init; }
    public string FactionName { get; init; } = "";
    /// <summary>A turn-in point: the factions of its people (it is unavailable only when every one is hostile).</summary>
    public IReadOnlyList<string> FactionIds { get; init; } = [];
    /// <summary>Base TOWN ids the subject spawns in (empty: no fixed home in the data).</summary>
    public IReadOnlyList<string> HomeTowns { get; init; } = [];
    public string Where { get; init; } = "";
    /// <summary>The first task's wants (and how many more tasks there are): for one-line places such as map tooltips.</summary>
    public string Wants { get; init; } = "";
    /// <summary>The first task's rewards.</summary>
    public string Gives { get; init; } = "";
    /// <summary>Every task, one per dialogue that asks or gives something (the description lists them all).</summary>
    public IReadOnlyList<QuestTask> Tasks { get; init; } = [];
    /// <summary>Bounties: the factions that posted it.</summary>
    public string PostedBy { get; init; } = "";
    /// <summary>CHARACTER ids the giver wants carried in.</summary>
    public IReadOnlyList<string> Targets { get; init; } = [];
    /// <summary>World states that mean the storyline moved on.</summary>
    public IReadOnlyList<string> CompletingStates { get; init; } = [];
    /// <summary>Bounties: the turn-in points that pay it (entry ids).</summary>
    public IReadOnlyList<string> TurnIns { get; init; } = [];
    public long Bounty { get; init; }
    /// <summary>Base TOWN ids a map item reveals.</summary>
    public IReadOnlyList<string> Revealed { get; init; } = [];
    /// <summary>A turn-in point: its turn-in people (entry ids of <see cref="Listed"/> = false entries).</summary>
    public IReadOnlyList<string> Members { get; init; } = [];
    /// <summary>Record ids that count as "met" for the spoiler setting besides <see cref="Subject"/> (a turn-in point: its people).</summary>
    public IReadOnlyList<string> People { get; init; } = [];
    /// <summary>The file that defined the subject (gamedata.base or a mod).</summary>
    public string Source { get; init; } = "";
    /// <summary>
    /// The data name is only spawn tokens ("/UCNAME/"): <see cref="Title"/> is a stand-in until the tracker sees the name the spawn gave.
    /// </summary>
    public bool NameAtSpawn { get; init; }
    /// <summary>Shown in the tab's lists. False for a single turn-in person: their town's turn-in point is listed instead.</summary>
    public bool Listed { get; init; } = true;
    /// <summary>The record's name looks like an editor or test record ("_Custodian", "...test Vikings"): sorted after the others.</summary>
    public bool Internal { get; init; }
    /// <summary>A random bounty the tracker saw in the world (not from the data): listed while near the squad, or while tracked.</summary>
    public bool Live { get; init; }
    /// <summary>A turn-in person or point that pays bounties (not only buys prisoners).</summary>
    public bool BountyDesk { get; init; }
    /// <summary>A turn-in person or point that pays you for people: slavers buying slaves, a prisoner sold (not bail, not slaves sold to you).</summary>
    public bool BuysPrisoners { get; init; }
    /// <summary>A turn-in point: the factions whose bounties its desks pay ("" when it pays none).</summary>
    public string PaysFor { get; init; } = "";
    /// <summary>What the first task that costs money asks for (a recruit's price, a fee); 0 when nothing costs money.</summary>
    public long Cost { get; init; }
    /// <summary>A turn-in point: a few of its people by name, bounty desks first ("Paladin, Inquisitor (+3 more)"); its title is its town.
    /// To show them, use <c>QuestSnapshot.PeopleNamesOf</c>: someone among them may be hidden.</summary>
    public string PeopleNames { get; init; } = "";
}

/// <summary>The built catalog: entries and indexes. Immutable once published.</summary>
public sealed class Catalog
{
    public Catalog(IReadOnlyList<QuestEntry> entries, IReadOnlyDictionary<string, string> townNames, int personalUniques, int bountyUniques,
        Func<string, IReadOnlyList<string>>? baseTowns = null, IReadOnlyDictionary<string, DialogueInfo>? dialogues = null,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? giverDialogues = null, IReadOnlyDictionary<string, string>? targetNames = null,
        IReadOnlyDictionary<string, string>? encyclopediaRoots = null)
    {
        EncyclopediaRoots = encyclopediaRoots ?? new Dictionary<string, string>();
        TargetNames = targetNames ?? new Dictionary<string, string>();
        Dialogues = dialogues ?? new Dictionary<string, DialogueInfo>();
        GiverDialogues = giverDialogues ?? new Dictionary<string, IReadOnlyList<string>>();
        Entries = entries;
        Listed = entries.Where(e => e.Listed).ToList();
        ById = entries.ToDictionary(e => e.Id, StringComparer.Ordinal);
        BySubject = entries.Where(e => e.Subject.Length > 0).GroupBy(e => e.Subject, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<QuestEntry>)g.ToList(), StringComparer.Ordinal);
        WantedBy = entries.SelectMany(e => e.Targets.Select(t => (t, e))).GroupBy(x => x.t, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<QuestEntry>)g.Select(x => x.e).ToList(), StringComparer.Ordinal);
        BaseTowns = baseTowns ?? (t => [t]);
        TownNames = townNames;
        PersonalUniques = personalUniques;
        BountyUniques = bountyUniques;
    }

    /// <summary>Later records in the same Encyclopedia lead, mapped to its first record ID.</summary>
    internal IReadOnlyDictionary<string, string> EncyclopediaRoots { get; }
    internal string EncyclopediaId(string id) => EncyclopediaRoots.GetValueOrDefault(id, id);

    public IReadOnlyList<QuestEntry> Entries { get; }
    /// <summary>The entries the tab lists (<see cref="QuestEntry.Listed"/>).</summary>
    public IReadOnlyList<QuestEntry> Listed { get; }
    public IReadOnlyDictionary<string, QuestEntry> ById { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<QuestEntry>> BySubject { get; }
    /// <summary>Target id -> entries that want it carried in.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<QuestEntry>> WantedBy { get; }
    /// <summary>Every placed town a TOWN record can stand for (a variant shared by several towns stands for each).</summary>
    public Func<string, IReadOnlyList<string>> BaseTowns { get; }
    public IReadOnlyDictionary<string, string> TownNames { get; }
    /// <summary>Unique characters with personal task dialogue (the scan's analyze2 count).</summary>
    public int PersonalUniques { get; }
    /// <summary>Unique characters with a data bounty.</summary>
    public int BountyUniques { get; }
    /// <summary>The dialogues of the tasks of <see cref="GiverDialogues"/>, by DIALOGUE id.</summary>
    public IReadOnlyDictionary<string, DialogueInfo> Dialogues { get; }
    internal IReadOnlyDictionary<string, OfferDialogue> Offers { get; init; } = new Dictionary<string, OfferDialogue>();
    /// <summary>Unique characters whose entries have tasks -> their tasks' dialogues. The tracker copies these characters' locks of them.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> GiverDialogues { get; }
    /// <summary>Every person a storyline wants carried in (record id) -> their name as the player reads it.</summary>
    public IReadOnlyDictionary<string, string> TargetNames { get; }

    /// <summary>Listed entries in a group.</summary>
    public int Count(QuestGroup g) => Listed.Count(e => e.Group == g);
    public bool IsQuestCharacter(string recordId) => BySubject.ContainsKey(recordId) || WantedBy.ContainsKey(recordId);
}
