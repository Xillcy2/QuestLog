using Meitou.Simulation;

namespace QuestLog.Live;

internal enum ChallengeGoal { Hunt, Combat, Settlements, Ruins, Bounties }

internal sealed record Challenge(string Id, string Title, string Description, ChallengeGoal Goal, int Target, int Reward);

internal static class Challenges
{
    internal static readonly Challenge[] All =
    [
        new("challenge:hunt", "Hunt 10 animals", "Your squad must land the fatal blow on 10 animals.", ChallengeGoal.Hunt, 10, 3000),
        new("challenge:combat", "Defeat 10 fighters", "Your squad must land the fatal blow on 10 humanoids in combat.", ChallengeGoal.Combat, 10, 5000),
        new("challenge:road", "Visit 5 settlements", "Explore five new towns or villages with your squad.", ChallengeGoal.Settlements, 5, 2500),
        new("challenge:ruins", "Explore 3 ruins", "Explore three new ruins with your squad.", ChallengeGoal.Ruins, 3, 4500),
        new("challenge:contracts", "Collect 3 bounties", "Turn in three paying bounties at bounty desks.", ChallengeGoal.Bounties, 3, 6000),
    ];

    internal static Challenge? Find(string? id) => All.FirstOrDefault(item => item.Id == id);

    internal static void Accept(Journal journal, string id)
    {
        if (Find(id) is not null) journal.ChallengeProgress.TryAdd(id, 0);
    }

    internal static bool Active(Journal journal, ChallengeGoal goal) =>
        All.Any(c => c.Goal == goal && journal.ChallengeProgress.TryGetValue(c.Id, out int count) && count < c.Target);

    internal static void Credit(Journal journal, ChallengeGoal goal)
    {
        foreach (var challenge in All)
            if (challenge.Goal == goal && journal.ChallengeProgress.TryGetValue(challenge.Id, out int count) && count < challenge.Target)
                journal.ChallengeProgress[challenge.Id] = count + 1;
    }

    internal static bool Claim(Journal journal, Challenge challenge) =>
        journal.ChallengeProgress.GetValueOrDefault(challenge.Id) >= challenge.Target && journal.ChallengePaid.Add(challenge.Id);

    internal static void Pay(Journal journal, World world)
    {
        foreach (var challenge in All)
        {
            if (!Claim(journal, challenge)) continue;
            world.Player.Money = Math.Min(world.Player.Money, long.MaxValue - challenge.Reward) + challenge.Reward;
            world.Post($"Challenge completed: {challenge.Title} · {challenge.Reward:N0} cats paid");
        }
    }
}
