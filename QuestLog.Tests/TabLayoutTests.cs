using Meitou.Data.Ui;
using QuestLog.Ui;
namespace QuestLog.Tests;

public class TabLayoutTests
{
    const string Overview = @"E:\SteamLibrary\steamapps\common\Kenshi\data\gui\layout\Kenshi_OverviewWindow.layout";
    static string ModLayout => Path.Combine(AppContext.BaseDirectory, "QuestsTab.layout");

    [Fact]
    public void AddsTheTabLastAndOnlyOnce()
    {
        var overview = MyGuiReader.ReadLayout(Overview);
        var tab = TabLayout.LoadTab(ModLayout);
        var once = TabLayout.WithTab(overview, tab, out int index);
        Assert.Equal(7, index);                                 // MAP 0 ... AI 6, QUESTS 7
        var again = TabLayout.WithTab(once, tab, out int index2);
        Assert.Equal(7, index2);
        Assert.Single(again.Widgets, w => w.Name == TabLayout.TabName);
        Assert.Equal(0, TabLayout.IndexOf(once, TabLayout.MapTabName));             // Show on map finds the map by name
        Assert.Equal(7, TabLayout.IndexOf(once, TabLayout.TabName));
        Assert.Equal(-1, TabLayout.IndexOf(once, "NoSuchTab"));
    }
}
