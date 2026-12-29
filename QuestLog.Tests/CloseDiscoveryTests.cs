using System.Reflection;
using HarmonyLib;
using Meitou.Data.Gameplay;
using QuestLog.Ui;
namespace QuestLog.Tests;

/// <summary>
/// The "Discover places" rule (<see cref="CloseDiscovery"/>): its ranges, and its transpiler run on the game's own PopulationSystem.Discover.
/// </summary>
public class CloseDiscoveryTests
{
    [Fact]
    public void APlaceIsFoundWithinTheDistanceOfItsEdgeNeverFartherThanTheGameFindsIt()
    {
        Assert.Equal(2500 + 1500, CloseDiscovery.Range(17000, 2500, 1500));     // a town: 400 m from its middle, not 1.7 km
        Assert.Equal(875 + 500, CloseDiscovery.Range(4250, 875, 500));           // ruins at 50 m
        Assert.Equal(4250, CloseDiscovery.Range(4250, 875, 9000));               // never past the game's own range
        Assert.Equal(17000, CloseDiscovery.Range(17000, 2500, -1));              // as in Kenshi
        Assert.Equal(1500, CloseDiscovery.Range(8500, 0, 1500));                 // a place with no radius: the distance alone
    }

    [Fact]
    public void TheSettingsChoicesAreDistances()
    {
        Assert.Equal(SettingsPage.DiscoverChoices.Length, SettingsPage.DiscoverUnits.Length);
        Assert.Equal(1500, new SettingsPage().ToOptions().DiscoverWithin);                         // 150 m by default
        Assert.Equal(new QuestLog.Options().DiscoverWithin, new SettingsPage().ToOptions().DiscoverWithin);
        Assert.Equal(-1, new SettingsPage { DiscoverWithin = SettingsPage.DiscoverChoices[^1] }.ToOptions().DiscoverWithin);
        Assert.Equal(500, new SettingsPage { DiscoverWithin = "Within 50 m" }.ToOptions().DiscoverWithin);
        Assert.Equal(1500, new SettingsPage { DiscoverWithin = "nonsense" }.ToOptions().DiscoverWithin);   // an unknown value: the default
    }

    [Fact]
    public void TheTranspilerSwapsTheGamesTwoRangesAndItsCameraInTheRealDiscover()
    {
        Hooks.Find();
        Assert.NotNull(Hooks.GatherViewers);
        Assert.NotNull(Hooks.DiscoverSite);
        Assert.NotNull(Hooks.DiscoverNest);
        Assert.NotNull(Hooks.DiscoverRangeOf);
        Assert.NotNull(Hooks.AddFocusViewers);
        var patched = new List<CodeInstruction>();
        foreach (var method in CloseDiscovery.Methods)      // Meitou 0.28: the camera in GatherViewers, the ranges in DiscoverSite and DiscoverNest (0.57)
        {
            var original = PatchProcessor.GetOriginalInstructions(method);
            var one = CloseDiscovery.Transpile(original.Select(i => i.Clone())).ToList();
            Assert.Equal(original.Count, one.Count);                                                // swapped in place: branches still land
            patched.AddRange(one);
        }
        MethodInfo M(string name) => AccessTools.Method(typeof(CloseDiscovery), name);
        Assert.Equal(1, patched.Count(i => i.Calls(M(nameof(CloseDiscovery.TownRange)))));
        Assert.Equal(1, patched.Count(i => i.Calls(M(nameof(CloseDiscovery.NestRange)))));
        Assert.Equal(1, patched.Count(i => i.Calls(M(nameof(CloseDiscovery.FocusViewer)))));
        Assert.DoesNotContain(patched, i => i.Calls(Hooks.DiscoverRangeOf!) || i.Calls(Hooks.AddFocusViewers!));
        // The town's range now takes the town itself: the call right after the site's Town.
        int town = patched.FindIndex(i => i.Calls(M(nameof(CloseDiscovery.TownRange))));
        var getTown = AccessTools.PropertyGetter(typeof(Meitou.Simulation.Population.TownSite), "Town");
        Assert.True(patched[town - 2].Calls(getTown) && patched[town - 1].opcode == System.Reflection.Emit.OpCodes.Nop);
    }

    [Fact]
    public void ADiscoverItDoesNotKnowIsLeftAlone()
    {
        Hooks.Find();
        var once = CloseDiscovery.Transpile(PatchProcessor.GetOriginalInstructions(Hooks.DiscoverSite!));
        Assert.Throws<InvalidOperationException>(() => CloseDiscovery.Transpile(once).ToList());     // nothing left to swap
    }
}
