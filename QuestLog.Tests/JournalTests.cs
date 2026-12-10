using QuestLog.Live;
namespace QuestLog.Tests;

public class JournalTests
{
    [Fact]
    public void PursuitSurvivesSaveAndDoesNotTrackTheQuest()
    {
        var journal = new Journal();
        Inbox.Pursue("story:synthetic");
        Inbox.Learn("story:other");
        Inbox.Drain(journal);
        using var save = new MemoryStream();
        journal.Write(save);
        save.Position = 0;
        var restored = Journal.Read(save, out _);
        Assert.Equal(["story:synthetic"], restored.Pursued);
        Assert.Empty(restored.Tracked);
        Assert.Equal(["story:other"], restored.Learned);

        // Version 4 had the identical prefix with no pursuit set at the end.
        byte[] old = save.ToArray()[..^44];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(old, 4);
        using var legacy = new MemoryStream(old);
        Assert.Empty(Journal.Read(legacy, out _).Pursued);
    }

    [Fact]
    public void RoundTripsAndCapsHeardLines()
    {
        var j = new Journal();
        j.Tracked.Add("Bounties:seta"); j.Met.Add("moll"); j.Announced.Add("Bounties:gorrillo");
        for (int i = 0; i < 30; i++) j.AddHeard("moll", $"line {i}");
        j.AddHeard("moll", "line 29");                         // duplicate ignored
        Assert.Equal(Journal.MaxHeard, j.Heard["moll"].Count);
        Assert.Equal("line 29", j.Heard["moll"][^1]);

        using var ms = new MemoryStream();
        j.Write(ms);
        ms.Position = 0;
        var back = Journal.Read(ms, out _);
        Assert.Equal(j.Tracked, back.Tracked);
        Assert.Equal(j.Met, back.Met);
        Assert.Equal(j.Announced, back.Announced);
        Assert.Equal(j.Heard["moll"], back.Heard["moll"]);
    }

    [Fact]
    public void KeepsMarksCollectedBountiesAndTrackedRandomBounties()
    {
        var j = new Journal();
        j.Marked.Add("Storylines:moll"); j.Collected.Add("seta");
        j.LiveBounties["Bounties:live:boss:Dust Boss"] = new("boss", "Dust Boss", 2000, "United Cities", new(1, 2, 3));
        using var ms = new MemoryStream();
        j.Write(ms);
        ms.Position = 0;
        var back = Journal.Read(ms, out _);
        Assert.Equal(j.Marked, back.Marked);
        Assert.Equal(j.Collected, back.Collected);
        Assert.Equal(j.LiveBounties["Bounties:live:boss:Dust Boss"], back.LiveBounties["Bounties:live:boss:Dust Boss"]);
    }

    [Fact]
    public void AnotherVersionReadsEmpty()
    {
        using var newer = new MemoryStream([99, 0, 0, 0]);
        Assert.Empty(Journal.Read(newer, out int version).Tracked);
        Assert.Equal(99, version);

        using var v3 = new MemoryStream();                                        // a save of an older QuestLog (before steps): not read, started fresh
        using (var w = new BinaryWriter(v3, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(3); w.Write(1); w.Write("Storylines:moll"); w.Write(0); w.Write(0);   // tracked, met, announced
            w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0);                   // heard, names, marked, collected, live bounties
        }
        v3.Position = 0;
        Assert.Empty(Journal.Read(v3, out version).Tracked);
        Assert.Equal(3, version);
    }

    [Fact]
    public void ADamagedJournalEndsInAnIOExceptionNotAHugeAllocation()
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(Journal.Version); w.Write(0); w.Write(0); w.Write(0);              // tracked, met, announced
            w.Write(1); w.Write("moll"); w.Write(int.MaxValue);                         // one giver with "int.MaxValue" heard lines, then the end
        }
        ms.Position = 0;
        Assert.Throws<EndOfStreamException>(() => Journal.Read(ms, out _));
    }

    [Fact]
    public void KeepsSpawnNames()
    {
        var j = new Journal();
        j.Names["rec"] = "Kaz the Bold";
        using var ms = new MemoryStream();
        j.Write(ms);
        ms.Position = 0;
        Assert.Equal("Kaz the Bold", Journal.Read(ms, out _).Names["rec"]);
    }

    [Fact]
    public void KeepsTheGiversLocksAndRewards()
    {
        var j = new Journal();
        j.Locks["moll"] = new() { ["d1"] = true, ["d2"] = false };
        j.Locks["bayan"] = [];                                                    // seen, nothing changed: still known
        j.AddRewarded("moll", "d1");
        using var ms = new MemoryStream();
        j.Write(ms);
        ms.Position = 0;
        var back = Journal.Read(ms, out _);
        Assert.Equal(j.Locks["moll"], back.Locks["moll"]);
        Assert.Empty(back.Locks["bayan"]);
        Assert.Equal(["d1"], back.Rewarded["moll"]);
    }
}
