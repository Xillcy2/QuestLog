using Meitou.Data.Ui;
using QuestLog.Data;
using QuestLog.Live;
using QuestLog.Ui;

namespace QuestLog.Tests;

public class QuestContinuationTests
{
    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 2)]
    public void EncyclopediaGroupsADeathGatedChainAndKeepsSameNamedIndependentContacts(bool extraSpawn, int aliases)
    {
        var data = new QData();
        data.Add(new QRecord("reward", "DIALOG_ACTION", "") { Ints = { ["action name"] = 9 } });
        data.Add(new QRecord("lead", "DIALOGUE", "Expedición").With("lines", "handoff"));
        data.Add(new QRecord("handoff", "DIALOGUE_LINE", "").With("effects", "reward", 150));
        for (int i = 0; i < 5; i++)
        {
            data.Add(new QRecord($"c{i}", "CHARACTER", "Capitana Nerea", "Expedition.mod")
                { Bools = { ["unique"] = true } }.With("dialogue", "lead"));
            var squad = new QRecord($"s{i}", "SQUAD_TEMPLATE", "").With("leader", $"c{i}");
            // c4 has the same name and dialogue but can appear independently.
            if (i is > 0 and < 4)
            {
                squad.With("world state", $"dead{i}", 1);
                data.Add(new QRecord($"dead{i}", "WORLD_EVENT_STATE", "").With("NPC is", $"c{i - 1}", 0));
            }
            data.Add(squad);
        }
        if (extraSpawn) data.Add(new QRecord("other", "SQUAD_TEMPLATE", "").With("leader", "c1"));

        var catalog = CatalogBuilder.Build(data);
        Assert.Equal(5, catalog.Count(QuestGroup.Storylines));
        Assert.Equal(aliases, catalog.EncyclopediaRoots.Count);
        const string current = "Storylines:c3";
        Assert.Single(catalog.BySubject["c3"]);
        Assert.Equal(["lead"], catalog.GiverDialogues["c3"]);

        var snapshot = new QuestSnapshot(catalog.Listed.ToDictionary(e => e.Id,
            e => new EntryState(QuestStatus.Available, "", true, null)), new HashSet<string>(), new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<Meitou.Simulation.CharacterId, LoadedNpc>(), new Dictionary<Meitou.Simulation.CharacterId, LiveBounty>(),
            new Dictionary<string, System.Numerics.Vector3>(), null, 5) { Learned = new HashSet<string> { current } };
        var ui = new UiState { Category = QuestGroup.Storylines };
        ui.Switch(JournalPage.Discover);
        var bindings = new UiBindings();
        TabView.Fill(bindings, catalog, "", snapshot, ui, new Options());
        var rows = bindings.Lists["QuestEntries"].Where(row => row.Id.StartsWith("Storylines:", StringComparison.Ordinal)).ToList();
        Assert.Equal(5 - aliases, rows.Count);
        Assert.Equal(current, rows[0].Id);
        Assert.Contains(rows, row => row.Id == "Storylines:c4");
    }
}
