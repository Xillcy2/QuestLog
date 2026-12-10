using Meitou.Data.Ui;
namespace QuestLog.Ui;

/// <summary>Puts the QUESTS tab into the Overview window's layout (docs/design.md §8): an 8th TabItem under TabsMain.</summary>
static class TabLayout
{
    internal const string TabName = "QuestsTab", TabControl = "TabsMain", MapTabName = "MapTab";

    internal static MyGuiWidget LoadTab(string path) =>
        MyGuiReader.ReadLayout(path).Roots.FirstOrDefault(w => w.Name == TabName) ?? throw new InvalidDataException($"{path} has no {TabName}");

    /// <summary>
    /// The tab with its skins expanded, as the screen host's layout already is. Expansion stops at an expanded widget (the Overview's root window),
    /// so a raw tab put inside it would never be expanded: its lists would draw no rows. The game does the same for its formation combo
    /// (PlayerInterface.SquadAi.cs).
    /// </summary>
    internal static MyGuiWidget Expanded(MyGuiWidget tab, MyGuiResources resources, string version) =>
        MyGuiTemplates.Expand(new MyGuiLayout(version, [tab]), resources).Roots[0];

    internal static MyGuiLayout WithTab(MyGuiLayout overview, MyGuiWidget tab, out int index)
    {
        int found = -1;
        var roots = overview.Roots.Select(r => Add(r, tab, ref found) ?? r).ToList();
        if (found < 0) throw new InvalidOperationException($"{TabControl} not found in the Overview layout");
        index = found;
        return overview with { Roots = roots };
    }

    /// <summary>The page index of a tab of the Overview by its name (the map is "MapTab"); -1 when it isn't there.</summary>
    internal static int IndexOf(MyGuiLayout layout, string tabName)
    {
        foreach (var root in layout.Roots)
            if (Find(root) is { } control) return control.Children.Where(c => c.Type == "TabItem").ToList().FindIndex(c => c.Name == tabName);
        return -1;

        static MyGuiWidget? Find(MyGuiWidget w) =>
            w.Name == TabControl && w.Type == "TabControl" ? w : w.Children.Select(Find).FirstOrDefault(c => c is not null);
    }

    static MyGuiWidget? Add(MyGuiWidget w, MyGuiWidget tab, ref int index)
    {
        if (w.Name == TabControl && w.Type == "TabControl")
        {
            var pages = w.Children.Where(c => c.Type == "TabItem").ToList();
            int at = pages.FindIndex(c => c.Name == TabName);
            if (at >= 0) { index = at; return w; }
            index = pages.Count;
            return w with { Children = [.. w.Children, tab] };
        }
        for (int i = 0; i < w.Children.Count; i++)
            if (Add(w.Children[i], tab, ref index) is { } changed)
            {
                var children = w.Children.ToArray();
                children[i] = changed;
                return w with { Children = children };
            }
        return null;
    }
}
