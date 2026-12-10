using System.Numerics;
using System.Text;
using Meitou.Data.Ui;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
using Meitou.Simulation.Factions;
namespace QuestLog.Ui;

/// <summary>Fills the QUESTS tab's bindings from the catalog and the snapshot (docs/design.md §8). Pure: tested offline.</summary>
static partial class TabView
{
    /// <summary>NEAR ME: entries within this many world units of the squad's middle, about 2 km (the button says so).</summary>
    internal const float NearRadius = 20000;
    /// <summary>A person this close to a town's centre is "in" it (about 250 m).</summary>
    const float InTown = 2500;
    /// <summary>The description lists this many turn-in points, nearest first.</summary>
    const int TurnInsListed = 6;
    static readonly string Gold = Palette.Tag(Palette.Gold), Ink = Palette.Tag(Palette.Ink), Muted = Palette.Tag(Palette.Muted);
    static readonly string Faded = Palette.Tag(Palette.ListFaded), Selected = Palette.Tag(Palette.ListSelected);
    /// <summary>The description names at most this many of the people a storyline wants, with where they are.</summary>
    const int WantedListed = 6;
    /// <summary>The base game's own files: "From" names only the mods.</summary>
    static readonly HashSet<string> CoreFiles = new(["gamedata.base", "rebirth.mod", "Newwworld.mod", "Dialogue.mod"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Game text treats "#" plus six hex digits as a colour: a "#" from data or the player is doubled.</summary>
    static string Esc(string s) => s.Replace("#", "##");

    /// <summary>What shows instead of a hidden place (<see cref="QuestSnapshot.HidesPlace"/>): in the lists, and in the description.</summary>
    internal const string AskBarkeep = "Ask a barkeep",
        NotKnown = "Not known. If you have their wanted poster, a barkeep may know (Bounty Dossiers).";

    /// <summary>Why an entry of the group is not listed (the first filter it fails).</summary>
    internal enum Hidden { No, Spoiler, Done, Unavailable, Far, Search }

    internal static Hidden Why(QuestEntry e, Catalog cat, QuestSnapshot snap, UiState ui, Options o, IReadOnlySet<string> marked)
    {
        if (!snap.IsShown(e, o.Spoilers)) return Hidden.Spoiler;
        var status = snap.StatusOf(e, marked);
        if (!ui.ShowDone && status == QuestStatus.Done) return Hidden.Done;
        if (!ui.ShowUnavailable && status == QuestStatus.Unavailable) return Hidden.Unavailable;
        if (ui.NearMe && snap.PlayerCentre is not null && !(DistanceTo(snap, e, o.Spoilers) <= NearRadius)) return Hidden.Far;
        if (ui.Search.Trim() is { Length: > 0 } text && !Matches(e, cat, snap, o.Spoilers, text)) return Hidden.Search;
        return Hidden.No;
    }

    static float? DistanceTo(QuestSnapshot snap, QuestEntry e, SpoilerMode mode) =>
        snap.PlayerCentre is { } c && snap.PositionOf(e, mode) is { } p ? QuestSnapshot.Flat(c, p) : null;

    /// <summary>A map is searched by the places the spoiler setting lets it name, so a search can't find what an undiscovered town has.</summary>
    static bool Matches(QuestEntry e, Catalog cat, QuestSnapshot snap, SpoilerMode mode, string text) =>
        new[] { snap.TitleOf(e), snap.HidesPlace(e) ? "" : e.Where, e.FactionName, e.PostedBy, e.Wants, snap.PeopleNamesOf(e, cat),
                e.Group == QuestGroup.Exploration ? snap.RevealsText(e, cat, mode) : e.Gives }
            .Concat(e.Tasks.SelectMany(t => new[] { t.Wants, t.Gives }))
            .Any(s => s.Contains(text, StringComparison.OrdinalIgnoreCase));

    static int Rank(QuestStatus s) => s switch { QuestStatus.Available => 0, QuestStatus.Unknown => 1, QuestStatus.Unavailable => 2, _ => 3 };

    /// <summary>The group's candidates: its listed entries and random bounties, or (the fallback window's "Tracked") the tracked entries.</summary>
    static IEnumerable<QuestEntry> Candidates(Catalog cat, QuestSnapshot snap, Options o, string group, IReadOnlySet<string> tracked) =>
        (group == UiState.TrackedGroup ? tracked.Select(id => snap.Find(cat, id)).OfType<QuestEntry>()
            : snap.Listed(cat).Where(e => e.Group.ToString() == group))
            .Where(e => o.Shows(e.Group));

    /// <summary>The group's listed entries: unfinished first, nearest first under NEAR ME, editor and test records last, then by title.</summary>
    internal static List<QuestEntry> Visible(Catalog cat, QuestSnapshot snap, UiState ui, Options o, string group, IReadOnlySet<string> tracked,
        IReadOnlySet<string> marked)
    {
        var list = Candidates(cat, snap, o, group, tracked).Where(e => Why(e, cat, snap, ui, o, marked) == Hidden.No);
        var ordered = list.OrderBy(e => Rank(snap.StatusOf(e, marked)));
        if (ui.NearMe) ordered = ordered.ThenBy(e => DistanceTo(snap, e, o.Spoilers) ?? float.MaxValue);
        return [.. ordered.ThenBy(e => e.Internal).ThenBy(e => RecordNames.SortKey(snap.TitleOf(e)), StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(e => e.Id, StringComparer.Ordinal)];
    }

    /// <summary>The group names the tab lists: the groups switched on (the TRACKED list on the right holds the tracked entries).</summary>
    internal static List<string> Groups(Options o) => [.. Enum.GetValues<QuestGroup>().Where(o.Shows).Select(g => g.ToString())];

    /// <summary>
    /// The Details column: Done or Unavailable when so, else what tells entries of the group apart (a bounty's amount, how many steps of a
    /// storyline are done, a recruit's price, what a turn-in point takes, how many places a map reveals), and the distance under NEAR ME.
    /// </summary>
    internal static string Details(QuestEntry e, QuestStatus status, QuestSnapshot snap, float? far)
    {
        string what = status switch
        {
            QuestStatus.Done => "Done",
            QuestStatus.Unavailable => "Unavailable",
            _ => e.Group switch
            {
                QuestGroup.Bounties => e.Bounty > 0 ? Money.Format(e.Bounty) : "",
                QuestGroup.Storylines or QuestGroup.Factions => snap.StepsOf(e) is { } steps && Steps.Progress(steps) is { Length: > 0 } progress
                    ? progress : e.Tasks.Count > 1 ? $"{e.Tasks.Count} tasks" : "",
                QuestGroup.Recruits => e.Cost > 0 ? Money.Format(e.Cost) : "",
                QuestGroup.TurnIns => e.BountyDesk && e.BuysPrisoners ? "both" : e.BountyDesk ? "bounties" : e.BuysPrisoners ? "slaves" : "",
                QuestGroup.Exploration => e.Revealed.Count switch { 0 => "", 1 => "1 place", var n => $"{n} places" },
                _ => "",
            },
        };
        string distance = far is { } d ? Distance.Format(d) : "";
        return what.Length > 0 && distance.Length > 0 ? $"{what}, {distance}" : what + distance;
    }

    static void Check(UiBindings b, string button, bool on) =>
        b.Properties[button] = new Dictionary<string, string> { ["Checked"] = on ? "true" : "false" };

    internal static string Describe(Catalog cat, QuestSnapshot snap, QuestEntry e, Options o, IReadOnlySet<string> marked, bool includeTitle = true)
    {
        var s = snap.States.GetValueOrDefault(e.Id);
        var t = new StringBuilder();
        void Row(string label, string value)
        {
            if (value.Length > 0) t.Append(Muted).Append(label).Append(": ").Append(Ink).Append(Esc(value)).Append('\n');
        }
        string Near(Vector3 at) => snap.NearestKnownTown(at, cat) is not { } n ? "out in the world (Show on map)"
            : n.Distance <= InTown ? $"in {n.Town}" : $"{Distance.Format(n.Distance)} from {n.Town}";

        string faction = e.Group == QuestGroup.TurnIns ? "" : e.FactionName;
        if (includeTitle) t.Append(Gold).Append(Esc(snap.TitleOf(e))).Append(Muted).Append("  (").Append(Palette.Tag(Palette.Of(e.Group)))
            .Append(RecordNames.Capitalised(Labels.Singular(e.Group))).Append(Muted).Append(faction.Length > 0 ? ", " + Esc(faction) : "")
            .Append(")\n");
        if (e.Members.Count > 0)
        {
            Row("People here", RecordNames.Listing(snap.MembersOf(e, cat)
                .Select(m => m.FactionName.Length > 0 ? $"{snap.TitleOf(m)} ({m.FactionName})" : snap.TitleOf(m)), 8));
        }
        else if (snap.HidesPlace(e)) Row("Where", NotKnown);
        else if (!e.Live && e.Group != QuestGroup.Exploration) Row("Lives in", e.Where.Length > 0 ? e.Where : "no fixed home");
        if (s?.LivePosition is { } now) Row("Where now", Near(now));
        else if (s?.LastSeen is { } seen) Row("Last seen", Near(seen));
        Row("Wanted by", e.PostedBy);
        var steps = snap.StepsOf(e);
        if (e.Tasks.Count > 1 || steps is not null)
        {
            string progress = steps is null ? "" : Steps.Progress(steps);
            t.Append(Muted).Append(steps is null ? "Tasks" : "Steps").Append(progress.Length > 0 && e.Tasks.Count > 1 ? $" ({progress})" : "").Append(":\n");
            for (int i = 0; i < e.Tasks.Count; i++)
            {
                var task = e.Tasks[i];
                var state = steps is not null && i < steps.Length ? steps[i] : StepState.Unknown;
                string text = state is StepState.Done or StepState.Closed or StepState.Later ? Muted : Ink;
                t.Append(text).Append(i + 1).Append(". ");
                if (Steps.Word(state) is { Length: > 0 } word) t.Append(Palette.Tag(StepColour(state))).Append(word).Append("  ").Append(text);
                t.Append(Esc(task.Wants.Length > 0 ? task.Wants : "Talk to them"));
                if (task.Gives.Length > 0) t.Append(Muted).Append(". Gives: ").Append(text).Append(Esc(task.Gives));
                t.Append('\n');
            }
        }
        else
        {
            Row("Wants", e.Tasks.Count == 1 ? e.Tasks[0].Wants : e.Wants);
            Row("Gives", e.Group == QuestGroup.Exploration ? snap.RevealsText(e, cat, o.Spoilers) : e.Tasks.Count == 1 ? e.Tasks[0].Gives : e.Gives);
        }
        if (e.Targets.Count > 0) Row("Where they are", WantedText(cat, snap, e, Near, o.Spoilers));
        if (e.Group == QuestGroup.Bounties) Row("Turn in at", TurnInText(cat, snap, e, o));
        var status = snap.StatusOf(e, marked);
        string reason = marked.Contains(e.Id) ? "marked done by you" : snap.Marked.Contains(e.Id) ? "" : s?.Reason ?? "";
        if (s is not null) Row("Status", reason.Length > 0 ? $"{status} ({reason})" : status.ToString());
        if (snap.Heard.TryGetValue(e.Subject, out var lines) && lines.Count > 0)
            t.Append(Muted).Append("What they said:\n").Append(Ink).Append(string.Join("\n", lines.TakeLast(3).Select(l => $"\"{Esc(l)}\"")))
                .Append('\n');
        if (e.Source.Length > 0 && !CoreFiles.Contains(e.Source)) Row("From", e.Source);
        return t.ToString().TrimEnd('\n');
    }

    static System.Numerics.Vector4 StepColour(StepState s) => s switch
    {
        StepState.Done => Palette.StepDone,
        StepState.Open => Palette.StepOpen,
        _ => Palette.Muted,
    };

    /// <summary>
    /// The people a storyline wants carried in, with how they are: where they were seen ("in Stack", "2.3 km from Stack"), dead, or imprisoned;
    /// the ones not seen yet only counted at the end (their names are in the task already). "" when nobody is seen, dead or imprisoned: the row
    /// would only repeat the task.
    /// </summary>
    static string WantedText(Catalog cat, QuestSnapshot snap, QuestEntry e, Func<Vector3, string> near, SpoilerMode mode)
    {
        // Only people you met, unless the setting is Everything: their fate and place are learnt from the world, not from the data.
        bool Known(string t) => mode == SpoilerMode.Everything || snap.Met.Contains(t);
        string NameOf(string t) => cat.BySubject.GetValueOrDefault(t)?.FirstOrDefault() is { } x ? snap.TitleOf(x) : cat.TargetNames.GetValueOrDefault(t, t);
        string? How(string t, WantedPerson? p) => p?.State switch
        {
            UniqueState.Dead => p.At is { } at ? $"dead, {near(at)}" : "dead",
            UniqueState.Imprisoned => "imprisoned",
            _ when snap.HiddenPlaces.Contains(t) => "ask a barkeep",
            _ => p?.At is { } at2 ? near(at2) : null,
        };
        var known = e.Targets.Select(t => (Name: NameOf(t), How: Known(t) ? How(t, snap.Wanted.GetValueOrDefault(t)) : null,
                State: snap.Wanted.GetValueOrDefault(t)?.State))
            .Where(p => p.How is not null).OrderBy(p => p.State is UniqueState.Dead or UniqueState.Imprisoned ? 1 : 0).ToList();
        if (known.Count == 0) return "";
        int unseen = e.Targets.Count - known.Count;
        string text = string.Join("; ", known.Take(WantedListed).Select(p => $"{p.Name}: {p.How}"));
        if (known.Count > WantedListed) text += $"; +{known.Count - WantedListed} more";
        return unseen == 0 ? text : $"{text}; {unseen} not seen yet";
    }

    /// <summary>
    /// The turn-in points that pay a bounty, nearest first, with how far each is from the squad; places the spoiler setting hides are only counted.
    /// </summary>
    static string TurnInText(Catalog cat, QuestSnapshot snap, QuestEntry e, Options o)
    {
        var all = snap.TurnInPointsFor(e, cat, snap.PlayerCentre);
        if (all.Count == 0) return "no turn-in point found in the data";
        var shown = all.Where(p => snap.IsShown(p, o.Spoilers)).ToList();
        int hidden = all.Count - shown.Count;
        string unfound = hidden == 1 ? "1 in a place you haven't found" : $"{hidden} in places you haven't found";
        if (shown.Count == 0) return $"only in places you haven't found yet ({hidden})";
        string Point(QuestEntry p) => (snap.PlayerCentre is { } c && snap.PositionOf(p, o.Spoilers) is { } at
                ? $"{p.Where} ({Distance.Format(QuestSnapshot.Flat(c, at))})" : p.Where)
            + (snap.PeopleNamesOf(p, cat) is { Length: > 0 } names ? ": " + names : "");
        string text = string.Join("; ", shown.Take(TurnInsListed).Select(Point));
        if (shown.Count > TurnInsListed) text += $"; +{shown.Count - TurnInsListed} more";
        return hidden > 0 ? $"{text} (and {unfound})" : text;
    }
}
