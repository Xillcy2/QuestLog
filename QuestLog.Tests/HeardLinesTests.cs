using QuestLog.Ui;
namespace QuestLog.Tests;

/// <summary>
/// What a said line files (<see cref="HeardLines.Filing"/>, shared by lines shown in the window and last lines said as bubbles) and which bubble is the
/// last line's own (<see cref="HeardLines.NewBubbleText"/>).
/// </summary>
public class HeardLinesTests
{
    [Fact]
    public void AGiversLineIsKeptWithTheGiverAndTheyAreMet()
    {
        var (heard, met) = HeardLines.Filing("moll", "moll", null, "Find my brother.");
        Assert.Equal([("moll", "Find my brother.")], heard);
        Assert.Equal(["moll"], met);
    }

    [Fact]
    public void AnInterjectorsLineIsKeptWithTheGiverUnderTheirName()
    {
        var (heard, met) = HeardLines.Filing("moll", null, "Ruka", "He owes us.");
        Assert.Equal([("moll", "Ruka: He owes us.")], heard);
        Assert.Equal(["moll"], met);

        // the interjector is a quest person too: kept once, with the giver; both met
        (heard, met) = HeardLines.Filing("moll", "ruka", "Ruka", "He owes us.");
        Assert.Equal([("moll", "Ruka: He owes us.")], heard);
        Assert.Equal(["moll", "ruka"], met);
    }

    [Fact]
    public void ALineOfAQuestPersonInSomeoneElsesConversationIsKeptWithThem()
    {
        var (heard, met) = HeardLines.Filing(null, "ruka", "Ruka", "Not you again.");
        Assert.Equal([("ruka", "Not you again.")], heard);
        Assert.Equal(["ruka"], met);
    }

    [Fact]
    public void ALineWithNoTextStillCountsAsMetAndNobodyElseFilesNothing()
    {
        var (heard, met) = HeardLines.Filing("moll", "moll", null, "");
        Assert.Empty(heard);
        Assert.Equal(["moll"], met);

        (heard, met) = HeardLines.Filing(null, null, "Guard", "Move along.");
        Assert.Empty(heard);
        Assert.Empty(met);
    }

    [Fact]
    public void TheLastLinesBubbleIsTheNewOne()
    {
        (string, long, bool, bool, int) said = ("Bring me his head.", 120, false, false, 3), old = ("Hello.", 60, false, false, 3);
        Assert.Equal("Bring me his head.", HeardLines.NewBubbleText(null, said));       // nothing showing before
        Assert.Equal("Bring me his head.", HeardLines.NewBubbleText(old, said));        // replaced the bubble showing before
        Assert.Equal("", HeardLines.NewBubbleText(old, old));                           // the line put up none (no text): the old one is not it
        Assert.Equal("", HeardLines.NewBubbleText(old, null));                          // the speaker is not in the world
        Assert.Equal("", HeardLines.NewBubbleText(null, null));
    }
}
