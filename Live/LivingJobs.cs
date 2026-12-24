using Meitou.Simulation;
using System.Reflection;

namespace QuestLog.Live;

// Read open work from the provider instance attached to this world. Use its own
// presentation method so destinations, pay and objectives match the provider UI.
internal sealed class LivingJobs
{
    const string Provider = "LivingWastelandMeitou";
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    bool resolved;
    object? core;
    MethodInfo? open, row;
    internal void Refresh(World world)
    {
        try
        {
            if (!resolved)
            {
                resolved = true;
                var system = world.Systems.FirstOrDefault(s => s.GetType().Assembly.GetName().Name == Provider &&
                    s.GetType().FullName == "LivingWasteland.MeitouMod.LwSystem");
                if (system is null) return;
                var state = system.GetType().GetField("state", Members)?.GetValue(system)
                    ?? throw new MissingFieldException("LwSystem.state");
                core = state.GetType().GetField("core", Members)?.GetValue(state)
                    ?? throw new MissingFieldException("LwState.core");
                open = core.GetType().GetMethod("OpenJobs", Members) ?? throw new MissingMethodException("OpenJobs");
                row = system.GetType().Assembly.GetType("LivingWasteland.MeitouMod.JobsPage")?.GetMethod("Row", Members)
                    ?? throw new MissingMethodException("JobsPage.Row");
                QuestLogMod.Context?.Log("Living Wasteland job list connected");
            }
            if (core is null) return;
            var jobs = (List<(string Id, int Step)>)open!.Invoke(core, null)!;
            Publish(world, jobs.Select(job => row!.Invoke(null, [world, core, job.Id, job.Step])).ToArray());
        }
        catch (Exception e)
        {
            core = null;
            QuestFeed.For(world).TryRemove(Provider, out _);
            QuestLogMod.Context?.LogError($"Living Wasteland jobs disabled: {e.GetBaseException().Message}");
        }
    }

    internal static void Publish(object world, Array? source)
    {
        var feed = QuestFeed.For(world);
        if (source is null || source.Length == 0) { feed.TryRemove(Provider, out _); return; }
        var jobs = new List<(string, string, string, string)>();
        foreach (object row in source)
        {
            if (row is null) continue;
            string Read(string key) => row.GetType().GetProperty(key)?.GetValue(row)?.ToString()?.Trim() ?? "";
            string id = Read("Id"), title = Read("Title");
            if (id.Length == 0 || title.Length == 0) continue;
            var details = new List<string>();
            foreach (var (key, label) in new[] { ("Giver", "From"), ("Destination", "Destination"),
                ("Pay", "Pay"), ("Payee", "Payment"), ("Faction", "Faction"), ("Replacement", "Replacement") })
                if (Read(key) is { Length: > 0 } value) details.Add(label + " · " + value);
            jobs.Add((id, title, Read("Objective") is { Length: > 0 } objective ? objective : "Active job", string.Join("\n", details)));
        }
        if (!feed.TryGetValue(Provider, out var old) || !old.SequenceEqual(jobs)) feed[Provider] = jobs.ToArray();
    }
}
