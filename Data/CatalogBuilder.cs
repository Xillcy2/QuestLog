namespace QuestLog.Data;

/// <summary>Builds the quest catalog from game data (docs/design.md §4). Pure; runs on a background thread.</summary>
public static class CatalogBuilder
{
    /// <summary>
    /// A dialogue more characters answer with than this is generic: only its lines limited to a character ("is character") count, for them.
    /// </summary>
    public const int SharedMax = 6;
    /// <summary>"Where" names at most this many towns.</summary>
    const int WhereMax = 4;
    /// <summary>A turn-in point names at most this many of its people (<see cref="QuestEntry.PeopleNames"/>).</summary>
    internal const int TurnInNamesMax = 3;
    /// <summary>"NPC is" values of a world state that mean a storyline's target is gone (as <c>UniqueState</c>): dead, imprisoned.</summary>
    const int NpcIsDead = 0, NpcIsImprisoned = 2;

    public const string BountyWants = "Bring them to a turn-in point, alive or dead (a body pays half)";

    static readonly HashSet<Category> StoryCategories = [Category.DeliverPerson, Category.ReactsToCarriedPerson, Category.DeliverItem,
        Category.GivesItem, Category.GivesMoney, Category.BodyguardContract, Category.WarOrPeace];
    static readonly HashSet<Category> RecruitCategories = [Category.Recruit, Category.HireForMoney];
    static readonly HashSet<Category> TurnInCategories = [Category.BountyTurnIn, Category.PrisonerSlaveService];
    /// <summary>
    /// The services in which someone pays the player for people: a slaver buying slaves (DA 41, CHOOSE_SLAVES_SELLING: "the price the slaver pays",
    /// MeitouClient DialogueSystem.CharacterTrade) and a prisoner sold (DA 50). Not DA 42 (the player buys a slave free) nor bail (47 police chiefs
    /// offer it beside bounty pay on the owner's load order).
    /// </summary>
    static readonly HashSet<string> TakesPrisoners = ["PLAYER_SELL_PRISONERS", "CHOOSE_SLAVES_SELLING"];
    /// <summary>Dialogue actions that hand the player something (a line with one, or an item or better relations, is a reward line).</summary>
    static readonly HashSet<string> RewardActions = ["GIVE_MONEY", "PAY_BOUNTY", "INCREASE_FACTION_RANK", "JOIN_SQUAD_FAST", "JOIN_SQUAD_WITH_EDIT",
        "END_WAR"];

    /// <summary>
    /// Whether a line hands over a reward: an item, money, better relations, a rank, a recruit, a bounty paid or peace. Worse relations alone are not
    /// one (a line that sours relations is often the refusal branch).
    /// </summary>
    public static bool IsRewardLine(Facts f) => f.Rew.Any(r => r.Kind switch
    {
        RewKind.Give => true,
        RewKind.Relations => r.Value > 0,
        RewKind.Action => RewardActions.Contains(r.What),
        _ => false,
    });

    /// <summary>A character's dialogues added up: their categories, and the facts of each dialogue (each dialogue is one task).</summary>
    sealed class CharacterFacts
    {
        public readonly HashSet<Category> Categories = [];
        public readonly SortedDictionary<string, List<Facts>> ByDialogue = new(StringComparer.Ordinal);
        public IEnumerable<Facts> All => ByDialogue.Values.SelectMany(f => f);

        public void Add(string dialogue, IEnumerable<Facts> facts)
        {
            if (!ByDialogue.TryGetValue(dialogue, out var list)) ByDialogue[dialogue] = list = [];
            list.AddRange(facts);
        }
    }

    /// <summary>The id of a town's turn-in point.</summary>
    public static string TurnInPointId(string town) => $"TurnIns:town:{town}";

