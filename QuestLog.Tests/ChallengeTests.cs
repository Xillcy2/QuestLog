using QuestLog.Live;

namespace QuestLog.Tests;

public sealed class ChallengeTests
{
    [Fact]
    public void SettlementsRuinsAndPaidBountiesProgressIndependently()
    {
        var journal = new Journal();
        var ruins = Challenges.All.Single(c => c.Goal == ChallengeGoal.Ruins);
        var towns = Challenges.All.Single(c => c.Goal == ChallengeGoal.Settlements);
        var bounties = Challenges.All.Single(c => c.Goal == ChallengeGoal.Bounties);
        Challenges.Credit(journal, ChallengeGoal.Bounties);
        foreach (var challenge in new[] { ruins, towns, bounties }) Challenges.Accept(journal, challenge.Id);
        Assert.Equal(0, journal.ChallengeProgress[bounties.Id]);
        Challenges.Credit(journal, ChallengeGoal.Settlements);
        Assert.Equal(1, journal.ChallengeProgress[towns.Id]);
        Assert.Equal(0, journal.ChallengeProgress[ruins.Id]);
        for (int i = 0; i < bounties.Target; i++) Challenges.Credit(journal, ChallengeGoal.Bounties);
        Assert.True(Challenges.Claim(journal, bounties));
        Assert.False(Challenges.Claim(journal, bounties));
        Assert.False(Challenges.Claim(journal, towns));
    }

    [Fact]
    public void AcceptingOnlyCountsApplicableKillsAndPaysOnceAcrossReload()
    {
        var journal = new Journal();
        var hunt = Challenges.All.Single(c => c.Goal == ChallengeGoal.Hunt);
        var fight = Challenges.All.Single(c => c.Goal == ChallengeGoal.Combat);
        Challenges.Credit(journal, ChallengeGoal.Hunt);
        Assert.Empty(journal.ChallengeProgress);
        Challenges.Accept(journal, hunt.Id);
        Challenges.Accept(journal, fight.Id);
        Challenges.Credit(journal, ChallengeGoal.Combat);
        Assert.Equal(0, journal.ChallengeProgress[hunt.Id]);
        Assert.Equal(1, journal.ChallengeProgress[fight.Id]);
        for (int i = 0; i < hunt.Target - 1; i++) Challenges.Credit(journal, ChallengeGoal.Hunt);
        Assert.False(Challenges.Claim(journal, hunt));
        Challenges.Credit(journal, ChallengeGoal.Hunt);
        Assert.True(Challenges.Claim(journal, hunt));
        Assert.False(Challenges.Claim(journal, hunt));
        using var save = new MemoryStream();
        journal.Write(save);
        save.Position = 0;
        var restored = Journal.Read(save, out _);
        Challenges.Accept(restored, hunt.Id);
        Assert.Equal(hunt.Target, restored.ChallengeProgress[hunt.Id]);
        Assert.False(Challenges.Claim(restored, hunt));
    }
}
