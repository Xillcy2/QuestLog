using System.Reflection;
namespace QuestLog.Live;

/// <summary>
/// The link with Bounty Dossiers (docs/design.md §16), whose barkeeps sell where the people on wanted posters are: while the player has not learnt
/// that there, this mod shows no place for them. Neither mod needs the other: found by name, no reference to its DLL. Without it, with one that has
/// no such answer, or once a call failed, nothing is hidden.
/// </summary>
static class PlaceLink
{
    internal const string AssemblyName = "BountyDossiers", TypeName = "BountyDossiers.Api", MethodName = "LocationKnown";
    static readonly IReadOnlySet<string> Nobody = new HashSet<string>();

    static Func<string, bool?>? ask;
    static bool looked;
    static Func<string, bool?>? purchased;
    static bool lookedForPurchases;
    /// <summary>For the F10 row. It names nobody.</summary>
    internal static volatile string State = "not looked for yet";

    /// <summary>
    /// The people whose places are hidden now. In the tracker's serial step. Looked for once, at the first update of the first world: by then every
    /// code mod is loaded, whatever their order, and they stay loaded until the game closes.
    /// </summary>
    internal static IReadOnlySet<string> Hidden(IEnumerable<string> records)
    {
        if (!looked)
        {
            looked = true;
            ask = Find(AppDomain.CurrentDomain.GetAssemblies());
            State = ask is null ? "not here" : "found";
            if (ask is not null) QuestLogMod.Context?.Log("Bounty Dossiers found: its answers decide which places are hidden");
        }
        if (ask is null) return Nobody;
        if (Hidden(ask, records, out string error) is { } hidden) return hidden;
        ask = null;
        State = $"off ({error})";
        QuestLogMod.Context?.LogError($"Bounty Dossiers' answer failed ({error}): nobody's place is hidden until the game restarts");
        return Nobody;
    }

    internal static IReadOnlySet<string> Purchased(IEnumerable<string> records)
    {
        if (!lookedForPurchases)
        {
            lookedForPurchases = true;
            purchased = Find(AppDomain.CurrentDomain.GetAssemblies(), "DossierPurchased");
        }
        if (purchased is null) return Nobody;
        try { return records.Where(record => purchased(record) == true).ToHashSet(StringComparer.Ordinal); }
        catch (Exception)
        {
            purchased = null;
            QuestLogMod.Context?.LogError("Bounty Dossiers purchase signal failed and was disabled.");
            return Nobody;
        }
    }

    /// <summary>Bounty Dossiers' answer among <paramref name="loaded"/>, or null: it is not there, too old, or cannot be read.</summary>
    internal static Func<string, bool?>? Find(IEnumerable<Assembly> loaded, string methodName = MethodName)
    {
        foreach (var assembly in loaded)
        {
            try
            {
                if (assembly.GetName().Name == AssemblyName
                    && assembly.GetType(TypeName)?.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static, [typeof(string)]) is { } method)
                    return method.CreateDelegate<Func<string, bool?>>();
            }
            catch (Exception) { }       // another shape, or it cannot be read: as if it were not there
        }
        return null;
    }

    /// <summary>
    /// Those of <paramref name="records"/> answered with false: true is known, null is nobody on its posters. Null when a call fails, so half an
    /// answer is never used. <paramref name="error"/> is only the kind of error: its message could name someone.
    /// </summary>
    internal static HashSet<string>? Hidden(Func<string, bool?> ask, IEnumerable<string> records, out string error)
    {
        error = "";
        try { return records.Where(r => ask(r) == false).ToHashSet(StringComparer.Ordinal); }
        catch (Exception e)
        {
            error = e.GetBaseException().GetType().Name;
            return null;
        }
    }
}