    /// <summary>
    /// The entry's title: the name without its tokens; a name that is only tokens ("/HNNAME/", a random Holy Nation name at spawn) takes the name of
    /// its squad (one it leads first, by squad id; editor and test names skipped), else "&lt;faction&gt; member", else "Unnamed &lt;kind&gt;". The
    /// tab shows the spawn's own name once the tracker sees it (<see cref="QuestEntry.NameAtSpawn"/>).
    /// </summary>
    public static string DisplayName(QRecord r, QData d, Ownership own, QuestGroup? group = null)
    {
        if (!RecordNames.IsTokenOnly(r.Name)) return RecordNames.Clean(r.Name);
        var squad = own.SquadsOf.GetValueOrDefault(r.Id, []).Order(StringComparer.Ordinal).Select(d.Find).OfType<QRecord>()
            .OrderBy(s => s.Ref("leader").Any(e => e.Target == r.Id) ? 0 : 1)
            .Select(s => RecordNames.Strip(s.Name)).FirstOrDefault(n => n.Length > 0 && !RecordNames.LooksInternal(n));
        if (squad is not null) return RecordNames.Capitalised(squad);
        if (own.FactionOf(d, r, r.Id) is { } f && RecordNames.Strip(d.NameOf(f)) is { Length: > 0 } faction)
            return $"{(faction.StartsWith("The ", StringComparison.Ordinal) ? faction[4..] : faction)} member";
        return group switch
        {
            QuestGroup.Storylines => "Unnamed quest giver",
            QuestGroup.Bounties => "Unnamed bounty target",
            QuestGroup.TurnIns => "Unnamed turn-in",
            QuestGroup.Recruits => "Unnamed recruit",
            QuestGroup.Factions => "Unnamed faction contact",
            _ => "Unnamed",
        };
    }

    public static Catalog Build(QData d)
    {
        var own = Ownership.Build(d);
        var characters = new Dictionary<string, CharacterFacts>(StringComparer.Ordinal);
        var turnInKinds = new Dictionary<string, HashSet<Category>>(StringComparer.Ordinal);
        var prisonerBuyers = new HashSet<string>(StringComparer.Ordinal);
        var rankGivers = new HashSet<string>(StringComparer.Ordinal);
        CharacterFacts FactsOf(string c) => characters.TryGetValue(c, out var p) ? p : characters[c] = new CharacterFacts();
        // What the steps rules need of each dialogue (Live.Steps): whether it starts locked, its reward lines, and the other dialogues that lock it.
        var dialogueInfo = new Dictionary<string, DialogueInfo>(StringComparer.Ordinal);
        var offers = new Dictionary<string, OfferDialogue>(StringComparer.Ordinal);
        var lockedBy = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var root in d.OfType("DIALOGUE"))
        {
            if (root.Name.Contains("Unfinished", StringComparison.Ordinal)) continue;
            var nodes = Classifier.Walk(d, root);
            var classified = Classifier.Classify(d, nodes);
            var limit = Classifier.Restrict(nodes.Take(1));
            var owners = limit.Count > 0 ? limit : own.DialogueSpeakers.GetValueOrDefault(root.Id, []);
            dialogueInfo[root.Id] = new DialogueInfo(root.Bools.GetValueOrDefault("locked"),
                nodes.Zip(classified.Facts).Where(x => IsRewardLine(x.Second)).Select(x => x.First.Id).ToHashSet(StringComparer.Ordinal));
            dialogueInfo[root.Id] = dialogueInfo[root.Id] with
            {
                ClosesAfterReward = ClosesAfterReward(d, root, nodes.Zip(classified.Facts).ToDictionary(x => x.First.Id, x => x.Second)),
            };
            foreach (var target in nodes.SelectMany(n => n.Ref("locks")).Select(e => e.Target).Where(t => t != root.Id))
            {
                if (!lockedBy.TryGetValue(target, out var lockers)) lockedBy[target] = lockers = new(StringComparer.Ordinal);
                lockers.Add(root.Id);
            }
            if (OfferDialogue.Relevant(classified))
                offers[root.Id] = new(nodes.Zip(classified.Facts).Where(x => OfferDialogue.StartsWork(x.Second))
                    .Select(x => x.First.Id).ToHashSet(StringComparer.Ordinal), dialogueInfo[root.Id].RewardLines);
            var categories = Classifier.ForCharacter(d, nodes, classified);
            // Nothing a player would note. A dialogue with world-state gates and nothing else is kept: its gates mark a storyline's steps.
            if (categories.Count == 0) continue;
            bool asPrisoner = Classifier.SpokenAsPrisoner(classified);
            foreach (var kind in classified.Categories.Where(k => TurnInCategories.Contains(k) && !asPrisoner))
                foreach (var c in owners)
                {
                    if (!turnInKinds.TryGetValue(c, out var kinds)) turnInKinds[c] = kinds = [];
                    kinds.Add(kind);
                }
            if (!asPrisoner && classified.Rew.Any(r => r.Kind == RewKind.Action && TakesPrisoners.Contains(r.What))) prisonerBuyers.UnionWith(owners);
            if (categories.Contains(Category.FactionRank)) rankGivers.UnionWith(owners);
            if (owners.Count > SharedMax)
            {
                foreach (var n in nodes.Skip(1))
                    foreach (var e in n.Ref("is character"))
                    {
                        var p = FactsOf(e.Target);
                        p.Categories.UnionWith(categories);
                        p.Add(root.Id, [LineFacts.Of(d, n)]);
                    }
                // A generic dialogue: its reward lines for those characters are the lines that name them.
                dialogueInfo[root.Id] = dialogueInfo[root.Id] with
                {
                    RewardLines = nodes.Skip(1).Where(n => n.Ref("is character").Count > 0 && IsRewardLine(LineFacts.Of(d, n))).Select(n => n.Id)
                        .ToHashSet(StringComparer.Ordinal),
                };
                continue;
            }
            foreach (var c in owners)
            {
                var p = FactsOf(c);
                p.Categories.UnionWith(categories);
                p.Add(root.Id, classified.Facts);
            }
        }

