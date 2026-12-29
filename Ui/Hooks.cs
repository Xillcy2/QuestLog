using System.Collections.Concurrent;
using System.Numerics;
using System.Reflection;
using HarmonyLib;
using Meitou.Game.Host;
using Meitou.Game.Ui;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Population;
using Meitou.Data.Gameplay;
using Meitou.Data.Ui;
namespace QuestLog.Ui;

/// <summary>
/// The game's internal members the parts patch or read, found by their Meitou 0.25.0 names and signatures (internals change without notice, so a
/// part whose members are missing turns off: <see cref="Parts"/>). Most of them are on the classes PlayerInterface holds (its WorldMap, ScreenRouter,
/// InventoryLayout, GameHotkeys, PointerPanel), each holding the PlayerInterface back. <see cref="Get(FieldInfo?, object)"/> and its kin read a
/// member on whichever of the two objects owns it, from either.
/// </summary>
static class Hooks
{
    internal static Type? Interface, Dialogue, Conversation;
    internal static FieldInfo? Screens, Resources, MapView, MapShown, ConversationText, ConversationNpc, ConversationRoot, ConversationPlayer,
        DrawnPosition, Shown;
    internal static MethodInfo? LoadUi, Bind, AddMapContent, BuildNativeFrame, AddInventorySummary, UiKey, Highlight, Say, SayAsBubble, MarkUsed, MapScaleAt, IsHotkey;
    /// <summary>PopulationSystem's town discovery (all private). Since Meitou 0.28 it runs per player faction: GatherViewers (where its characters
    /// stand, and the cameras that count for it), DiscoverSite (one town) and DiscoverNest (one nest; both since 0.57); then the range per place type and the camera viewers
    /// (AddFocusViewers since 0.53).</summary>
    internal static MethodInfo? GatherViewers, DiscoverSite, DiscoverNest, DiscoverRangeOf, AddFocusViewers;
    /// <summary>Internal <c>PlayerInterface.Session</c>: a <c>ClientSession</c> property since Meitou 0.28 (a local game's WorldSession; a
    /// multiplayer client's replica has no world, and the parts that read one stay quiet there).</summary>
    internal static PropertyInfo? Session;
    internal static PropertyInfo? UiEditing, UiVisible, TitleOpen, ReservedKeys, UiScale, MapScale, MapTowns;

    /// <summary>The latest player interface and its screen host (set by the LoadUi postfix; window thread only).</summary>
    internal static object? Ui;
    internal static MyGuiScreenHost? Host;

