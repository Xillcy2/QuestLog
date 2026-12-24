using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Tests;

public class OptionsTests
{
    [Fact]
    public void HideWorldButtonKeepsShortcut()
    {
        Assert.True(new SettingsPage().ToOptions().ShowWorldButton);
        var options = new SettingsPage { ShowWorldButton = false }.ToOptions();
        Assert.False(options.ShowWorldButton);
        Assert.NotNull(options.Hotkey);
    }

    [Fact]
    public void DefaultsAndGroups()
    {
        var o = new QuestLog.Options { Groups = ["Bounties"] };
        Assert.True(o.Shows(QuestGroup.Bounties));
        Assert.False(o.Shows(QuestGroup.Recruits));
        Assert.Equal(SpoilerMode.Places, new QuestLog.Options().Spoilers);
        Assert.True(new QuestLog.Options().Shows(QuestGroup.Recruits));                      // every group on by default
        // case does not matter; an unknown name is ignored
        Assert.True(new QuestLog.Options { Groups = ["turnins", "Nonsense"] }.Shows(QuestGroup.TurnIns));
    }
}