        var entries = new List<QuestEntry>();
        // A stray "(override)" record no placed town lists stays itself (Ownership.FoldTowns): it is named as the town it varies.
        string PlainName(string t) => Ownership.PlaceName(RecordNames.Clean(d.NameOf(t)));
        var townNames = d.OfType("TOWN").SelectMany(t => own.BaseTowns(t.Id)).Distinct(StringComparer.Ordinal)
            .ToDictionary(t => t, PlainName, StringComparer.Ordinal);
        string TownName(string t) => townNames.GetValueOrDefault(t) ?? PlainName(t);
        string WhereOf(IEnumerable<string> towns) => RecordNames.Listing(towns.Select(TownName), WhereMax);
        string FactionName(string? id) => id is null ? "" : RecordNames.Clean(d.NameOf(id));
        QuestEntry Base(string id, QuestGroup g, QRecord r)
        {
            var homes = own.HomeTowns(r.Id);
            string? faction = own.FactionOf(d, r, r.Id);
            return new()
            {
                Id = id, Group = g, Title = DisplayName(r, d, own, g), NameAtSpawn = RecordNames.IsTokenOnly(r.Name),
                Internal = RecordNames.LooksInternal(r.Name),
                Subject = r.Id, Source = r.Source, FactionId = faction, FactionName = FactionName(faction), HomeTowns = homes, Where = WhereOf(homes),
            };
        }

