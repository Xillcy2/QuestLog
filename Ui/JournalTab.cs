using Meitou.Data.Ui;
using QuestLog.Data;
using QuestLog.Live;

namespace QuestLog.Ui;

internal enum JournalPage { Journal, Discover, Completed }

static partial class TabView
{
    internal static readonly string[] JournalPages = ["QuestJournal", "QuestDiscover", "QuestCompleted"];
    internal const string CategoryPrefix = "category:";
    internal const string ChallengesRow = "challenges";
    internal static string CategoryButton(QuestGroup g) => "QuestCategory" + g;

    sealed record JournalKey(Catalog Cat, QuestSnapshot Snap, Options Options, JournalPage Page, QuestGroup? Group,
        string Pinned, string Marked);
    sealed record JournalRow(QuestEntry Entry, QuestActivity Activity);
    sealed class JournalCache
    {
        internal JournalKey? Key;
        internal List<JournalRow> Rows = [];
        internal List<JournalRow>? FormattedRows;
        internal int Selection;
        internal List<UiListItem> List = [];
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UiState, JournalCache> cacheByWindow = new();

    static List<JournalRow> JournalRows(Catalog cat, QuestSnapshot snap, UiState ui, Options options,
        IReadOnlySet<string> pinned, IReadOnlySet<string> marked, JournalCache cache)
    {
        var key = new JournalKey(cat, snap, options, ui.Page, ui.Category,
            string.Join("\n", pinned.Order(StringComparer.Ordinal)), string.Join("\n", marked.Order(StringComparer.Ordinal)));
        if (key == cache.Key) return cache.Rows;
        var entries = snap.Listed(cat).Concat(pinned.Select(id => snap.Find(cat, id)).OfType<QuestEntry>())
            .DistinctBy(e => e.Id).Where(e => options.Shows(e.Group) && (ui.Page == JournalPage.Discover || snap.IsShown(e, options.Spoilers)
                || snap.Learned.Contains(e.Id) || snap.Carried.ContainsKey(e.Id)));
        if (ui.Page == JournalPage.Discover)
            entries = entries.Where(e => ui.Category == e.Group && !e.Internal);
        if (ui.Page == JournalPage.Completed)
            entries = entries.Where(e => pinned.Contains(e.Id) || snap.Started.Contains(e.Id) || snap.Pursued.Contains(e.Id) || marked.Contains(e.Id));

        var rows = entries.Select(e => new JournalRow(e, QuestActivity.Of(cat, snap, e, options.Spoilers, pinned, marked)))
            .Where(r => ui.Page switch
            {
                JournalPage.Journal => r.Activity.State is Activity.TurnIn or Activity.InProgress or Activity.Pinned
                    || (r.Activity.State == Activity.Lead && snap.Learned.Contains(r.Entry.Id)),
                JournalPage.Completed => r.Activity.State is Activity.Done or Activity.Closed,
                _ => true,
            });
        var ordered = rows.OrderBy(r => r.Activity.State).ThenBy(r => r.Entry.Internal);
        cache.Rows = ordered.ThenBy(r => RecordNames.SortKey(snap.TitleOf(r.Entry)), StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.Entry.Id, StringComparer.Ordinal).ToList();
        cache.Key = key;
        return cache.Rows;
    }

    static Dictionary<string, string> Surface(string color) => new()
    {
        ["ImageTexture"] = "QuestLogTownMap.png",
        ["Colour"] = color,
    };

    internal static bool CanPursue(QuestSnapshot snap, Options options, QuestEntry entry) =>
        options.Shows(entry.Group) && entry is { Group: QuestGroup.Storylines, Internal: false, Tasks.Count: > 0 }
        && entry.Subject.Length > 0 && snap.Learned.Contains(entry.Id)
        && snap.IsShown(entry, options.Spoilers) && !snap.HidesPlace(entry) && !snap.Started.Contains(entry.Id)
        && !snap.Pursued.Contains(entry.Id) && snap.StatusOf(entry, snap.Marked) == QuestStatus.Available;

    static void ShowCombat(UiBindings b, QuestSnapshot snap, Challenge challenge, bool allowAccept)
    {
        b.Text["QuestTitle"] = Ink + Esc(challenge.Title);
        int progress = snap.ChallengeProgress.GetValueOrDefault(challenge.Id);
        b.Text["QuestObjective"] = Ink + $"{progress}/{challenge.Target} · {Money.Format(challenge.Reward)}";
        b.Text["QuestDescription"] = Ink + Esc(challenge.Description);
        b.Hidden.Add("QuestMapButton");
        if (allowAccept && !snap.ChallengeProgress.ContainsKey(challenge.Id))
            b.Text["QuestTrackButton"] = "ACCEPT";
        else b.Hidden.Add("QuestTrackButton");
    }

