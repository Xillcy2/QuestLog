using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using QuestLog.Ui;
namespace QuestLog.Tests;

/// <summary>The tab as the game shows it: the screen host holds the Overview expanded, and expansion stops at expanded widgets.</summary>
public class TabExpansionTests
{
    const string Gui = @"E:\SteamLibrary\steamapps\common\Kenshi\data\gui";
    static string ModLayout => Path.Combine(AppContext.BaseDirectory, "QuestsTab.layout");

    static MyGuiResources Resources()
    {
        var files = Directory.EnumerateFiles(Gui, "*", SearchOption.AllDirectories).GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key!, g => g.First(), StringComparer.OrdinalIgnoreCase);
        return MyGuiResources.Load("kenshi_init.xml", n => files.GetValueOrDefault(Path.GetFileName(n)), "kenshi_fonts.xml");
    }

    static MyGuiWidget Description(MyGuiLayout l) => l.Widgets.Single(w => w.Name == "QuestDescription");

    [Fact]
    public void TabIsExpandedWhenAddedToTheExpandedOverview()
    {
        var res = Resources();
        var overview = MyGuiTemplates.Expand(MyGuiReader.ReadLayout(Path.Combine(Gui, "layout", "Kenshi_OverviewWindow.layout")), res);
        var tab = TabLayout.LoadTab(ModLayout);

        var raw = MyGuiTemplates.Expand(TabLayout.WithTab(overview, tab, out _), res);
        Assert.NotEqual("true", Description(raw).Properties.GetValueOrDefault("ResolvedTemplate"));     // why the tab is expanded on its own first

        var shown = MyGuiTemplates.Expand(TabLayout.WithTab(overview, TabLayout.Expanded(tab, res, overview.Version), out int index), res);
        Assert.Equal(7, index);
        Assert.Equal("true", Description(shown).Properties.GetValueOrDefault("ResolvedTemplate"));
        Assert.NotEmpty(Description(shown).Children);
    }
    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1080)]
    [InlineData(3840, 2160)]
    public void TheNativeDetailScrollsAndKeepsItsPositionAfterAMapVisit(int width, int height)
    {
        const string screen = "overview";
        const string box = "QuestDescription";
        var res = Resources();
        var host = new MyGuiScreenHost(res);
        host.Register(screen, MyGuiReader.ReadLayout(Path.Combine(Gui, "layout", "Kenshi_OverviewWindow.layout")));
        var overview = host.Layout(screen);
        var tab = TabLayout.Expanded(TabLayout.LoadTab(ModLayout), res, overview.Version);
        host.Replace(screen, TabLayout.WithTab(overview, tab, out int index));
        host.Open(screen);
        host.SetTab(screen, TabLayout.TabControl, index);

        UiBindings Bind(string _)
        {
            var b = new UiBindings { TemplateScale = height / 1080f, TextHeight = _ => 1800 };
            foreach (var item in host.Layout(screen).Widgets.Where(w => w.Type == "TabItem"))
                b.Properties[item.Name] = new Dictionary<string, string> { ["Visible"] = "true" };
            b.Text[box] = string.Join("\n", Enumerable.Repeat("A long task entry from a synthetic mod.", 80));
            return b;
        }

        IReadOnlyList<UiControl> Arrange() => host.Arrange(width, height, Bind).Single(f => f.Id == screen).Controls;
        static float ScrollOffset(IEnumerable<UiControl> controls) => controls
            .Where(c => c.Name.StartsWith(box + "@", StringComparison.Ordinal) && c.Properties.ContainsKey("TextScroll"))
            .Select(c => float.Parse(c.Properties["TextScroll"], System.Globalization.CultureInfo.InvariantCulture)).First();
        var before = Arrange();
        Assert.Contains(before, c => c.Name == box);
        var detail = before.Single(c => c.Name == box).Bounds;
        var list = before.Single(c => c.Name == "QuestEntries").Bounds;
        Assert.True(list.X + list.Width < detail.X);
        Assert.Contains(before, c => c.Name.StartsWith(box + "@VScroll", StringComparison.Ordinal)
            || c.Name.StartsWith(box + "@", StringComparison.Ordinal) && c.Type == "ScrollBar");
        host.Wheel(new Vector2(detail.X + detail.Width / 2, detail.Y + detail.Height / 2), -3);
        float moved = ScrollOffset(Arrange());
        Assert.NotEqual(ScrollOffset(before), moved);
        host.SetTab(screen, TabLayout.TabControl, TabLayout.IndexOf(overview, TabLayout.MapTabName));
        Arrange();
        host.SetTab(screen, TabLayout.TabControl, index);
        Assert.Equal(moved, ScrollOffset(Arrange()));
    }
}