        // Turn-in people, one entry per person and town (not listed: bounties link through them by faction), then one listed turn-in point per town.
        var turnInPeople = new List<(QuestEntry Entry, IReadOnlySet<Category> Kinds)>();
        foreach (var (c, kinds) in turnInKinds.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            if (d.Find(c) is { } r)
                foreach (var town in own.HomeTowns(c))
                    turnInPeople.Add((Base($"TurnIns:{c}:{town}", QuestGroup.TurnIns, r) with
                    {
                        HomeTowns = [town], Where = WhereOf([town]), Listed = false,
                        Wants = TurnInWants(kinds.Contains(Category.BountyTurnIn), prisonerBuyers.Contains(c)),
                        Gives = TurnInGives(kinds.Contains(Category.BountyTurnIn), prisonerBuyers.Contains(c)),
                        BountyDesk = kinds.Contains(Category.BountyTurnIn), BuysPrisoners = prisonerBuyers.Contains(c),
                    }, kinds));
        entries.AddRange(turnInPeople.Select(p => p.Entry));
        var pointOfTown = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var town in turnInPeople.GroupBy(p => p.Entry.HomeTowns[0], StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var people = town.OrderBy(p => p.Entry.Internal)
                .ThenBy(p => RecordNames.SortKey(p.Entry.Title), StringComparer.OrdinalIgnoreCase).ToList();
            bool desk = people.Any(p => p.Entry.BountyDesk), buys = people.Any(p => p.Entry.BuysPrisoners);
            var factions = people.Select(p => p.Entry.FactionId).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
            string FactionsOf(Func<QuestEntry, bool> which) =>
                RecordNames.Listing(people.Where(p => which(p.Entry)).Select(p => FactionName(p.Entry.FactionId)), WhereMax);
            var gives = new List<string>();
            if (desk) gives.Add($"Pays bounties posted by {FactionsOf(p => p.BountyDesk)}");
            if (buys) gives.Add($"Buys slaves ({FactionsOf(p => p.BuysPrisoners)})");
            var sources = people.Select(p => p.Entry.Source).Distinct(StringComparer.Ordinal).ToList();
            string id = TurnInPointId(town.Key);
            pointOfTown[town.Key] = id;
            entries.Add(new QuestEntry
            {
                // Titled by its town: the people (in "People here") read alike in every town ("Guard, Paladin, ..."), the town tells them apart.
                Id = id, Group = QuestGroup.TurnIns, Title = TownName(town.Key),
                PeopleNames = RecordNames.Listing(people.OrderBy(p => p.Entry.BountyDesk ? 0 : 1).Select(p => p.Entry.Title), TurnInNamesMax),
                PaysFor = desk ? FactionsOf(p => p.BountyDesk) : "",
                HomeTowns = [town.Key], Where = TownName(town.Key), FactionIds = factions,
                FactionName = RecordNames.Listing(factions.Select(FactionName), WhereMax),
                Members = [.. people.Select(p => p.Entry.Id)], People = [.. people.Select(p => p.Entry.Subject).Distinct(StringComparer.Ordinal)],
                Wants = TurnInWants(desk, buys), Gives = string.Join(". ", gives), Internal = people.All(p => p.Entry.Internal),
                BountyDesk = desk, BuysPrisoners = buys,
                Source = sources.Count == 1 ? sources[0] : "",
            });
        }

        int personalUniques = 0;
        var giverDialogues = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (c, p) in characters.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (d.Find(c) is not { } r || !r.Bools.GetValueOrDefault("unique")) continue;
            personalUniques++;
            var all = p.All.ToList();
            var targets = all.SelectMany(f => f.Req).Where(x => x.Kind == ReqKind.Carry)
                .Select(x => x.What).Distinct(StringComparer.Ordinal).ToList();
            var completing = all.SelectMany(f => f.Gates).Where(g => g.Value).Select(g => g.State).Distinct(StringComparer.Ordinal)
                .Where(s => d.Find(s) is { } ws && ws.Ref("NPC is").Any(e => targets.Contains(e.Target) && e.V0 is NpcIsDead or NpcIsImprisoned))
                .ToList();
            var shared = WithTasks(Base("", QuestGroup.Storylines, r), Tasks(d, p)) with { Cost = CostOf(all) };
            if (shared.Tasks.Count > 0) giverDialogues[c] = [.. shared.Tasks.SelectMany(t => t.Dialogues).Distinct(StringComparer.Ordinal)];
            QuestEntry As(QuestGroup g) => shared with { Id = $"{g}:{c}", Group = g, Title = DisplayName(r, d, own, g) };
            if (p.Categories.Overlaps(StoryCategories))
                entries.Add(As(QuestGroup.Storylines) with { Targets = targets, CompletingStates = completing });
            if (p.Categories.Overlaps(RecruitCategories)) entries.Add(As(QuestGroup.Recruits));
            if (p.Categories.Contains(Category.FactionRank)) entries.Add(As(QuestGroup.Factions));
        }
        foreach (var c in rankGivers.Order(StringComparer.Ordinal))
            if (d.Find(c) is { } r && !r.Bools.GetValueOrDefault("unique") && characters.TryGetValue(c, out var p))
                entries.Add(WithTasks(Base($"Factions:{c}", QuestGroup.Factions, r), Tasks(d, p)) with { Cost = CostOf(p.All) });

        int bountyUniques = 0;
        foreach (var r in d.OfType("CHARACTER"))
        {
            long amount = r.Ints.GetValueOrDefault("bounty amount");
            var by = r.Ref("bounty factions").Select(e => e.Target).Distinct(StringComparer.Ordinal).ToList();
            if (amount <= 0 || by.Count == 0 || !r.Bools.GetValueOrDefault("unique")) continue;
            bountyUniques++;
            // Bounty desks of a posting faction; a faction with none still takes a prisoner where it buys them.
            var payers = turnInPeople.Where(t => t.Entry.FactionId is { } f && by.Contains(f)).ToList();
            var desks = payers.Where(t => t.Kinds.Contains(Category.BountyTurnIn)).ToList();
            var links = (desks.Count > 0 ? desks : payers).Select(t => pointOfTown[t.Entry.HomeTowns[0]]).Distinct(StringComparer.Ordinal).ToList();
            entries.Add(Base($"Bounties:{r.Id}", QuestGroup.Bounties, r) with
            {
                Bounty = amount, TurnIns = links, PostedBy = string.Join(", ", by.Select(FactionName)), Wants = BountyWants,
                Gives = $"{Money.Format(amount)} bounty ({Money.Format(amount / 2)} for the body)",
            });
        }

        foreach (var m in d.OfType("MAP_ITEM"))
        {
            var towns = m.Ref("towns").SelectMany(e => own.BaseTowns(e.Target)).Distinct(StringComparer.Ordinal).ToList();
            entries.Add(new QuestEntry
            {
                Id = $"Exploration:{m.Id}", Group = QuestGroup.Exploration, Title = RecordNames.Clean(m.Name), Subject = m.Id, Source = m.Source,
                Internal = RecordNames.LooksInternal(m.Name), Revealed = towns, Wants = "Buy or find this map", Gives = $"Reveals {WhereOf(towns)}",
            });
        }

