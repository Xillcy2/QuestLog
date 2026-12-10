using Meitou.Data;
namespace QuestLog.Data;

/// <summary>Builds the catalog once on a background thread after the data load; the parts read <see cref="Current"/>.</summary>
public static class CatalogStore
{
    static volatile Catalog? current;
    static volatile string status = "Reading quests...";
    public static Catalog? Current => current;
    public static string Status => status;

    public static void Start(GameDatabase db, Action<string> log, Action<string> error) => Task.Run(() =>
    {
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var built = CatalogBuilder.Build(GameData.From(db));
            current = built;
            status = Summary(built);
            log($"catalog: {status} ({clock.ElapsedMilliseconds} ms)");
        }
        catch (Exception e) { status = "The quest list could not be read: " + e.Message; error($"catalog failed: {e}"); }
    });

    public static string Summary(Catalog c) =>
        string.Join(", ", Enum.GetValues<QuestGroup>().Select(g => $"{g} {c.Count(g)}"))
            + $"; personal uniques {c.PersonalUniques}, bounty uniques {c.BountyUniques}";
}
