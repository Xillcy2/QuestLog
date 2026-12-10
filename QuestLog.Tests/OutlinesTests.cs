using System.Numerics;
using Meitou.Simulation;
using QuestLog.Data;
using QuestLog.Ui;
namespace QuestLog.Tests;

public class OutlinesTests
{
    [Fact]
    public void RecoloursKnownAndAddsNearQuestNpcs()
    {
        var a = new CharacterId(1, 1); var b = new CharacterId(2, 1); var far = new CharacterId(3, 1);
        var list = new List<(CharacterId Id, Vector4 Colour)> { (a, Vector4.One) };
        var quest = new Dictionary<CharacterId, (QuestGroup Group, Vector3 At)> { [a] = (QuestGroup.Bounties, Vector3.Zero),
            [b] = (QuestGroup.Recruits, new(10, 0, 0)), [far] = (QuestGroup.Storylines, new(9999, 0, 0)) };
        Outlines.Merge(list, quest, Vector3.Zero, 500);
        Assert.Equal(2, list.Count);
        Assert.Equal(MapPins.Colour(QuestGroup.Bounties, true), list.Single(x => x.Id == a).Colour);
        Assert.Contains(list, x => x.Id == b);
    }

    [Fact]
    public void AtMostFourColours()      // each outline colour is one more mask pass on the GPU (docs/design.md §10)
    {
        var colours = Enum.GetValues<QuestGroup>().Select(Outlines.Colour).Distinct().ToList();
        Assert.True(colours.Count <= 4, $"{colours.Count} outline colours");
        Assert.Equal(MapPins.Colour(QuestGroup.Bounties, true), Outlines.Colour(QuestGroup.Bounties));
    }
}