    internal static void Find()
    {
        Interface = typeof(MyGuiScreenHost).Assembly.GetType("Meitou.Game.PlayerInterface");      // internal, in MeitouClient.dll
        GatherViewers = AccessTools.Method(typeof(PopulationSystem), "GatherViewers", [typeof(World), typeof(Meitou.Simulation.Player.PlayerFaction)]);
        DiscoverSite = AccessTools.Method(typeof(PopulationSystem), "DiscoverSite", [typeof(World), typeof(Meitou.Simulation.Player.PlayerFaction), typeof(TownSite)]);
        DiscoverNest = AccessTools.Method(typeof(PopulationSystem), "DiscoverNest", [typeof(Meitou.Simulation.Player.PlayerFaction), typeof(IReadOnlyList<WildSite>), typeof(int)]);
        DiscoverRangeOf = AccessTools.Method(typeof(PopulationSystem), "DiscoverRangeOf", [typeof(TownType)]);
        AddFocusViewers = AccessTools.Method(typeof(PopulationSystem), "AddFocusViewers", [typeof(World), typeof(Meitou.Simulation.Player.PlayerFaction)]);
        Dialogue = typeof(DialogueSystem);
        Conversation = AccessTools.Inner(Dialogue, "Conversation");
        if (Interface is not null)
        {
            Session = AccessTools.Property(Interface, "Session");              // internal ClientSession (Meitou 0.28)
            DrawnPosition = AccessTools.Field(Interface, "Where");             // internal Func<CharacterSnapshot, Vector3>: where it is drawn this frame
            LoadUi = AccessTools.Method(Interface, "LoadUi");
            UiKey = AccessTools.Method(Interface, "UiKey");
            UiEditing = AccessTools.Property(Interface, "UiEditing");
            UiVisible = AccessTools.Property(Interface, "UiVisible");
            TitleOpen = AccessTools.Property(Interface, "TitleOpen");
            ReservedKeys = AccessTools.Property(Interface, "ReservedKeys");
            Screens = AccessTools.Field(Interface, "FaithfulScreens");
            Resources = AccessTools.Field(Interface, "UiResources");
            // PlayerInterface's parts (internal lazy properties); each part's members are looked up on its own type.
            var map = PartType("WorldMap");
            MapView = map is null ? null : AccessTools.Field(map, "_mapView");
            MapShown = map is null ? null : AccessTools.Field(map, "MapShown");
            AddMapContent = map is null ? null : AccessTools.Method(map, "AddMapContent");
            // The Meitou UI's own map tab builds its icons and labels here (0.53) and never calls AddMapContent: everything drawn on the map goes on
            // both. Ours reach its two lists through NativeMap.
            BuildNativeFrame = map is null ? null : AccessTools.Method(map, "BuildNativeFrame");
            UiScale = map is null ? null : AccessTools.Property(map, "UiScale");          // private float: 1 at 1080p
            MapScaleAt = map is null ? null : AccessTools.Method(map, "MapScaleAt");       // private (Vector2 p, float scale): the wheel and the zoom buttons
            MapScale = map is null ? null : AccessTools.Property(map, "MapScale");         // private float: screen px per canvas px now
            MapTowns = map is null ? null : AccessTools.Property(map, "MapTowns");         // public Func<IReadOnlyList<TownSite>>: the map's town list
            Bind = PartType("ScreenRouter") is { } router ? AccessTools.Method(router, "BindFaithfulScreen", [typeof(string)]) : null;
            AddInventorySummary = PartType("InventoryLayout") is { } inventory ? AccessTools.Method(inventory, "AddInventorySummary") : null;
            // the player's bindings to game actions (B builds), on the interface's GameHotkeys part
            IsHotkey = PartType("GameHotkeys") is { } hotkeys ? AccessTools.Method(hotkeys, "IsHotkey") : null;
            Highlight = PartType("PointerPanel") is { } pointer ? AccessTools.Method(pointer, "HighlightTargets") : null;
        }
        if (Conversation is not null)
        {
            // The line said in a conversation (there is also an ambient overload Say(World, int, int, int)), and the one it hands on when the line has no
            // replies: the conversation ends and the line is said as a speech bubble (SayAsBubble). The last
            // parameter: the interjection nodes the line's pick went through.
            Type through = typeof(IReadOnlyList<DialogueNode>);
            Type[] said = [typeof(World), Conversation, typeof(DialogueNode), typeof(CharacterId), through];
            Say = AccessTools.Method(Dialogue, "Say", said);
            SayAsBubble = AccessTools.Method(Dialogue, "SayAsBubble", said);
            ConversationText = AccessTools.Field(Conversation, "Text");
            ConversationNpc = AccessTools.Field(Conversation, "Npc");          // the NPC whose conversation it is (an interjector may speak a line)
            ConversationRoot = AccessTools.Field(Conversation, "Root");        // the dialogue (DIALOGUE record) the line belongs to
            ConversationPlayer = AccessTools.Field(Conversation, "Player");    // the one listening: a player character in a talk, anyone in a bubble
            // private (World, Conversation, DialogueNode, the nodes as above): every line said, before its effects
            MarkUsed = AccessTools.Method(Dialogue, "MarkUsed", [typeof(World), Conversation, typeof(DialogueNode), through]);
        }
        // The speech bubbles on show, by speaker: (string Text, long Until, ...). Taken only in that shape (the bubble lines read its text).
        Shown = AccessTools.Field(Dialogue, "_shown") is { } shown && IsBubbleTable(shown.FieldType) ? shown : null;
    }

