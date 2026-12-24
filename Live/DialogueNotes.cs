namespace QuestLog.Live;

// Reuse the journal's per-save sets and bounded transcripts. The key includes the
// dialogue and the individual speaker, since shared templates can offer different jobs.
internal static class DialogueNotes
{
    internal const string Recent = "QuestLog/Recent";
    internal const string RecentRow = "recent:";
    internal static void Remember(Journal journal, string key, string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        if (!journal.Heard.TryGetValue(Recent, out var order)) journal.Heard[Recent] = order = [];
        order.Remove(key);
        order.Insert(0, key);
        if (order.Count > Journal.MaxHeard)
        {
            string oldest = order[^1];
            order.RemoveAt(order.Count - 1);
            if (!journal.Learned.Contains(oldest)) journal.Heard.Remove(oldest);
        }
        journal.AddHeard(key, line);
    }

    internal const string Prefix = "offer/";
    internal const string RowPrefix = "task:Dialogue:";
    internal static string Key(string root, string character, string name) =>
        $"{Prefix}{Uri.EscapeDataString(root)}/{Uri.EscapeDataString(character)}/{name}";
    internal static void Record(Journal journal, string key, string text, bool start, bool reward)
    {
        if (reward)
        {
            if (journal.Learned.Contains(key)) journal.Marked.Add(key);
            return;
        }
        if (start) { journal.Marked.Remove(key); journal.Pursued.Add(key); }
        if (text.Length == 0 && !start) return;
        journal.Learned.Add(key);
        journal.AddHeard(key, text);
    }

    internal static (string, string, string, string)[] Rows(Journal j) =>
        j.Learned.Where(k => k.StartsWith(Prefix, StringComparison.Ordinal) && !j.Marked.Contains(k))
            .OrderByDescending(j.Pursued.Contains).ThenBy(k => k, StringComparer.Ordinal)
            .Select(k => (k, (j.Pursued.Contains(k) ? "Task · " : "Lead · ") + k.Split('/', 4).Last(),
                j.Pursued.Contains(k) ? "In progress" : "Dialogue lead",
                string.Join("\n\n", j.Heard.GetValueOrDefault(k, [])))).ToArray();
}
