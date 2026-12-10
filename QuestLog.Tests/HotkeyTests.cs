using Meitou.Game.Host.Input;
using QuestLog.Ui;
namespace QuestLog.Tests;

public class HotkeyTests
{
    [Theory]
    [InlineData(Key.U, false, false, false, Hotkey.Act.Open)]
    [InlineData(Key.U, false, false, true, Hotkey.Act.Close)]
    [InlineData(Key.U, true, false, false, Hotkey.Act.Pass)]      // Ctrl+U is not ours
    [InlineData(Key.U, false, true, false, Hotkey.Act.Pass)]      // typing in a text box
    [InlineData(Key.J, false, false, false, Hotkey.Act.Pass)]
    public void Decides(Key key, bool ctrl, bool editing, bool shown, Hotkey.Act expected) =>
        Assert.Equal(expected, Hotkey.Decide(key, ctrl, editing, shown));

    [Theory]
    [InlineData(false, true, false, false, true)]
    [InlineData(true, true, false, false, false)]     // the game used the key (U bound to one of its actions)
    [InlineData(false, false, false, false, false)]   // interface hidden
    [InlineData(false, true, true, false, false)]     // title screen
    [InlineData(false, true, false, true, false)]     // the host reserved U
    public void OnlyWhenTheGameLeavesTheKey(bool handled, bool uiVisible, bool title, bool reserved, bool expected) =>
        Assert.Equal(expected, Hotkey.Ours(handled, uiVisible, title, reserved));
}
