namespace QuestLog.Tests;

public class SmokeTests
{
    [Fact]
    public void ModTypeExists() => Assert.NotNull(typeof(QuestLog.QuestLogMod));
}