        var kept = giverDialogues.Values.SelectMany(l => l).ToHashSet(StringComparer.Ordinal);
        var infos = dialogueInfo.Where(kv => kept.Contains(kv.Key))
            .ToDictionary(kv => kv.Key, kv => kv.Value with { ClosedByOthers = lockedBy.ContainsKey(kv.Key) }, StringComparer.Ordinal);
        var targetNames = entries.SelectMany(e => e.Targets).Distinct(StringComparer.Ordinal)
            .ToDictionary(t => t, t => d.Find(t) is { } r ? DisplayName(r, d, own) : RecordNames.Clean(d.NameOf(t)), StringComparer.Ordinal);
        return new Catalog(entries, townNames, personalUniques, bountyUniques, own.BaseTowns, infos, giverDialogues, targetNames,
            QuestContinuations.Find(d, own, entries, NpcIsDead)) { Offers = offers };
    }

    /// <summary>
    /// Whether every line that closes the dialogue (an "unlocks" list closes the one it is in; "lock this dialogue") is a reward line or reachable
    /// only through one; false when it has no reward line or no closing line.
    /// </summary>
    static bool ClosesAfterReward(QData d, QRecord root, IReadOnlyDictionary<string, Facts> facts)
    {
        bool Closes(QRecord n) => n.Ref("unlocks").Count > 0
            || facts.TryGetValue(n.Id, out var f) && f.Rew.Any(r => r is { Kind: RewKind.Action, What: "LOCK_THIS_DIALOG" });
        bool Rewards(QRecord n) => facts.TryGetValue(n.Id, out var f) && IsRewardLine(f);
        bool anyClosing = false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<QRecord>([root]);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (!seen.Add(n.Id)) continue;
            if (Rewards(n)) { anyClosing = true; continue; }        // past a reward: whatever closes it from here was after it
            if (Closes(n)) return false;                              // a way to close it without a reward (a refusal, the task handed out)
            foreach (var e in n.Ref("lines")) if (d.Find(e.Target) is { } next) stack.Push(next);
        }
        return anyClosing && facts.Values.Any(IsRewardLine);
    }

    /// <summary>The most a line of these asks you to pay (DA_TAKE_MONEY): a recruit's price, a fee; 0 when none.</summary>
    static long CostOf(IEnumerable<Facts> facts) =>
        facts.SelectMany(f => f.Rew).Where(r => r is { Kind: RewKind.Action, What: "TAKE_MONEY" }).Select(r => (long)r.Value).DefaultIfEmpty(0).Max();

    /// <summary>
    /// One task per dialogue that asks or gives something; dialogues that read the same are one task (with each of their ids): those that both ask
    /// and give first (the first is the entry's one-line summary), then those that only ask, then those that only give; by dialogue id within each.
    /// </summary>
    static List<QuestTask> Tasks(QData d, CharacterFacts p) =>
        p.ByDialogue.Select(kv => (Dialogue: kv.Key, Wants: EntryText.Wants(d, kv.Value), Gives: EntryText.Gives(d, kv.Value)))
            .Where(t => t.Wants.Length > 0 || t.Gives.Length > 0)
            .GroupBy(t => (t.Wants, t.Gives))
            .Select(g => new QuestTask(g.Key.Wants, g.Key.Gives) { Dialogues = [.. g.Select(t => t.Dialogue)] })
            .OrderBy(t => t.Wants.Length > 0 && t.Gives.Length > 0 ? 0 : t.Wants.Length > 0 ? 1 : 2).ToList();

    /// <summary>
    /// The entry with its tasks, and the first task as its one-line wants and gives ("... And 2 more tasks." when there are others).
    /// </summary>
    static QuestEntry WithTasks(QuestEntry e, List<QuestTask> tasks)
    {
        if (tasks.Count == 0) return e with { Tasks = tasks };
        string more = tasks.Count > 1 ? $". And {tasks.Count - 1} more task{(tasks.Count > 2 ? "s" : "")}" : "";
        return e with { Tasks = tasks, Wants = tasks[0].Wants.Length > 0 ? tasks[0].Wants + more : "", Gives = tasks[0].Gives };
    }

    static string TurnInWants(bool desk, bool buys) =>
        desk && buys ? "Carry a wanted person here, or bring someone to sell as a slave" : desk ? "Carry a wanted person here"
        : buys ? "Bring someone to sell as a slave" : "Talk to them about prisoners and slaves";

    static string TurnInGives(bool desk, bool buys) =>
        desk && buys ? "Bounty or slave payment" : desk ? "Bounty payment" : buys ? "Slave payment" : "";
}
