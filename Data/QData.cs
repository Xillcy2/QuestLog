namespace QuestLog.Data;

/// <summary>One entry of a record's reference list: the target and its three values.</summary>
public sealed record QRef(string Target, int V0 = 0, int V1 = 0, int V2 = 0);

/// <summary>A game record as the catalog reads it (a plain copy of what it needs from <c>GameRecord</c>).</summary>
public sealed class QRecord(string id, string type, string name, string source = "")
{
    public string Id { get; } = id;
    public string Type { get; } = type;
    public string Name { get; } = name;
    /// <summary>The file that defined it (gamedata.base, a mod's .mod).</summary>
    public string Source { get; } = source;
    public Dictionary<string, bool> Bools { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> Ints { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Strings { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<QRef>> Refs { get; } = new(StringComparer.Ordinal);

    public IReadOnlyList<QRef> Ref(string list) => Refs.TryGetValue(list, out var l) ? l : [];

    /// <summary>Adds a reference (fluent, for building test data).</summary>
    public QRecord With(string list, string target, int v0 = 0, int v1 = 0, int v2 = 0)
    {
        if (!Refs.TryGetValue(list, out var l)) Refs[list] = l = [];
        l.Add(new QRef(target, v0, v1, v2));
        return this;
    }
}

/// <summary>The records the catalog reads, by id and by type, plus the names of every other record.</summary>
public sealed class QData
{
    readonly Dictionary<string, QRecord> byId = new(StringComparer.Ordinal);
    readonly Dictionary<string, List<QRecord>> byType = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> names = new(StringComparer.Ordinal);

    public int Count => byId.Count;

    public void Add(QRecord r)
    {
        byId[r.Id] = r;
        names[r.Id] = r.Name;
        if (!byType.TryGetValue(r.Type, out var l)) byType[r.Type] = l = [];
        l.Add(r);
    }

    public void AddName(string id, string name) => names[id] = name;

    public QRecord? Find(string id) => byId.GetValueOrDefault(id);
    public IReadOnlyList<QRecord> OfType(string type) => byType.TryGetValue(type, out var l) ? l : [];
    public string NameOf(string id) => names.TryGetValue(id, out var n) ? n : $"<{id}>";
}