    /// <summary>A dictionary from a character to a tuple whose first item is the text (DialogueSystem._shown).</summary>
    static bool IsBubbleTable(Type type) =>
        typeof(System.Collections.IDictionary).IsAssignableFrom(type) && type.IsGenericType && type.GetGenericArguments() is [var key, var value]
        && key == typeof(CharacterId) && typeof(System.Runtime.CompilerServices.ITuple).IsAssignableFrom(value) && value.IsGenericType
        && value.GetGenericArguments()[0] == typeof(string);

    /// <summary>The names in <paramref name="needs"/> that were not found.</summary>
    internal static List<string> Missing(params (string Name, object? Member)[] needs) =>
        needs.Where(n => n.Member is null).Select(n => n.Name).ToList();

    /// <summary>The map's UI scale (1 at 1080p); 1 until it has one.</summary>
    internal static float UiScaleOf(object ui) => Get(UiScale, ui) is float s && s > 0 ? s : 1;

    /// <summary>Where a character is drawn this frame (between ticks), or its simulated position when the interface is not there.</summary>
    internal static Func<CharacterSnapshot, Vector3> DrawnPositions(object ui) =>
        Get(DrawnPosition, ui) as Func<CharacterSnapshot, Vector3> ?? (c => c.Position);

    /// <summary>A field read on its owner (<see cref="Owner"/>); null when it or its owner is not there.</summary>
    internal static object? Get(FieldInfo? field, object instance) => field is not null && Owner(field, instance) is { } on ? field.GetValue(on) : null;

    /// <summary>A property read on its owner (<see cref="Owner"/>); null when it or its owner is not there.</summary>
    internal static object? Get(PropertyInfo? property, object instance) =>
        property is not null && Owner(property, instance) is { } on ? property.GetValue(on) : null;

    /// <summary>A method called on its owner (<see cref="Owner"/>); null when it or its owner is not there.</summary>
    internal static object? Call(MethodInfo? method, object instance, object?[] args) =>
        method is not null && Owner(method, instance) is { } on ? method.Invoke(on, args) : null;

    /// <summary>
    /// The object <paramref name="member"/> is on, from <paramref name="instance"/>: the instance itself when the member is its own; else the player
    /// interface a part belongs to (the part's field of PlayerInterface's type), or that interface's part of the member's type (its property of that
    /// type). Null when there is no such object.
    /// </summary>
    internal static object? Owner(MemberInfo member, object instance)
    {
        if (member.DeclaringType is not { } type || type.IsInstanceOfType(instance)) return instance;
        if (Interface is null) return null;
        object? ui = Interface.IsInstanceOfType(instance) ? instance : PlayerOf(instance.GetType())?.GetValue(instance);
        if (ui is null) return null;
        if (type.IsInstanceOfType(ui)) return ui;
        return PartOf(type)?.GetValue(ui);
    }

    static readonly ConcurrentDictionary<Type, FieldInfo?> players = new();
    static readonly ConcurrentDictionary<Type, PropertyInfo?> parts = new();

    /// <summary>A part's field holding its player interface (the part's primary-constructor parameter); null when it has none.</summary>
    internal static FieldInfo? PlayerOf(Type? part) => part is null || Interface is null ? null
        : players.GetOrAdd(part, t => AccessTools.GetDeclaredFields(t).FirstOrDefault(f => f.FieldType == Interface));

    /// <summary>PlayerInterface's property that holds its part of type <paramref name="part"/>; null when it has none.</summary>
    internal static PropertyInfo? PartOf(Type? part) => part is null || Interface is null ? null
        : parts.GetOrAdd(part, t => AccessTools.GetDeclaredProperties(Interface).FirstOrDefault(p => p.PropertyType == t));

    /// <summary>The type of PlayerInterface's part property <paramref name="name"/>; null when there is no such property.</summary>
    static Type? PartType(string name) => AccessTools.Property(Interface, name)?.PropertyType;
}
