using System.Diagnostics;
using System.Reflection;
using Meitou.Content;
using Meitou.Data;
using QuestLog.Data;
using AssetLocator = Meitou.Data.Ogre.AssetLocator;
using PopulationData = Meitou.Simulation.Population.PopulationData;
using UiHost = Meitou.Game.Ui.UiHost;
using UiSlots = Meitou.Game.Ui.UiSlots;

// The game folder: the one this check was built against (QuestLogCheck.csproj: the newest Meitou, the only one the mod supports; its DLLs are copied
// beside the check). The Kenshi folder: KENSHI_DIR, else the launcher's Kenshi folder (launcher.json), else the game's own search.
string meitou = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Meitou");
string gameDir = Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "GameDir")?.Value
    is { Length: > 0 } built && Directory.Exists(built) ? built : throw new DirectoryNotFoundException("the game this check was built against is gone");
Console.WriteLine($"game: {gameDir} ({(typeof(QuestLog.Ui.Hooks).Assembly.GetName().Name)})");
AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
{
    string f = Path.Combine(gameDir, new System.Reflection.AssemblyName(e.Name).Name + ".dll");
    return File.Exists(f) ? System.Reflection.Assembly.LoadFrom(f) : null;
};
string command = args.FirstOrDefault() ?? "catalog";
if (command == "hooks")
{
    // Every part's game members found by name in the real MeitouClient.dll, and every Harmony patch applied for real (Harmony refuses a patch whose
    // parameters don't match the method's), then removed. What would otherwise only show in game as "QuestLog: <part> off (...)".
    System.Reflection.Assembly.LoadFrom(Path.Combine(gameDir, "MeitouClient.dll"));
    QuestLog.Ui.Hooks.Find();
    var harmony = new HarmonyLib.Harmony("questlog.check");
    int failed = 0;
    foreach (var part in QuestLog.Ui.Parts.Table(AppContext.BaseDirectory, e => Console.WriteLine("  error: " + e)))
    {
        var missing = QuestLog.Ui.Hooks.Missing(part.Needs);
        if (missing.Count > 0) { Console.WriteLine($"FAIL {part.Name}: {string.Join(", ", missing)} not found"); failed++; continue; }
        try { part.Install(harmony); Console.WriteLine($"PASS {part.Name}: {part.Needs.Length} members found, patched"); }
        catch (Exception e) { Console.WriteLine($"FAIL {part.Name}: {e.GetBaseException().Message}"); failed++; }
    }
    // Both map screens (the original's and the Meitou UI's) must carry the town plan ahead of the pins: a plan on only one of them vanished unseen
    // from the Meitou UI between 2.6.4 and 2.6.9, with every member still found.
    foreach (var (screen, method) in new[] { ("Faithful map", QuestLog.Ui.Hooks.AddMapContent), ("Meitou map", QuestLog.Ui.Hooks.BuildNativeMarkers) })
    {
        var after = method is null ? [] : (HarmonyLib.Harmony.GetPatchInfo(method)?.Postfixes ?? []).OrderByDescending(p => p.priority)
            .Select(p => p.PatchMethod.DeclaringType!.Name).ToArray();
        bool both = after is ["TownPlanPart", "MapPins"];
        Console.WriteLine($"{(both ? "PASS" : "FAIL")} {screen}: {string.Join(", then ", after)}");
        if (!both) failed++;
    }
    // The two ways an NPC line of the player's conversation is said: Say (shown in the window, its text the conversation's) and, for a line with no
    // replies, SayAsBubble (the conversation ends, the line is a speech bubble: its text only in DialogueSystem._shown). The heard lines read both.
    foreach (var method in new[] { QuestLog.Ui.Hooks.Say, QuestLog.Ui.Hooks.SayAsBubble })
        Console.WriteLine(method is null ? "FAIL said lines: a Say method NOT found" : $"PASS said lines: {Signature(method)}");
    if (QuestLog.Ui.Hooks.Say is null || QuestLog.Ui.Hooks.SayAsBubble is null) failed++;
    if (QuestLog.Ui.Hooks.Shown is not { } shownField)
    {
        Console.WriteLine("FAIL bubbles on show: DialogueSystem._shown NOT found as a CharacterId -> (string text, ...) table");
        failed++;
    }
    else
    {
        // Read as the heard last lines read it, on a table of the game's own type: the bubble a line puts up, not one shown before or none.
        try
        {
            var valueType = shownField.FieldType.GetGenericArguments()[1];
            object Entry(string text) => Activator.CreateInstance(valueType,
                [text, .. valueType.GetGenericArguments().Skip(1).Select(t => t.IsValueType ? Activator.CreateInstance(t) : null)])!;
            // The game orders it by its own id comparer (CharacterId is not IComparable): any order does for one speaker.
            var order = Comparer<Meitou.Simulation.CharacterId>.Create((a, b) => a.GetHashCode().CompareTo(b.GetHashCode()));
            var table = (System.Collections.IDictionary)Activator.CreateInstance(shownField.FieldType, order)!;
            object system = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Meitou.Simulation.Dialogue.DialogueSystem));
            shownField.SetValue(system, table);
            var speaker = new Meitou.Simulation.CharacterId(7, 1);
            object? before = QuestLog.Ui.HeardLines.BubbleOf(system, speaker);
            table[speaker] = Entry("Bring me his head.");
            string said = QuestLog.Ui.HeardLines.NewBubbleText(before, QuestLog.Ui.HeardLines.BubbleOf(system, speaker));
            string again = QuestLog.Ui.HeardLines.NewBubbleText(QuestLog.Ui.HeardLines.BubbleOf(system, speaker),
                QuestLog.Ui.HeardLines.BubbleOf(system, speaker));
            bool ok = before is null && said == "Bring me his head." && again == "";
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} bubbles on show: _shown is {Name(shownField.FieldType)}; a new bubble reads \"{said}\", "
                + $"one already shown reads \"{again}\"");
            if (!ok) failed++;
        }
        catch (Exception e) { Console.WriteLine($"FAIL bubbles on show: {e.GetBaseException().GetType().Name}: {e.GetBaseException().Message}"); failed++; }
    }
    // Most members are on PlayerInterface's parts: each part's way back to the interface and the interface's way to the part.
    foreach (var type in new[] { QuestLog.Ui.Hooks.AddMapContent, QuestLog.Ui.Hooks.Bind, QuestLog.Ui.Hooks.AddInventorySummary, QuestLog.Ui.Hooks.Highlight,
        QuestLog.Ui.Hooks.IsHotkey }
        .Select(m => m?.DeclaringType).Where(t => t is not null && t != QuestLog.Ui.Hooks.Interface).Distinct())
    {
        bool ok = QuestLog.Ui.Hooks.PlayerOf(type) is not null && QuestLog.Ui.Hooks.PartOf(type) is not null;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} part {type!.Name}: its PlayerInterface field {QuestLog.Ui.Hooks.PlayerOf(type)?.Name ?? "NOT found"}, "
            + $"PlayerInterface.{QuestLog.Ui.Hooks.PartOf(type)?.Name ?? "(NOT found)"}");
        if (!ok) failed++;
    }
    // Hooks.Owner on the game's real types: a member read from the object a postfix gets (the interface, or a part) lands on the object that has it.
    // The interface is made without its constructor (no session); its part properties make their parts as in game.
    if (QuestLog.Ui.Hooks.Interface is { } interfaceType)
    {
        object ui = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(interfaceType);
        foreach (var (name, member, from) in new (string, System.Reflection.MemberInfo?, string)[]
        {
            ("session", QuestLog.Ui.Hooks.Session, "AddMapContent"), ("drawn positions", QuestLog.Ui.Hooks.DrawnPosition, "AddMapContent"),
            ("session", QuestLog.Ui.Hooks.Session, "HighlightTargets"), ("map view", QuestLog.Ui.Hooks.MapView, "PlayerInterface"),
            ("map scale", QuestLog.Ui.Hooks.MapScale, "AddMapContent"), ("UiScale", QuestLog.Ui.Hooks.UiScale, "AddMapContent"),
            ("IsHotkey", QuestLog.Ui.Hooks.IsHotkey, "PlayerInterface"),
        })
        {
            if (member is null) { Console.WriteLine($"FAIL owner: {name} NOT found"); failed++; continue; }
            try
            {
                var patched = from == "AddMapContent" ? QuestLog.Ui.Hooks.AddMapContent : from == "HighlightTargets" ? QuestLog.Ui.Hooks.Highlight : null;
                // The object the postfix of `from` gets: the interface, or the interface's part that has the patched method.
                object instance = patched?.DeclaringType is { } t && t != interfaceType ? QuestLog.Ui.Hooks.PartOf(t)!.GetValue(ui)! : ui;
                var owner = QuestLog.Ui.Hooks.Owner(member, instance);
                bool ok = owner is not null && member.DeclaringType!.IsInstanceOfType(owner)
                    && (owner == ui || QuestLog.Ui.Hooks.PlayerOf(owner.GetType())?.GetValue(owner) == ui);
                Console.WriteLine($"{(ok ? "PASS" : "FAIL")} owner: {name} ({member.DeclaringType?.Name}.{member.Name}) from {instance.GetType().Name}"
                    + $" -> {owner?.GetType().Name ?? "null"}");
                if (!ok) failed++;
            }
            catch (Exception e) { Console.WriteLine($"FAIL owner: {name}: {e.GetBaseException().Message}"); failed++; }
        }
    }
    Console.WriteLine($"patched methods: {string.Join(", ", harmony.GetPatchedMethods().Select(m => $"{m.DeclaringType?.Name}.{m.Name}"))}");
    harmony.UnpatchAll("questlog.check");
    try
    {
        QuestLog.Ui.ChallengeHooks.Patch(harmony);
        Console.WriteLine("PASS bounty challenge: exact PayBounty overload patched");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"FAIL bounty challenge: {ex.Message}");
        failed++;
    }
    Console.WriteLine(failed == 0 ? "ALL PASS" : $"{failed} FAILED");
    return failed == 0 ? 0 : 1;

    static string Signature(MethodInfo m) =>
        $"{m.DeclaringType?.Name}.{m.Name}({string.Join(", ", m.GetParameters().Select(p => $"{Name(p.ParameterType)} {p.Name}"))})";
}
if (command == "settings")
{
    // The Mod settings page as the game builds it (ModSettingsGroup(modId, name, target), internal; it throws on a setting it refuses, and then the
    // mod runs on the defaults), and each choice of the open key a key of this game.
    int failures = 0;
    void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }
    try
    {
        object?[] arguments = ["QuestLog", "Quest Log", new QuestLog.SettingsPage()];
        var group = (Meitou.Modding.ModSettingsGroup)Activator.CreateInstance(typeof(Meitou.Modding.ModSettingsGroup),
            BindingFlags.Instance | BindingFlags.NonPublic, null, arguments, null)!;
        int rows = typeof(QuestLog.SettingsPage).GetProperties().Count(p => p.GetCustomAttribute<Meitou.Modding.SettingAttribute>() is not null);
        Check(group.Settings.Count == rows,
            $"settings: {group.Settings.Count} of {rows} accepted: {string.Join(" | ", group.Settings.Select(x => $"{x.Label} [{x.Kind}]"))}");
    }
    catch (Exception e) { Check(false, $"settings refused: {e.GetBaseException().Message}"); }
    foreach (string key in QuestLog.SettingsPage.KeyChoices.Where(k => k != "Off"))
        Check(new QuestLog.Options { OpenKey = key }.Hotkey is not null, $"open key {key} is a key of this game");
    Check(new QuestLog.SettingsPage().ToOptions().Changed().Any() is false, "the page's defaults are the options' defaults");
    Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
    return failures == 0 ? 0 : 1;
}
var install = KenshiFolder() is { } kenshi ? GameInstall.Open(kenshi)
    : GameInstall.Locate() ?? throw new DirectoryNotFoundException("Kenshi folder not found: set KENSHI_DIR");
