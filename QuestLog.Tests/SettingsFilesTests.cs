using System.Reflection;
using Meitou.Game.Host.Input;
using Meitou.Modding;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Tests;

/// <summary>
/// The Mod settings page (<see cref="SettingsPage"/>) stays in step with <see cref="QuestLog.Options"/>: every setting has its row, the choice lists
/// the code maps are the ones the page shows, every key it offers is a key, and the page's defaults are the options' defaults.
/// </summary>
public class SettingsFilesTests
{
    static SettingAttribute Row(string property) => typeof(SettingsPage).GetProperty(property)!.GetCustomAttribute<SettingAttribute>()!;

    [Fact]
    public void EverySettingHasARowOnThePage()
    {
        var rows = typeof(SettingsPage).GetProperties().Where(p => p.GetCustomAttribute<SettingAttribute>() is not null).Select(p => p.Name).ToHashSet();
        foreach (var p in typeof(QuestLog.Options).GetProperties().Where(p => p.CanWrite && p.Name != nameof(QuestLog.Options.Groups)))
            Assert.Contains(p.Name, rows);
        foreach (var g in Enum.GetNames<QuestGroup>()) Assert.Contains(g, rows);                 // one switch per group
        Assert.All(rows, r => Assert.False(string.IsNullOrWhiteSpace(Row(r).Hint), $"{r} has no hint"));
    }

    [Fact]
    public void TheChoicesTheCodeMapsAreThePagesChoices()
    {
        Assert.Equal(SettingsPage.SpoilerChoices, Row(nameof(SettingsPage.Spoilers)).Options);
        Assert.Equal(Enum.GetValues<SpoilerMode>().Length, SettingsPage.SpoilerChoices.Length);  // in SpoilerMode's order
        Assert.Equal(SettingsPage.KeyChoices, Row(nameof(SettingsPage.OpenKey)).Options);
        Assert.Equal(SettingsPage.DiscoverChoices, Row(nameof(SettingsPage.DiscoverWithin)).Options);
        foreach (string k in SettingsPage.KeyChoices.Where(k => k != "Off"))
            Assert.Equal(Enum.Parse<Key>(k), new QuestLog.Options { OpenKey = k }.Hotkey);
        Assert.Null(new QuestLog.Options { OpenKey = "Off" }.Hotkey);
    }

    [Fact]
    public void ThePagesDefaultsAreTheOptionsDefaults()
    {
        var page = new SettingsPage().ToOptions(); var defaults = new QuestLog.Options();
        Assert.Empty(page.Changed());
        Assert.Equal(defaults.Groups, page.Groups);
    }

    [Fact]
    public void ThePageSetsEveryOption()
    {
        var o = new SettingsPage { Spoilers = "Everything", OpenKey = "O", MapPins = false, TownPlan = false, NearbyAlerts = false, DoneMessages = false,
            Outlines = false, CarryLine = false, TurnIns = false, Exploration = false, DiscoverWithin = "Within 300 m" }.ToOptions();
        Assert.Equal(SpoilerMode.Everything, o.Spoilers);
        Assert.Equal(Key.O, o.Hotkey);
        Assert.False(o.MapPins || o.TownPlan || o.NearbyAlerts || o.DoneMessages || o.Outlines || o.CarryLine);
        Assert.False(o.Shows(QuestGroup.TurnIns));
        Assert.False(o.Shows(QuestGroup.Exploration));
        Assert.True(o.Shows(QuestGroup.Bounties));
        Assert.Equal(["spoilers Everything", "mapPins False", "townPlan False", "outlines False", "carryLine False", "doneMessages False",
            "nearbyAlerts False", "discoverWithin 3000", "openKey O", "TurnIns off", "Exploration off"], o.Changed());
    }
}
