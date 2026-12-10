using System.Text;
using System.Text.RegularExpressions;
namespace QuestLog.Data;

/// <summary>Record names as the player should read them: spawn tokens removed, editor and test records recognised, a sort key.</summary>
public static class RecordNames
{
    /// <summary>A spawn-time word-swap token ("/SKNAME/") with the spaces round it.</summary>
    static readonly Regex SpawnToken = new(@"\s*/[A-Z0-9_]+/\s*", RegexOptions.Compiled);
    static readonly Regex Spaces = new(@"\s{2,}", RegexOptions.Compiled);
    /// <summary>
    /// Names modders give editor and test records: a leading underscore ("_Custodian"), or one of these words ("startoff- Wanderer squad -test
    /// Vikings"). Whole words only, so "Contest" or "Testament" do not match. Only sorts such entries last; nothing is dropped, because a mod may use
    /// such a name for a real character.
    /// </summary>
    static readonly Regex InternalName = new(@"^\s*_|\b(test|startoff|unused|debug|placeholder|dummy)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly char[] Dangling = [',', ';', ':', '-', ' '];

    /// <summary>
    /// The name without its tokens and the punctuation they leave behind ("Bastard King, /SKNAME/" -> "Bastard King"); "" when only tokens.
    /// </summary>
    public static string Strip(string name) => Spaces.Replace(SpawnToken.Replace(name, " "), " ").Trim().Trim(Dangling);

    /// <summary>The name without its tokens; the name itself when it is only tokens.</summary>
    public static string Clean(string name) => Strip(name) is { Length: > 0 } s ? s : name;

    /// <summary>A name the spawn makes ("/HNNAME/", a random Holy Nation name): nothing is left without its tokens.</summary>
    public static bool IsTokenOnly(string name) => name.Contains('/') && Strip(name).Length == 0;

    public static bool HasToken(string text) => SpawnToken.IsMatch(text);

    public static bool LooksInternal(string name) => InternalName.IsMatch(name);

    /// <summary>The key titles sort by: leading quotes and punctuation skipped ("'Four-Teeth' Milton" sorts under F).</summary>
    public static string SortKey(string title)
    {
        int i = 0;
        while (i < title.Length && !char.IsLetterOrDigit(title[i])) i++;
        return i == title.Length ? title : title[i..];
    }

    /// <summary>The text with its first letter in upper case ("peasant vagrants" -> "Peasant vagrants").</summary>
    public static string Capitalised(string text) => text.Length == 0 || char.IsUpper(text[0]) ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>Up to <paramref name="max"/> distinct items joined by ", ", and "(+N more)" for the rest.</summary>
    public static string Listing(IEnumerable<string> items, int max, string join = ", ")
    {
        var all = items.Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        var text = new StringBuilder(string.Join(join, all.Take(max)));
        if (all.Count > max) text.Append($" (+{all.Count - max} more)");
        return text.ToString();
    }
}
