using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Tests;

public class SpoilerTests
{
    [Fact]
    public void ModesDecideWhatShows()
    {
        var w = new FakeWorld(); var j = new Journal();
        bool Shown(QuestEntry e, SpoilerMode mode) => Spoilers.Shown(e, mode, w.Discovered, j.Met);
        var homed = new QuestEntry { Id = "Storylines:moll", Group = QuestGroup.Storylines, Title = "Moll", Subject = "moll",
            HomeTowns = ["flotsam"] };
        var roamer = homed with { Id = "Storylines:r", Subject = "r", HomeTowns = [] };

        Assert.True(Shown(homed, SpoilerMode.Everything));
        Assert.False(Shown(homed, SpoilerMode.Places));
        w.Found.Add("flotsam");
        Assert.True(Shown(homed, SpoilerMode.Places));
        Assert.False(Shown(homed, SpoilerMode.People));
        Assert.False(Shown(roamer, SpoilerMode.Places));     // no home: the met rule
        j.Met.Add("r");
        Assert.True(Shown(roamer, SpoilerMode.Places));
    }

    [Fact]
    public void AMapShowsUnderEverySettingAndNamesOnlyFoundPlaces()
    {
        var w = new FakeWorld(); var j = new Journal();
        var map = new QuestEntry { Id = "Exploration:m", Group = QuestGroup.Exploration, Title = "Map", Subject = "m", Revealed = ["stack", "shark"],
            Gives = "Reveals Stack, Shark" };
        foreach (var mode in Enum.GetValues<SpoilerMode>()) Assert.True(Spoilers.Shown(map, mode, w.Discovered, j.Met));   // nobody "meets" a map

        var cat = new Catalog([map], new Dictionary<string, string> { ["stack"] = "Stack", ["shark"] = "Shark" }, 0, 0);
        var snap = new QuestSnapshot(new Dictionary<string, EntryState> { [map.Id] = new(QuestStatus.Available, "", true, null) },
            new HashSet<string>(), new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<Meitou.Simulation.CharacterId, LoadedNpc>(),
            new Dictionary<Meitou.Simulation.CharacterId, LiveBounty>(), new Dictionary<string, System.Numerics.Vector3> { ["shark"] = new(5, 0, 5) },
            null, 1, discovered: new HashSet<string> { "stack" });
        Assert.Equal("Reveals Stack and 1 place you haven't found", snap.RevealsText(map, cat, SpoilerMode.Places));
        Assert.Equal("Reveals Stack, Shark", snap.RevealsText(map, cat, SpoilerMode.Everything));
        Assert.Null(snap.PositionOf(map, SpoilerMode.Places));                                // Shark is not found: no pin there
        Assert.NotNull(snap.PositionOf(map, SpoilerMode.Everything));
    }

    [Fact]
    public void ASnapshotAnswersForANewSettingBeforeTheNextOne()            // settings change while paused, when no tick runs
    {
        var homed = new QuestEntry { Id = "Storylines:moll", Group = QuestGroup.Storylines, Title = "Moll", Subject = "moll",
            HomeTowns = ["flotsam"] };
        var snap = new QuestSnapshot(new Dictionary<string, EntryState> { [homed.Id] = new(QuestStatus.Available, "", false, null) },
            new HashSet<string>(), new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<Meitou.Simulation.CharacterId, LoadedNpc>(),
            new Dictionary<Meitou.Simulation.CharacterId, LiveBounty>(), new Dictionary<string, System.Numerics.Vector3>(), null, 1,
            mode: SpoilerMode.People);
        Assert.False(snap.IsShown(homed, SpoilerMode.People));
        Assert.True(snap.IsShown(homed, SpoilerMode.Everything));
    }
}
