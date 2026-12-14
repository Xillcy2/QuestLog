using HarmonyLib;
using Meitou.Game.Host.Input;
namespace QuestLog.Ui;

/// <summary>
/// The open key (U unless the Mod settings page says otherwise) opens the QUESTS tab, or closes the window when the tab is showing
/// (docs/design.md §10). Not on the Controls page.
/// A postfix that acts only when the game left the key unused, at the point where its own M / T / Y keys are handled: so Escape, text fields, lists,
/// dialogue, modal windows, the host's reserved keys and a player binding of U to a game action all keep working.
/// </summary>
public static class Hotkey
{
    public enum Act { Pass, Open, Close }

    internal static Act Decide(Key key, bool ctrl, bool editing, bool shown, Key? open = Key.U) =>
        open is not { } k || key != k || ctrl || editing ? Act.Pass : shown ? Act.Close : Act.Open;

    /// <summary>
    /// Whether U is ours at all: the game didn't use the key, the interface is showing, not on the title screen, the host didn't reserve it.
    /// </summary>
    internal static bool Ours(bool handled, bool uiVisible, bool title, bool reserved) => !handled && uiVisible && !title && !reserved;

    internal static void Install(Harmony h) => h.Patch(Hooks.UiKey, postfix: new HarmonyMethod(typeof(Hotkey), nameof(After)));

    static void After(object __instance, Key key, bool ctrl, ref bool __result)
    {
        var open = Options.Current.Hotkey;
        if (open is null || key != open) return;
        try
        {
            // UiKey returns false for keys the game handles after it (B builds, the orders): a key bound to a game action is the game's.
            bool reserved = Hooks.ReservedKeys!.GetValue(__instance) is HashSet<Key> keys && keys.Contains(key)
                || Hooks.Call(Hooks.IsHotkey, __instance, [key]) is true;
            if (!Ours(__result, Hooks.UiVisible!.GetValue(__instance) is true, Hooks.TitleOpen!.GetValue(__instance) is true, reserved)) return;
            bool editing = Hooks.UiEditing!.GetValue(__instance) is true;
            var act = Decide(key, ctrl, editing, QuestsTab.Available ? QuestsTab.Shown : FallbackWindow.Open, open);
            if (act == Act.Pass) return;
            if (QuestsTab.Available) { if (act == Act.Close) Hooks.Host?.Close("overview"); else QuestsTab.Open(); }
            else FallbackWindow.Open = act == Act.Open;
            __result = true;
        }
        catch (Exception e) { QuestLogMod.Context?.LogError($"hotkey: {e.Message}"); }
    }
}
