namespace QuestLog.Data;

// The personal catalog deliberately omits shared templates. Keep task-bearing dialogue roots
// independently so the actual speaker can identify a lead when the player hears it.
internal sealed record OfferDialogue(IReadOnlySet<string> Starts, IReadOnlySet<string> Rewards)
{
    internal static bool Relevant(Classified c) =>
        c.Categories.Overlaps([Category.ErrandOrContract, Category.DeliverItem, Category.DeliverPerson])
        || (c.Categories.Overlaps([Category.GivesMoney, Category.GivesItem, Category.FactionRank]) &&
            (c.Gates.Any() || c.Rew.Any(r => r.Kind == RewKind.Unlock)));

    internal static bool StartsWork(Facts f) =>
        f.Rew.Any(r => r.Kind is RewKind.Delivery or RewKind.Contract);
}