var clock = Stopwatch.StartNew();
var db = GameDatabase.Load(LoadOrder.FromInstall(install));
Console.WriteLine($"database: {db.Records.Count} records, {db.Files.Count} files, {clock.ElapsedMilliseconds} ms");
clock.Restart();
var catalog = CatalogBuilder.Build(GameData.From(db));
Console.WriteLine($"catalog: {catalog.Entries.Count} entries in {clock.ElapsedMilliseconds} ms");
Console.WriteLine($"personal uniques {catalog.PersonalUniques}, bounty uniques {catalog.BountyUniques}");
foreach (var g in Enum.GetValues<QuestGroup>()) Console.WriteLine($"  {g}: {catalog.Count(g)}");

if (command == "modquests")
{
    var modded = catalog.Listed.Where(e => e.Source.EndsWith(".mod", StringComparison.OrdinalIgnoreCase)).ToList();
    Console.WriteLine($"Third-party source records: {modded.Count} listed entries across {modded.Select(e => e.Source).Distinct(StringComparer.OrdinalIgnoreCase).Count()} source files.");
    foreach (var group in modded.GroupBy(e => e.Group).OrderBy(g => g.Key))
        Console.WriteLine($"{group.Key}: {group.Count()} entries across {group.Select(e => e.Source).Distinct(StringComparer.OrdinalIgnoreCase).Count()} sources");
    var taskEntries = modded.Where(e => e.Tasks.Count > 0).ToList();
    Console.WriteLine($"Mod-sourced entries with tasks: {taskEntries.Count}. Untied task records: {taskEntries.Sum(e => e.Tasks.Count(t => t.Dialogues.Count == 0))}.");
    foreach (var e in taskEntries.GroupBy(e => e.Source).Select(g => g.First()).Take(8))
        Console.WriteLine($"{e.Source}: {e.Title}, {e.Tasks.Count} task(s)");
    return modded.Count > 0 && taskEntries.Count > 0 && taskEntries.All(e => e.Tasks.All(t => t.Dialogues.Count > 0)) ? 0 : 1;
}
if (command == "catalog")
{
    // The counts depend on the load order (mods.cfg): compared with the ones given (catalog <personal> <bounty>, e.g. an independent scan's or the
    // released build's on the same load order), else only checked to be there.
    int? expectedPersonal = args.Length > 1 ? int.Parse(args[1]) : null, expectedBounty = args.Length > 2 ? int.Parse(args[2]) : null;
    bool Near(int got, int? want) => want is { } w ? Math.Abs(got - w) <= Math.Max(1, w / 20) : got > 0;
    string Want(int? want) => want is { } w ? $"within 5% of {w}" : "found (no count given to compare with)";
    int failures = 0;
    void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }
    Check(Near(catalog.PersonalUniques, expectedPersonal), $"personal uniques {catalog.PersonalUniques} {Want(expectedPersonal)}");
    Check(Near(catalog.BountyUniques, expectedBounty), $"bounty uniques {catalog.BountyUniques} {Want(expectedBounty)}");
    foreach (string name in new[] { "Moll", "Tinfist", "Bayan", "Boss Simion", "Gorrillo", "Cormanth" })
    {
        var hits = catalog.Entries.Where(e => e.Title == name).ToList();
        Check(hits.Count > 0, $"{name}: {string.Join(" | ", hits.Select(e => $"{e.Group} @ {e.Where} wants [{e.Wants}] gives [{e.Gives}]"))}");
    }
    var tokened = catalog.Entries.Where(e => System.Text.RegularExpressions.Regex.IsMatch(e.Title, "/[A-Z0-9_]+/")).ToList();
    Check(tokened.Count == 0,
        $"titles with a raw name token: {tokened.Count} {string.Join(" | ", tokened.Take(5).Select(e => e.Id + "=" + e.Title))}");
    var tokenText = catalog.Entries.Where(e => QuestLog.Data.RecordNames.HasToken(e.Wants + e.Gives + e.Where)).ToList();
    Check(tokenText.Count == 0,
        $"wants, gives or where with a raw name token: {tokenText.Count} {string.Join(" | ", tokenText.Take(3).Select(e => e.Id))}");
    var dangling = catalog.Entries.Where(e => e.Title.Length > 0 && ",;:-".Contains(e.Title[^1])).ToList();
    Check(dangling.Count == 0, $"titles ending in punctuation: {dangling.Count} {string.Join(" | ", dangling.Take(3).Select(e => e.Title))}");
    Check(catalog.Entries.All(e => e.Title != "Unnamed"), "no bare \"Unnamed\" titles (each says what kind of person it is)");
    var points = catalog.Listed.Where(e => e.Group == QuestGroup.TurnIns).ToList();
    Check(points.Count == points.Select(p => p.HomeTowns[0]).Distinct().Count(), $"one turn-in point per town: {points.Count} points, "
        + $"{catalog.Entries.Count(e => e.Group == QuestGroup.TurnIns && !e.Listed)} turn-in people");
    var bounties = catalog.Entries.Where(e => e.Group == QuestGroup.Bounties).ToList();
    Console.WriteLine($"bounties with no turn-in point: {bounties.Count(e => e.TurnIns.Count == 0)} of {bounties.Count}; "
        + $"entries with several tasks: {catalog.Entries.Count(e => e.Tasks.Count > 1)}; "
        + $"flagged as editor or test records: {catalog.Entries.Count(e => e.Internal)}");
    // Steps (Live.Steps): what the givers' dialogue locks and reward lines can follow.
    var stories = catalog.Listed.Where(e => e.Group == QuestGroup.Storylines).ToList();
    var taskDialogues = stories.SelectMany(e => e.Tasks).ToList();
    bool HasReward(QuestTask t) => t.Dialogues.Any(d => catalog.Dialogues.TryGetValue(d, out var i) && i.RewardLines.Count > 0);
    bool StartsLocked(QuestTask t) => t.Dialogues.Any(d => catalog.Dialogues.TryGetValue(d, out var i) && i.StartsLocked);
    Console.WriteLine($"steps: {stories.Count(e => e.Tasks.Count > 0)} of {stories.Count} storylines have tasks ({taskDialogues.Count} tasks); "
        + $"{taskDialogues.Count(HasReward)} tasks have a reward line, {taskDialogues.Count(StartsLocked)} start closed (a later step); "
        + $"{stories.Count(e => e.Tasks.Count > 0 && e.Tasks.All(HasReward))} storylines can finish by their rewards alone; "
        + $"{catalog.GiverDialogues.Count} givers' locks are read ({catalog.GiverDialogues.Values.Sum(l => l.Count)} dialogues), "
        + $"{catalog.Dialogues.Values.Sum(i => i.RewardLines.Count)} reward lines watched; "
        + $"{taskDialogues.Count(t => t.Dialogues.Any(d => catalog.Dialogues.TryGetValue(d, out var i) && i is { ClosesAfterReward: true, ClosedByOthers: false }))}"
        + " tasks read as done from a save alone (they close only after their reward)");
    Check(taskDialogues.All(t => t.Dialogues.Count > 0), "every storyline task names its dialogue");
    var recruits = catalog.Listed.Where(e => e.Group == QuestGroup.Recruits).ToList();
    var points2 = catalog.Listed.Where(e => e.Group == QuestGroup.TurnIns).ToList();
    Console.WriteLine($"details: {recruits.Count(e => e.Cost > 0)} of {recruits.Count} recruits have a price; turn-in points: "
        + $"{points2.Count(p => p.BountyDesk && p.BuysPrisoners)} take both, {points2.Count(p => p.BountyDesk && !p.BuysPrisoners)} only bounties, "
        + $"{points2.Count(p => !p.BountyDesk && p.BuysPrisoners)} only prisoners; {catalog.TargetNames.Count} wanted people named");
    var variantWhere = catalog.Entries.Where(e => e.Where.Contains("(override", StringComparison.OrdinalIgnoreCase)).ToList();
    Console.WriteLine($"entries whose Where names an (override) record: {variantWhere.Count} (towns no placed town lists) "
        + $"{string.Join(" | ", variantWhere.Take(4).Select(e => e.Title + " @ " + e.Where))}");
    var recruit = catalog.Entries.FirstOrDefault(e => e.Group == QuestGroup.Recruits);
    Console.WriteLine($"sample recruit: {recruit?.Title} @ {recruit?.Where} [{recruit?.Wants}]");
    var map = catalog.Entries.FirstOrDefault(e => e.Group == QuestGroup.Exploration);
    Console.WriteLine($"sample map: {map?.Title} [{map?.Gives}]");
    var turnin = catalog.Entries.FirstOrDefault(e => e.Group == QuestGroup.TurnIns);
    Console.WriteLine($"sample turn-in: {turnin?.Title} @ {turnin?.Where}");
    Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
    return failures == 0 ? 0 : 1;
}
if (command == "ui")
{
    string gui = Path.Combine(install.DataDirectory, "gui");
    var files = Directory.EnumerateFiles(gui, "*", SearchOption.AllDirectories).GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key!, g => g.First(), StringComparer.OrdinalIgnoreCase);
    string? Resolve(string name) => files.GetValueOrDefault(Path.GetFileName(name));
    var resources = Meitou.Data.Ui.MyGuiResources.Load("kenshi_init.xml", Resolve, "kenshi_fonts.xml");
    // As in game: the screen host holds the Overview expanded (Register), the mod adds the raw tab to that, and Replace expands again (expanded parts
    // are skipped).
    var overview = Meitou.Data.Ui.MyGuiTemplates.Expand(Meitou.Data.Ui.MyGuiReader.ReadLayout(Resolve("Kenshi_OverviewWindow.layout")!), resources);
    var questsTab = QuestLog.Ui.TabLayout.Expanded(QuestLog.Ui.TabLayout.LoadTab(Path.Combine(AppContext.BaseDirectory, "QuestsTab.layout")),
        resources, overview.Version);
    var withTab = QuestLog.Ui.TabLayout.WithTab(overview, questsTab, out int tab);
    var expanded = Meitou.Data.Ui.MyGuiTemplates.Expand(withTab, resources);
    Console.WriteLine($"tab index {tab}; QuestsTab widgets {expanded.Widgets.Count(w => w.Name.StartsWith("Quest", StringComparison.Ordinal))}");
    var tracked = new HashSet<string>(catalog.Entries.Where(e => e.Group == QuestGroup.Bounties).Take(3).Select(e => e.Id));
    var states = catalog.Entries.ToDictionary(e => e.Id, e => new QuestLog.Live.EntryState(QuestLog.Live.QuestStatus.Available, "", true, null));
    var snap = new QuestLog.Live.QuestSnapshot(states, tracked, new Dictionary<string, IReadOnlyList<string>>(),
        new Dictionary<Meitou.Simulation.CharacterId, QuestLog.Live.LoadedNpc>(),
        new Dictionary<Meitou.Simulation.CharacterId, QuestLog.Live.LiveBounty>(), new Dictionary<string, System.Numerics.Vector3>(), null, 1);
    var dump = new List<object>();
    foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1440), (2560, 1080) })
    {
        var b = new Meitou.Data.Ui.UiBindings();
        b.SelectedTabs["TabsMain"] = tab;
        foreach (var t in expanded.Widgets.Where(x => x.Type == "TabItem"))
            b.Properties[t.Name] = new Dictionary<string, string> { ["Visible"] = "true" };
        var ui = new QuestLog.Ui.UiState { Entry = tracked.FirstOrDefault() };
        QuestLog.Ui.TabView.Fill(b, catalog, "", snap, ui, new QuestLog.Options());
        var controls = Meitou.Data.Ui.MyGuiPresentation.Arrange(expanded, w, h, b, resources.Layers);
        dump.Add(new { width = w, height = h, controls = controls.Select(c => new { c.Name, c.Type, c.Caption, x = c.Bounds.X, y = c.Bounds.Y,
            w = c.Bounds.Width, h = c.Bounds.Height }) });
        foreach (var c in controls.Where(c => c.Name.StartsWith("TabsMain@tab", StringComparison.Ordinal)
            || c.Name.Contains("-header", StringComparison.Ordinal)))
            Console.WriteLine($"{w}x{h} {c.Name} {c.Caption}: {c.Bounds.Width:0} px");
    }
    // The bind runs every frame while the tab shows: time it on the whole catalog, every entry shown, the biggest group open.
    var timing = new QuestLog.Ui.UiState();
    timing.Switch(QuestLog.Ui.JournalPage.Discover);
    var bindClock = System.Diagnostics.Stopwatch.StartNew();
    var options = new QuestLog.Options();      // as in game: one settings object until they change
    QuestLog.Ui.TabView.Fill(new Meitou.Data.Ui.UiBindings(), catalog, "", snap, timing, options);
    Console.WriteLine($"bind after a new snapshot: {bindClock.Elapsed.TotalMilliseconds:0.00} ms");
    bindClock.Restart();
    for (int i = 0; i < 200; i++) QuestLog.Ui.TabView.Fill(new Meitou.Data.Ui.UiBindings(), catalog, "", snap, timing, options);
    Console.WriteLine($"bind: {bindClock.Elapsed.TotalMilliseconds / 200:0.000} ms per frame ({catalog.Entries.Count} entries)");
    WriteDump("ui-dump.json", "ui-????x*.png", System.Text.Json.JsonSerializer.Serialize(dump));
    Console.WriteLine("wrote ui-dump.json");
}
if (command == "tabs")
{
    // Meitou 0.28 appends its own Clan (page 7) and Market (page 8) tabs to the Overview the first time it binds it, and shows, hides and leaves them
    // by those numbers. The real interface, made headless, loads the real UI with the QUESTS tab's hook on, then the Overview is bound as in game:
    // the QUESTS tab must come after the game's own.
    System.Reflection.Assembly.LoadFrom(Path.Combine(gameDir, "MeitouClient.dll"));
    QuestLog.Ui.Hooks.Find();
    var byName = Directory.EnumerateFiles(install.DataDirectory, "*", SearchOption.AllDirectories)
        .GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key!, g => g.First(), StringComparer.OrdinalIgnoreCase);
    string? ResolveUi(string name) => byName.GetValueOrDefault(Path.GetFileName(name));
    using var session = new Meitou.Game.Host.WorldSession(System.Numerics.Vector3.Zero, (-100, -100, 100, 100), (_, _) => 0,
        systems: [new Meitou.Simulation.Player.PlayerSystem()]);
    const BindingFlags every = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    object ui = Activator.CreateInstance(QuestLog.Ui.Hooks.Interface!, every, null,
        [session, (Func<float, float, float>)((_, _) => 0f), (Func<Meitou.Simulation.CharacterSnapshot, System.Numerics.Vector3>)(c => c.Position)], null)!;
    var harmony = new HarmonyLib.Harmony("questlog.tabs");
    int bad = 0;
    void Row(bool ok, string what) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}"); if (!ok) bad++; }
    QuestLog.Ui.QuestsTab.Install(harmony, AppContext.BaseDirectory, e => Row(false, "error: " + e));
    QuestLog.Ui.Hooks.LoadUi!.Invoke(ui, [Meitou.Data.Ui.UiMode.Faithful, (Func<string, string?>)ResolveUi]);
    string[] Pages() => QuestLog.Ui.Hooks.Host!.Layout("overview").Find("TabsMain")!.Children.Where(c => c.Type == "TabItem").Select(c => c.Name).ToArray();
    Console.WriteLine($"after LoadUi: {string.Join(", ", Pages().Select((n, i) => $"{i} {n}"))}; QUESTS page {QuestLog.Ui.QuestsTab.TabIndex}");
    var router = QuestLog.Ui.Hooks.Owner(QuestLog.Ui.Hooks.Bind!, ui);
    QuestLog.Ui.Hooks.Bind!.Invoke(router, ["overview"]);
    QuestLog.Ui.Hooks.Bind!.Invoke(router, ["overview"]);
    var pages = Pages();
    Console.WriteLine($"after the Overview is bound twice: {string.Join(", ", pages.Select((n, i) => $"{i} {n}"))}");
    int clan = Array.IndexOf(pages, "ClanTab"), market = Array.IndexOf(pages, "MarketTab"), quests = Array.IndexOf(pages, "QuestsTab");
    Row(clan == 7 && market == 8, $"the game's Clan and Market tabs keep pages 7 and 8 (found {clan}, {market})");
    Row(quests > market && quests == QuestLog.Ui.QuestsTab.TabIndex, $"the QUESTS tab comes after them, on the page the mod uses ({quests}, mod {QuestLog.Ui.QuestsTab.TabIndex})");
    Row(pages.Count(n => n == "QuestsTab") == 1 && pages.Count(n => n == "ClanTab") == 1, "each tab once");
    harmony.UnpatchAll(harmony.Id);
    Console.WriteLine(bad == 0 ? "ALL PASS" : $"{bad} FAILED");
    return bad == 0 ? 0 : 1;
}
if (command == "fallback")
{
    // The fallback window through the game's real UI host (as the ModSettings check does): closed, opened, a group, an entry, a page.
    QuestLog.Data.CatalogStore.Start(db, m => Console.WriteLine("  " + m), m => Console.WriteLine("  error: " + m));
    for (int i = 0; i < 200 && QuestLog.Data.CatalogStore.Current is null; i++) Thread.Sleep(50);
    var cat = QuestLog.Data.CatalogStore.Current ?? throw new InvalidOperationException(QuestLog.Data.CatalogStore.Status);
    var fstates = cat.Entries.ToDictionary(e => e.Id, e => new QuestLog.Live.EntryState(QuestLog.Live.QuestStatus.Available, "", true, null));
    QuestLog.Live.Tracker.Published = new QuestLog.Live.QuestSnapshot(fstates,
        new HashSet<string>(cat.Entries.Where(e => e.Group == QuestGroup.Bounties).Take(3).Select(e => e.Id)),
        new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<Meitou.Simulation.CharacterId, QuestLog.Live.LoadedNpc>(),
        new Dictionary<Meitou.Simulation.CharacterId, QuestLog.Live.LiveBounty>(), new Dictionary<string, System.Numerics.Vector3>(), null, 1);
    var host = new UiHost();
    var problems = new List<string>();
    host.Diagnostic += d => problems.Add($"{d.Operation}: {d.Error.Message}");
    host.Register(new QuestLog.Ui.FallbackWindow());
    IReadOnlyList<Meitou.Data.Ui.UiControl> Frame(int w = 1920, int h = 1080) => host.Arrange(Meitou.Data.Ui.UiMode.Meitou, w, h,
        new Meitou.Data.Ui.UiBindings(), new Dictionary<string, Meitou.Data.Ui.UiRect> { [UiSlots.Overlay] = new(0, 0, w, h),
            [UiSlots.Toolbar] = new(0, 0, 10, 10) });
    Meitou.Data.Ui.UiControl? Button(string caption, string? arg = null) =>
        Frame().LastOrDefault(c => c.Caption == caption && c.Action.Length > 0 && (arg is null || c.Argument == arg));
    int failures = 0;
    void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }
    QuestLog.Options.Current.ShowWorldButton = false;
    Check(Button("QUESTS") is null, "hidden shortcut");
    QuestLog.Ui.FallbackWindow.Open = true;
    Check(Button("X") is { } closeHidden && host.Dispatch(closeHidden), "window still available without shortcut");
    QuestLog.Options.Current.ShowWorldButton = true;
    Check(Frame().Count(c => c.Action.Length > 0) == 1 && Button("QUESTS") is not null, "closed: only the QUESTS button");
    Check(Button("QUESTS") is { } open && host.Dispatch(open) && QuestLog.Ui.FallbackWindow.Open, "QUESTS opens the window");
    var rows = Frame().Where(c => c.Action.Length > 0 && c.Argument.StartsWith("Bounties:", StringComparison.Ordinal)).Take(3).ToList();
    Check(rows.Count == 3, "journal lists the three tracked bounties");
    Check(rows.Count > 0 && host.Dispatch(rows[0]) && QuestLog.Ui.UiState.Current.Entry == rows[0].Argument, "an entry selected");
    string selected = QuestLog.Ui.UiState.Current.Entry ?? "";
    Check(Button("UNPIN", selected) is not null, "tracked bounty offers UNPIN");
    Check(Button("MARK DONE", selected) is null, "completion has no manual action");
    Check(Button("Encyclopedia") is { } encyclopedia && host.Dispatch(encyclopedia), "Encyclopedia opens");
    Check(Button("+ Bounties", "category:Bounties") is { } group && host.Dispatch(group), "Bounties accordion expands");
    Check(Frame().Any(c => c.Caption.Trim() == "Undiscovered" || c.Argument.StartsWith("Bounties:", StringComparison.Ordinal)), "expanded category lists titles");
    Check(Button("SHOW ON MAP", selected) is null, "reference titles offer no navigation");
    var fdump = new List<object>();
    foreach (var (w, h) in new[] { (1920, 1080), (2560, 1440) })
        fdump.Add(new { width = w, height = h, controls = Frame(w, h).Select(c => new { c.Name, c.Type, c.Caption, x = c.Bounds.X, y = c.Bounds.Y,
            w = c.Bounds.Width, h = c.Bounds.Height }) });
    WriteDump("ui-fallback-dump.json", "ui-fallback-*.png", System.Text.Json.JsonSerializer.Serialize(fdump));
    Check(Button("X") is { } x && host.Dispatch(x) && !QuestLog.Ui.FallbackWindow.Open, "X closes it");
    Check(problems.Count == 0, $"UI host diagnostics: {string.Join("; ", problems)}");
    Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
    return failures == 0 ? 0 : 1;
}
if (command == "town")
{
    // The town plan on real data (docs/town-plan-design.md §10): the game's town buildings as at boot, shapes and roles read as in game, each town
    // drawn into the Overview's map panel at 2x/3x/4x/10x the game's deepest zoom (town-<name>-<zoom>x.json for tools/draw_plan.py), and the cost per
    // frame.
    int failures = 0;
    void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }
    var levels = Meitou.Data.World.WorldLevelData.Load(install, includeInteriors: true);
    var layouts = new Meitou.Data.World.BuildingLayouts(db, levels.Interiors);
    Meitou.Data.World.ResidentRuins.Apply(db, levels, layouts);
    var byTown = Meitou.Data.World.TownBuildings.Build(db, levels, layouts, (x, z) => 0f);
    var data = PopulationData.Create(db, levels.Towns().ToList(), buildings: byTown, roads: levels.Roads(),
        townZones: levels.TownZones(), level: levels.Level);
    clock.Restart();
    QuestLog.Data.TownShapes.Start(install, data, m => Console.WriteLine("  " + m), m => Console.WriteLine("  error: " + m)).Wait();
    QuestLog.Data.TownShapes.ReadRoles(data, QuestLog.Data.TownRoles.Capture(data), m => Console.WriteLine("  " + m),
        m => Console.WriteLine("  error: " + m)).Wait();
    Console.WriteLine($"shapes and roles: {clock.ElapsedMilliseconds} ms");
    var viewport = MapPanel(install, 1920, 1080);
    Console.WriteLine($"map panel at 1080p: {viewport.X:0},{viewport.Y:0} {viewport.Width:0} x {viewport.Height:0} px");
    var picture = new AssetLocator(install).Find(QuestLog.Ui.TownPlan.Picture);
    Console.WriteLine($"{QuestLog.Ui.TownPlan.Picture} found by the game: {picture ?? "no (not installed yet)"}");
    foreach (string name in args.Length > 1 ? args[1..] : ["The Hub", "Admag", "Stack"])
    {
        int index = -1;
        for (int i = 0; i < data.Sites.Count; i++)
            if (data.Sites[i].Town.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && data.Sites[i].Buildings.Count > 0) { index = i; break; }
        if (index < 0) { Check(false, $"{name}: no town of that name with buildings"); continue; }
        var site = data.Sites[index];
        var town = QuestLog.Ui.TownPlanTowns.Get(index, site.Buildings, []);
        if (town is null) { Check(false, $"{name}: no plan"); continue; }
        Console.WriteLine($"{name}: {town.Buildings.Count} of {site.Buildings.Count} buildings drawn [{string.Join(", ", town.Buildings
            .GroupBy(b => b.Kind).Select(g => $"{g.Key} {g.Count()}"))}], " +
            $"{town.Max.X - town.Min.X:0} x {town.Max.Y - town.Min.Y:0} units; roles [{string.Join(", ", town.Buildings
                .Where(b => b.Role != QuestLog.Data.BuildingRole.None).GroupBy(b => b.Role).Select(g => $"{g.Key} {g.Count()}"))}]");
        Check(town.Buildings.Any(b => b.Kind == QuestLog.Ui.PlanKind.Gate), $"{name}: has a gate");
        Check(town.Buildings.Any(b => b.Role != QuestLog.Data.BuildingRole.None), $"{name}: has buildings with a role");
        foreach (float zoom in new[] { 2f, 3f, 4f, 10f })
        {
            var controls = Frame(viewport, town, site.Position, zoom, out var bounds);
            float fade = QuestLog.Ui.TownPlan.Fade(zoom * QuestLog.Ui.TownPlan.GameMax, 1);
            var drawn = QuestLog.Ui.TownPlan.Draw(controls, 0, viewport, bounds, [town], fade, 1);
            QuestLog.Ui.TownPlan.DrawLegend(controls, viewport, drawn, fade, 1);
            Console.WriteLine($"  {zoom}x: fade {fade:0.00}, {drawn.Count} buildings drawn, {controls.Count} controls");
            if (zoom == 2) Check(drawn.Count == 0, $"{name} 2x: nothing drawn yet");
            if (zoom == 10) Check(drawn.Count > 0, $"{name} 10x: buildings drawn");
            {
                string file = $"town-{name.ToLowerInvariant().Replace(' ', '-').Replace("'", "")}-{zoom}x";
                WriteDump(file + ".json", file + ".png", Dump(controls, viewport));
            }
        }
        // Cost per frame with the whole town on the panel (4x), as in game: the kept plan, then the drawing.
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 200; i++)
        {
            var controls = Frame(viewport, town, site.Position, 4, out var bounds);
            var kept = QuestLog.Ui.TownPlanTowns.Get(index, site.Buildings, [])!;
            QuestLog.Ui.TownPlan.Draw(controls, 0, viewport, bounds, [kept], 1, 1);
        }
        double ms = watch.Elapsed.TotalMilliseconds / 200;
        Check(ms < 0.5, $"{name}: {ms:0.000} ms per frame at 4x (target under 0.5)");
    }
    Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
    return failures == 0 ? 0 : 1;

    // The map panel as the Overview lays it out (the game's mapViewport), from the real layout; a fallback size if the layout changed.
    static Meitou.Data.Ui.UiRect MapPanel(GameInstall install, int w, int h)
    {
        string gui = Path.Combine(install.DataDirectory, "gui");
        var files = Directory.EnumerateFiles(gui, "*", SearchOption.AllDirectories).GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key!, g => g.First(), StringComparer.OrdinalIgnoreCase);
        string? Resolve(string name) => files.GetValueOrDefault(Path.GetFileName(name));
        var resources = Meitou.Data.Ui.MyGuiResources.Load("kenshi_init.xml", Resolve, "kenshi_fonts.xml");
        var overview = Meitou.Data.Ui.MyGuiTemplates.Expand(Meitou.Data.Ui.MyGuiReader.ReadLayout(Resolve("Kenshi_OverviewWindow.layout")!),
            resources);
        var b = new Meitou.Data.Ui.UiBindings();
        b.SelectedTabs["TabsMain"] = 0;
        foreach (var t in overview.Widgets.Where(x => x.Type == "TabItem"))
            b.Properties[t.Name] = new Dictionary<string, string> { ["Visible"] = "true" };
        var map = Meitou.Data.Ui.MyGuiPresentation.Arrange(overview, w, h, b, resources.Layers).FirstOrDefault(c => c.Name == "MapImage");
        return map is null ? new(540, 160, 840, 680) : map.Clip is { } clip ? map.Bounds.Intersect(clip) : map.Bounds;
    }

    // The map as the game leaves it for the postfix: the image (the town's middle at the panel's centre), the town's icon, a button over the map.
    static List<Meitou.Data.Ui.UiControl> Frame(Meitou.Data.Ui.UiRect viewport, QuestLog.Ui.PlanTown town, System.Numerics.Vector3 townAt,
        float zoom, out Meitou.Data.Ui.UiRect bounds)
    {
        float size = zoom * QuestLog.Ui.TownPlan.GameMax * QuestLog.Ui.MapGeometry.Canvas, e = QuestLog.Ui.MapGeometry.Extent;
        var middle = (town.Min + town.Max) / 2;
        bounds = new(viewport.X + viewport.Width / 2 - (middle.X + e) / (2 * e) * size,
            viewport.Y + viewport.Height / 2 - (middle.Y + e) / (2 * e) * size, size, size);
        var icon = QuestLog.Ui.TownPlan.Screen(bounds, new(townAt.X, townAt.Z));
        return [
            new("MapImage", "ImageBox", bounds, "", "", "", true,
                new Dictionary<string, string> { ["ImageTexture"] = "GUI_Map.dds" }, default, Pickable: true, Clip: viewport),
            new($"map-town-{town.Index}", "ImageBox", new(icon.X - 39, icon.Y - 30, 79, 59), "", "", "", true,
                new Dictionary<string, string> { ["Colour"] = "0.36 0.71 0.45 1" }, default, Clip: viewport),
            new("MapZoomInButton", "Button", new(viewport.X + viewport.Width - 40, viewport.Y + viewport.Height + 4, 36, 30), "+", "", "", true,
                new Dictionary<string, string>(), default),
        ];
    }

    static string Dump(List<Meitou.Data.Ui.UiControl> controls, Meitou.Data.Ui.UiRect v)
    {
        static float[] Rgba(string? s)
        {
            var p = (s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return p.Length == 4 ? [.. p.Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture))] : [1f, 1f, 1f, 1f];
        }
        var rows = controls.Select(c => new
        {
            c.Name, c.Type, c.Caption, x = c.Bounds.X, y = c.Bounds.Y, w = c.Bounds.Width, h = c.Bounds.Height,
            angle = float.TryParse(c.Properties.GetValueOrDefault("ImageAngle"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var a) ? a : 0f,
            colour = c.Type == "TextBox" ? new[] { c.TextColour?.X ?? 1, c.TextColour?.Y ?? 1, c.TextColour?.Z ?? 1, c.TextColour?.W ?? 1 }
                : Rgba(c.Properties.GetValueOrDefault("Colour")),
        });
        return System.Text.Json.JsonSerializer.Serialize(new { viewport = new { x = v.X, y = v.Y, w = v.Width, h = v.Height }, controls = rows });
    }
}
return 0;

string? KenshiFolder()
{
    if (Environment.GetEnvironmentVariable("KENSHI_DIR") is { Length: > 0 } fromEnv) return fromEnv;
    try
    {
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(meitou, "launcher.json")));
        return json.RootElement.TryGetProperty("KenshiPath", out var path) && path.GetString() is { Length: > 0 } p && Directory.Exists(p) ? p : null;
    }
    catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { return null; }
}

// A type's name with its type arguments (SortedDictionary<CharacterId, ValueTuple<String, Int64>>).
static string Name(Type t) => t.IsGenericType
    ? $"{t.Name[..t.Name.IndexOf('`')]}<{string.Join(", ", t.GetGenericArguments().Select(Name))}>" : t.Name;

// A dump, and its old picture (tools/draw_*.py) deleted: a picture left from an earlier dump would show what the code no longer draws.
static void WriteDump(string path, string pictures, string json)
{
    File.WriteAllText(path, json);
    foreach (string old in Directory.EnumerateFiles(".", pictures)) File.Delete(old);
}
