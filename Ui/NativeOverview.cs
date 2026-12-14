using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Meitou.Game.Ui;

namespace QuestLog.Ui;

/// <summary>The native overview uses its own fixed tab strip but shares the MyGUI host's tab state.</summary>
static class NativeOverview
{
    static readonly PropertyInfo? NativeHud = AccessTools.Property(Hooks.Interface, "NativeMeitouHud");
    static readonly Type? Window = typeof(MyGuiScreenHost).Assembly.GetType("Meitou.Game.Ui.Hud.MeitouOverviewWindow");
    static readonly FieldInfo? StockTabs = AccessTools.Field(Window, "Tabs");
    static (int Index, string Label)[] tabs = [], withQuests = [];
    static bool installed;
    /// <summary>The highest tab the window's Draw clamps the selected tab to (Meitou 0.28: the Market tab's, 8).</summary>
    static int stockMax = 6;

    internal static bool Active => Hooks.Ui is { } player && NativeHud?.GetValue(player) is true;
    internal static bool HasTab => installed && QuestsTab.TabIndex >= 0 && !tabs.Any(tab => tab.Index == QuestsTab.TabIndex);

    internal static void Install(Harmony harmony, Action<string> error)
    {
        var draw = AccessTools.Method(Window, "Draw");
        // Meitou 0.28: the strip draws ShownTabs(player) (the stock tabs without Clan and Market while those are unavailable).
        var strip = AccessTools.Method(Window, "ShownTabs");
        var header = AccessTools.Method(Window, "HeaderTitle");
        var content = AccessTools.Method(Window, "DrawActiveTab");
        if (NativeHud is null || draw is null || strip is null || header is null || content is null
            || StockTabs?.GetValue(null) is not (int, string)[] original)
        {
            error("native overview hooks unavailable; using the QUESTS button in Meitou UI");
            return;
        }
        tabs = original;
        try
        {
            NativeJournal.Validate();
            harmony.Patch(strip, postfix: Patch(nameof(AddToShown)));
            harmony.Patch(header, transpiler: Patch(nameof(ExtendStrip)));
            harmony.Patch(draw, transpiler: Patch(nameof(ExpandTabRange)));
            harmony.Patch(content, postfix: Patch(nameof(DrawQuestContent)));
            installed = true;
        }
        catch (Exception e)
        {
            error($"native overview hooks unavailable; using the QUESTS button in Meitou UI: {e.GetBaseException().Message}");
        }
    }

    static HarmonyMethod Patch(string name) => new(typeof(NativeOverview), name);

    static IEnumerable<CodeInstruction> ExtendStrip(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var getTabs = AccessTools.Method(typeof(NativeOverview), nameof(VisibleTabs));
        int loads = 0;
        foreach (var instruction in code)
            if (instruction.opcode == OpCodes.Ldsfld && Equals(instruction.operand, StockTabs))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = getTabs;
                loads++;
            }
        if (loads == 0) throw new InvalidOperationException("native overview no longer reads its tab list");
        return code;
    }

    /// <summary>The strip's tabs (ShownTabs' list) with the QUESTS tab at their end.</summary>
    static void AddToShown(List<(int Index, string Label)> __result)
    {
        if (HasTab && !__result.Any(tab => tab.Index == QuestsTab.TabIndex)) __result.Add((QuestsTab.TabIndex, "Quests"));
    }

    static (int, string)[] VisibleTabs()
    {
        if (!HasTab) return tabs;
        if (withQuests.Length == 0 || withQuests[^1].Index != QuestsTab.TabIndex)
            withQuests = [.. tabs, (QuestsTab.TabIndex, "Quests")];
        return withQuests;
    }

    static IEnumerable<CodeInstruction> ExpandTabRange(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var clamp = AccessTools.Method(typeof(Math), nameof(Math.Clamp), [typeof(int), typeof(int), typeof(int)]);
        int at = code.FindIndex(c => c.Calls(clamp));
        if (at < 1 || ConstantOf(code[at - 1]) is not int max || max < 6)
            throw new InvalidOperationException("native overview no longer uses the expected tab range");
        stockMax = max;
        code[at - 1].opcode = OpCodes.Call;
        code[at - 1].operand = AccessTools.Method(typeof(NativeOverview), nameof(MaxTab));
        return code;
    }

    static int MaxTab() => HasTab ? Math.Max(stockMax, QuestsTab.TabIndex) : stockMax;

    /// <summary>The int an <c>ldc.i4</c> pushes (null for anything else).</summary>
    static int? ConstantOf(CodeInstruction c)
    {
        if (c.opcode == OpCodes.Ldc_I4_S || c.opcode == OpCodes.Ldc_I4) return Convert.ToInt32(c.operand);
        OpCode[] small = [OpCodes.Ldc_I4_0, OpCodes.Ldc_I4_1, OpCodes.Ldc_I4_2, OpCodes.Ldc_I4_3, OpCodes.Ldc_I4_4, OpCodes.Ldc_I4_5, OpCodes.Ldc_I4_6,
            OpCodes.Ldc_I4_7, OpCodes.Ldc_I4_8];
        int i = Array.IndexOf(small, c.opcode);
        return i >= 0 ? i : null;
    }

    static void DrawQuestContent(object canvas, int activeTab, Meitou.Data.Ui.UiRect contentR, float s)
    {
        if (HasTab && activeTab == QuestsTab.TabIndex)
            NativeJournal.Draw(canvas, contentR, s);
    }
}
