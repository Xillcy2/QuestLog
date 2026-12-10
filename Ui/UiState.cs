using QuestLog.Live;
namespace QuestLog.Ui;

/// <summary>
/// Tracks pending selection changes until a simulation tick publishes them.
/// </summary>
sealed class UiState
{
    /// <summary>The fallback window's group of tracked entries (the tab has its TRACKED list instead).</summary>
    internal const string TrackedGroup = "Tracked";
    internal static readonly UiState Current = new();

    public string Group { get; set; } = nameof(Data.QuestGroup.Storylines);
    public string? Entry { get; set; }
    internal string? MapObjective { get; set; }
    internal JournalPage Page { get; private set; }
    internal Data.QuestGroup? Category { get; set; }
    internal bool ChallengesOpen { get; set; }
    internal bool FullIndex { get; set; }
    readonly Dictionary<JournalPage, string?> selections = new();

    internal void Switch(JournalPage page)
    {
        if (Page == page) return;
        selections[Page] = Entry;
        Page = page;
        Entry = selections.GetValueOrDefault(page);
    }
    public bool ShowDone { get; set; }
    public bool ShowUnavailable { get; set; }
    public bool NearMe { get; set; }
    /// <summary>The search box's text: entries whose title, place, faction or wants hold it.</summary>
    public string Search { get; set; } = "";
    /// <summary>Clicks not yet in the snapshot: entry id -> tracked.</summary>
    public Dictionary<string, bool> PendingTracks { get; } = new(StringComparer.Ordinal);
    int session;

    /// <summary>
    /// Starts over when a snapshot of another world arrives (a new game or another save): clicks made in the old one never reached its journal,
    /// and its selection may not exist in this one.
    /// </summary>
    public void Follow(QuestSnapshot snap)
    {
        if (snap.IsEmpty || snap.Session == session) return;
        session = snap.Session;
        PendingTracks.Clear();
        Entry = null;
        MapObjective = null;
        selections.Clear();
        Page = JournalPage.Journal;
        Category = null;
        FullIndex = false;
        ChallengesOpen = false;
    }

    /// <summary>The tracked entries: the snapshot's, with the clicks it doesn't have yet.</summary>
    public HashSet<string> Tracked(QuestSnapshot snap) { Follow(snap); return Overlay(snap.Tracked, PendingTracks); }

    public IReadOnlySet<string> Marked(QuestSnapshot snap) => snap.Marked;

    static HashSet<string> Overlay(IReadOnlySet<string> published, Dictionary<string, bool> pending)
    {
        foreach (var (id, on) in pending.ToList()) if (published.Contains(id) == on) pending.Remove(id);
        var set = new HashSet<string>(published, StringComparer.Ordinal);
        foreach (var (id, on) in pending)
        {
            if (on) set.Add(id);
            else set.Remove(id);
        }
        return set;
    }
}