    static string StateLabel(JournalRow row) => row.Activity.State switch
    {
        Activity.TurnIn => "Ready to turn in",
        Activity.InProgress => "In progress",
        Activity.Pinned => "Pinned",
        Activity.Lead => "Dialogue lead",
        Activity.Closed => "Closed",
        Activity.Done => "Completed",
        _ => Labels.Singular(row.Entry.Group),
    };

    internal static void Fill(UiBindings b, Catalog? cat, string catalogStatus, QuestSnapshot snap, UiState ui, Options o)
    {
        foreach (var name in JournalPages.Concat(["QuestTrackButton", "QuestMapButton"]))
        {
            b.Disabled.Remove(name);
            b.Actions[name] = name;
        }
        for (int i = 0; i < JournalPages.Length; i++) Check(b, JournalPages[i], (int)ui.Page == i);

        b.Properties["QuestListSurface"] = Surface("0.13 0.115 0.10 1");
        b.Properties["QuestDetailSurface"] = Surface("0.19 0.16 0.14 1");
        b.Text["QuestObjective"] = "";
        if (cat is null || snap.IsEmpty)
        {
            b.Lists["QuestEntries"] = [];
            b.Text["QuestTitle"] = "Quest Log";
            b.Text["QuestDescription"] = cat is null ? catalogStatus : "Waiting for the world...";
            b.Hidden.UnionWith(["QuestTrackButton", "QuestMapButton"]);
            return;
        }

        var pinned = ui.Tracked(snap);
        var marked = ui.Marked(snap);
        if (ui.Category is { } category && !o.Shows(category)) ui.Category = null;
        var cache = cacheByWindow.GetOrCreateValue(ui);
        var rows = JournalRows(cat, snap, ui, o, pinned, marked, cache);
        if (ui.Page == JournalPage.Discover)
        {
            var index = new List<UiListItem>();
            bool Learned(QuestEntry e) => snap.IsShown(e, o.Spoilers)
                && (snap.Learned.Contains(e.Id) || pinned.Contains(e.Id) || snap.Started.Contains(e.Id)
                    || snap.Carried.ContainsKey(e.Id) || snap.Pursued.Contains(e.Id) || snap.StatusOf(e, marked) == QuestStatus.Done);
            var references = rows.GroupBy(r => cat.EncyclopediaId(r.Entry.Id), StringComparer.Ordinal)
                .Select(group => group.OrderByDescending(r => Learned(r.Entry))
                    .ThenBy(r => r.Activity.State)
                    .ThenByDescending(r => snap.States.GetValueOrDefault(r.Entry.Id)?.LivePosition is not null)
                    .ThenByDescending(r => r.Entry.Id == group.Key)
                    .First()).ToList();
            foreach (var group in Enum.GetValues<QuestGroup>().Where(g => g != QuestGroup.TurnIns && o.Shows(g)))
            {
                string label = (ui.Category == group ? "− " : "+ ") + Labels.Plural(group);
                index.Add(new UiListItem(CategoryPrefix + group, Gold + Esc(label)));
                if (ui.Category != group) continue;
                index.AddRange(references.Where(r => Learned(r.Entry)).Select(r =>
                    new UiListItem(r.Entry.Id, "    " + Ink + Esc(snap.TitleOf(r.Entry)))));
                var undiscovered = references.Where(r => !Learned(r.Entry)).ToList();
                if (undiscovered.Count == 0) continue;
                index.Add(new UiListItem("undiscovered", "    " + Muted + "Undiscovered"));
                index.AddRange(undiscovered.Select(r => new UiListItem(r.Entry.Id, "       " + Muted + Esc(r.Entry.Title))));
            }
            index.Insert(0, new UiListItem(ChallengesRow, Gold + (ui.ChallengesOpen ? "− Challenges" : "+ Challenges")));
            if (ui.ChallengesOpen)
            {
                index.InsertRange(1, Challenges.All.Select(c => new UiListItem(c.Id,
                    "    " + (snap.ChallengeProgress.ContainsKey(c.Id) ? Ink : Muted) + Esc(c.Title))));

                var challenges = cat.Listed.Where(e => CanPursue(snap, o, e)
)
                    .OrderBy(snap.TitleOf, StringComparer.CurrentCultureIgnoreCase)
                    .Select(e => new UiListItem(e.Id, "    " + Ink + Esc(snap.TitleOf(e))));
                index.InsertRange(1 + Challenges.All.Length, challenges);
            }
            if (snap.Heard.TryGetValue(DialogueNotes.Recent, out var recent))
            {
                index.Insert(0, new UiListItem(DialogueNotes.Recent, Gold + (ui.FullIndex ? "− Recent dialogue" : "+ Recent dialogue")));
                if (ui.FullIndex)
                    index.InsertRange(1, recent.Where(snap.Heard.ContainsKey).Select(key =>
                        new UiListItem(DialogueNotes.RecentRow + key, Ink + Esc(key.Split('/', 4).Last() + " · " +
                            snap.Heard[key].FirstOrDefault()))));
            }
            var challenge = ui.ChallengesOpen && ui.Entry is { } selectedId && snap.Find(cat, selectedId) is { } candidate
                && CanPursue(snap, o, candidate) ? candidate : null;
            b.Lists["QuestEntries"] = index;
            var reference = ui.Entry is { } refId
                ? references.FirstOrDefault(r => cat.EncyclopediaId(r.Entry.Id) == cat.EncyclopediaId(refId))
                : null;
            var selectedIdInList = ui.ChallengesOpen ? ui.Entry : reference?.Entry.Id ?? ui.Entry;
            b.SelectedItems["QuestEntries"] = index.FindIndex(item => item.Id == selectedIdInList);
            b.Text["QuestTitle"] = Gold + (challenge is not null ? Esc(snap.TitleOf(challenge)) : ui.ChallengesOpen ? "Challenges" : "Encyclopedia");
            b.Text["QuestObjective"] = Ink + (challenge is not null ? "Speak to " + Esc(snap.TitleOf(challenge)) + " about their work." : ui.ChallengesOpen
                ? "Talk to people you meet to uncover leads you can pursue here."
                : "Expand a category. Entries in gray have not been discovered.");
            b.Text["QuestDescription"] = "";
            if (!ui.ChallengesOpen && reference is not null)
            {
                bool learned = Learned(reference.Entry);
                b.Text["QuestTitle"] = (learned ? Ink : Muted) + Esc(learned ? snap.TitleOf(reference.Entry) : reference.Entry.Title);
                b.Text["QuestObjective"] = learned ? "" : Muted + "Undiscovered";
                if (learned) b.Text["QuestDescription"] = Describe(cat, snap, reference.Entry, o, marked, includeTitle: false);
            }
            b.Hidden.Add("QuestMapButton");
            if (ui.FullIndex && ui.Entry?.StartsWith(DialogueNotes.RecentRow, StringComparison.Ordinal) == true &&
                snap.Heard.TryGetValue(ui.Entry[DialogueNotes.RecentRow.Length..], out var lines))
            {
                string key = ui.Entry[DialogueNotes.RecentRow.Length..];
                b.Text["QuestTitle"] = Gold + Esc(key.Split('/', 4).Last());
                b.Text["QuestObjective"] = Ink + "Recent dialogue";
                b.Text["QuestDescription"] = Ink + Esc(string.Join("\n\n", lines));
                b.Text["QuestTrackButton"] = "TRACK";
                return;
            }
            if (ui.ChallengesOpen && Challenges.Find(ui.Entry) is { } combat)
                ShowCombat(b, snap, combat, allowAccept: true);
            else if (challenge is null) b.Hidden.Add("QuestTrackButton");
            else b.Text["QuestTrackButton"] = "PURSUE";
            return;
        }
        var activeChallenges = Challenges.All.Where(challenge =>
            snap.ChallengeProgress.ContainsKey(challenge.Id) && snap.ChallengePaid.Contains(challenge.Id) == (ui.Page == JournalPage.Completed)).ToList();
        var tasks = ui.Page == JournalPage.Journal && snap.Tasks is { } feed
            ? feed.OrderBy(pair => pair.Key == "Dialogue").ThenBy(pair => pair.Key, StringComparer.Ordinal)
                .SelectMany(pair => pair.Value.Select(t => (Id: $"task:{pair.Key}:{t.Id}", Task: t))).ToList()
            : [];
        if (ui.Entry is null || (!tasks.Any(t => t.Id == ui.Entry) && !activeChallenges.Any(c => c.Id == ui.Entry)
            && rows.All(r => r.Entry.Id != ui.Entry)))
            ui.Entry = tasks.Count > 0 ? tasks[0].Id : activeChallenges.FirstOrDefault()?.Id ?? rows.FirstOrDefault()?.Entry.Id;
        int selected = rows.FindIndex(r => r.Entry.Id == ui.Entry);

        if (rows != cache.FormattedRows || selected != cache.Selection)
        {
            cache.FormattedRows = rows;
            cache.Selection = selected;
            cache.List = rows.Select((r, i) =>
            {
                string title = snap.TitleOf(r.Entry);
                string tone = i == selected ? Gold
                    : r.Activity.State is Activity.Lead or Activity.Closed or Activity.Done ? Muted : Ink;
                string label = r.Activity.Destination is { } destination ? $"Turn in: {destination.Title}" : StateLabel(r);
                if (r.Activity.Destination is null && snap.HidesPlace(r.Entry) &&
                    r.Activity.State is Activity.Pinned or Activity.Lead) label = AskBarkeep;
                if (r.Activity.State == Activity.Lead)
                    return new UiListItem(r.Entry.Id, tone + "Lead · " + Esc(title));
                return new UiListItem(r.Entry.Id, tone + Esc(title) + "   " + Muted + Esc(label));
            }).ToList();
        }
        var list = tasks.Count == 0 && activeChallenges.Count == 0 ? cache.List :
            tasks.Select(t => new UiListItem(t.Id, (ui.Entry == t.Id ? Gold : Ink) + Esc(t.Task.Title)))
                .Concat(activeChallenges.Select(c => new UiListItem(c.Id, (ui.Entry == c.Id ? Gold : Ink) + Esc(c.Title))))
                .Concat(cache.List).ToList();
        b.Lists["QuestEntries"] = list;
        b.SelectedItems["QuestEntries"] = list.FindIndex(item => item.Id == ui.Entry);
        int indexTask = tasks.FindIndex(t => t.Id == ui.Entry);
        if (indexTask >= 0)
        {
            var task = tasks[indexTask].Task;
            b.Text["QuestTitle"] = Gold + Esc(task.Title);
            b.Text["QuestObjective"] = Ink + Esc(task.Objective);
            b.Text["QuestDescription"] = Ink + Esc(task.Details);
            b.Hidden.Add("QuestMapButton");
            if (tasks[indexTask].Id.StartsWith(DialogueNotes.RowPrefix, StringComparison.Ordinal))
                b.Text["QuestTrackButton"] = "DISMISS";
            else b.Hidden.Add("QuestTrackButton");
            return;
        }
        if (activeChallenges.FirstOrDefault(c => c.Id == ui.Entry) is { } chosen)
        {
            ShowCombat(b, snap, chosen, allowAccept: false);
            return;
        }
        b.Text["QuestTrackButton"] = "PIN";
        if (selected < 0)
        {
            b.Text["QuestTitle"] = Gold + (ui.Page == JournalPage.Completed ? "History" : "Active Quests");
            b.Text["QuestDescription"] = Ink + (ui.Page switch
                {
                    JournalPage.Journal => "Your journal is empty. Pick up a job, follow a lead, or take a bounty to start your journal.",
                    JournalPage.Completed => "Finished or closed entries will appear here.",
                    _ => "No leads have been revealed in this category.",
                });
            b.Hidden.UnionWith(["QuestTrackButton", "QuestMapButton"]);
            return;
        }

        var row = rows[selected];
        var entry = row.Entry;
        b.Text["QuestTitle"] = Gold + Esc(snap.TitleOf(entry));
        string next = row.Activity.State == Activity.Lead ? "Follow up with the speaker." : row.Activity.Next;
        if (row.Activity.Payout is { } payout) next += $"  ·  {Money.Format(payout)}";
        b.Text["QuestObjective"] = (row.Activity.State == Activity.TurnIn ? Gold : Muted) + Esc(StateLabel(row))
            + (next.Length == 0 ? "" : "\n" + Ink + Esc(next));
        b.Text["QuestDescription"] = Describe(cat, snap, entry, o, marked, includeTitle: false);
        b.Text["QuestTrackButton"] = pinned.Contains(entry.Id) ? "UNPIN" : "PIN";
        if (snap.PositionOf(row.Activity.Destination ?? entry, o.Spoilers) is null) b.Disabled.Add("QuestMapButton");
        if (ui.Page == JournalPage.Completed) b.Hidden.UnionWith(["QuestMapButton", "QuestTrackButton"]);
    }
}
