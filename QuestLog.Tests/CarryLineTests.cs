using System.Numerics;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Live;
using QuestLog.Ui;
namespace QuestLog.Tests;

public class CarryLineTests
{
    static readonly CharacterId Seta = new(5, 1), Ruka = new(7, 1), Random = new(6, 1);

    static Catalog Cat() => new([
        new QuestEntry { Id = "Bounties:seta", Group = QuestGroup.Bounties, Title = "Seta", Subject = "seta", Bounty = 40000,
            FactionName = "Holy Nation", PostedBy = "Shek Kingdom", TurnIns = ["TurnIns:town:admag", "TurnIns:town:squin"] },
        new QuestEntry { Id = "TurnIns:town:admag", Group = QuestGroup.TurnIns, Title = "Hundred Guardian", Where = "Admag", HomeTowns = ["admag"] },
        new QuestEntry { Id = "TurnIns:town:squin", Group = QuestGroup.TurnIns, Title = "Hundred Guardian", Where = "Squin", HomeTowns = ["squin"] },
        new QuestEntry { Id = "Storylines:moll", Group = QuestGroup.Storylines, Title = "Moll", Subject = "moll", Targets = ["seta"],
            Where = "Flotsam" },
        new QuestEntry { Id = "Recruits:ruka", Group = QuestGroup.Recruits, Title = "Ruka", Subject = "ruka" },
    ], new Dictionary<string, string>(), 1, 1);

    static QuestSnapshot Snap(bool setaDead = false, LiveBounty? live = null) => new(
        Cat().Entries.ToDictionary(e => e.Id, _ => new EntryState(QuestStatus.Available, "", true, null)), new HashSet<string>(),
        new Dictionary<string, IReadOnlyList<string>>(),
        new Dictionary<CharacterId, LoadedNpc> { [Seta] = new(Seta, "seta", QuestGroup.Bounties, setaDead),
            [Ruka] = new(Ruka, "ruka", QuestGroup.Recruits) },
        live is null ? new Dictionary<CharacterId, LiveBounty>() : new Dictionary<CharacterId, LiveBounty> { [live.Id] = live },
        new Dictionary<string, Vector3> { ["admag"] = new(10000, 0, 0), ["squin"] = new(40000, 0, 0) }, null, 1);

    [Fact]
    public void NamesTheBountyTheNearestTurnInAndWhoWantsThem()
    {
        var (line, tip) = CarryLine.Text(Cat(), Snap(), Seta, from: new Vector3(38000, 0, 0))!.Value;
        Assert.Equal("Carrying Seta: c.40,000 bounty. Nearest turn-in: Squin (200 m)", line);   // nearest to the carrier, not the first by id
        Assert.Contains("Wanted by Shek Kingdom", tip);
        Assert.Contains("Moll wants them (Flotsam)", tip);
    }

    [Fact]
    public void ABodyPaysHalf()
    {
        var (line, _) = CarryLine.Text(Cat(), Snap(setaDead: true), Seta)!.Value;
        Assert.StartsWith("Carrying Seta: c.20,000 bounty for the body", line);
    }

    [Fact]
    public void ACarriedQuestPersonNobodyWantsGetsNoLine()          // was "Carrying Ruka: wanted by " with nothing after it
    {
        Assert.Null(CarryLine.Text(Cat(), Snap(), Ruka));
    }

    [Fact]
    public void ARandomBountySaysWhoPostedIt()
    {
        var snap = Snap(live: new LiveBounty(Random, "x", "Dust Boss", 2000, "United Cities"));
        Assert.Equal("Carrying Dust Boss: c.2,000 bounty (United Cities)", CarryLine.Text(Cat(), snap, Random)!.Value.Line);
        Assert.Null(CarryLine.Text(Cat(), snap, new CharacterId(9, 9)));
    }
}
