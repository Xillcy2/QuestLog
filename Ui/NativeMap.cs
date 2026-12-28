using System.Collections;
using System.Globalization;
using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
namespace QuestLog.Ui;

/// <summary>
/// The Meitou UI's world map (since 0.53) draws two lists the game fills each frame, <c>WorldMap.BuildNativeFrame(viewport, out imageBounds, icons,
/// labels)</c>: icons first, then labels over them. The pins and the town plan are written for the other map's list of controls, so they draw into
/// such a list here (the map picture, then the towns' icons and labels, then a mark for where the game's icons lie), and what they added or changed
/// goes back into the game's two lists: ours before the mark under the game's icons, ours after it over them. The two item types are internal, so
/// they are made and read by calls compiled once.
/// </summary>
static class NativeMap
{
    const string Mark = "questlog-native-mark", TownIcon = "map-town-";
    static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>();

    /// <summary>An icon as the game keeps it: a marker group of its own or a picture file, and the tooltip's kind and index (or text).</summary>
    internal readonly record struct Icon(string? Group, string? Texture, UiRect Bounds, Vector4 Colour, float Angle, int Town);
    internal readonly record struct Label(string Text, float CentreX, float Top, Vector4 Colour);

    static Type? iconType, labelType, tipType, kindType;
    static Func<string?, string?, UiRect, Vector4, float, string?, object>? makeIcon;
    static Func<string, float, float, Vector4, object>? makeLabel;
    static Func<object, Icon>? readIcon;
    static Func<object, Label>? readLabel;
    static Func<object, Vector4, object>? tintIcon;

    static void FindTypes()
    {
        if (Hooks.BuildNativeFrame?.GetParameters() is not [_, _, { ParameterType: { IsGenericType: true } icons }, { ParameterType: { IsGenericType: true } labels }]) return;
        iconType = icons.GetGenericArguments()[0];
        labelType = labels.GetGenericArguments()[0];
        tipType = AccessTools.Property(iconType, "Tooltip")?.PropertyType;
        kindType = tipType is null ? null : AccessTools.Property(tipType, "Kind")?.PropertyType;
    }

    /// <summary>What the two map parts need of the game's lists (for <see cref="Parts"/>).</summary>
    internal static (string Name, object? Member)[] Needs()
    {
        FindTypes();
        return [("the native map's icon", iconType), ("the native map's label", labelType), ("its tooltip", kindType)];
    }

    /// <summary>Compiles the calls; throws when the game's items have another shape (the part then stays off, with the reason logged).</summary>
    internal static void Prepare()
    {
        if (makeIcon is not null) return;
        FindTypes();
        var (icon, label, tip) = (iconType!, labelType!, tipType!);
        static ConstructorInfo Main(Type t, params Type[] args) =>
            t.GetConstructor(args) ?? throw new MissingMethodException($"{t.Name}({string.Join(", ", args.Select(a => a.Name))})");
        var tipNew = Main(tip, kindType!, typeof(int), typeof(string));
        var iconNew = Main(icon, typeof(string), typeof(string), typeof(UiRect), typeof(Vector4), typeof(float), tip);
        var labelNew = Main(label, typeof(string), typeof(float), typeof(float), typeof(Vector4));
        Expression Kind(string name) => Expression.Constant(Enum.Parse(kindType!, name), kindType!);

        ParameterExpression group = Expression.Parameter(typeof(string)), texture = Expression.Parameter(typeof(string)), box = Expression.Parameter(typeof(UiRect)),
            colour = Expression.Parameter(typeof(Vector4)), angle = Expression.Parameter(typeof(float)), text = Expression.Parameter(typeof(string));
        var tooltip = Expression.Condition(Expression.ReferenceEqual(text, Expression.Constant(null)), Expression.Default(tip),
            Expression.New(tipNew, Kind("Literal"), Expression.Constant(0), text));
        var icons = Expression.Lambda<Func<string?, string?, UiRect, Vector4, float, string?, object>>(
            Expression.Convert(Expression.New(iconNew, group, texture, box, colour, angle, tooltip), typeof(object)), group, texture, box, colour, angle, text).Compile();

        ParameterExpression x = Expression.Parameter(typeof(float)), y = Expression.Parameter(typeof(float));
        makeLabel = Expression.Lambda<Func<string, float, float, Vector4, object>>(
            Expression.Convert(Expression.New(labelNew, text, x, y, colour), typeof(object)), text, x, y, colour).Compile();

        var o = Expression.Parameter(typeof(object));
        var asIcon = Expression.Convert(o, icon);
        var itsTip = Expression.Property(asIcon, "Tooltip");
        var town = Expression.Condition(Expression.Equal(Expression.Property(itsTip, "Kind"), Kind("Town")), Expression.Property(itsTip, "Index"), Expression.Constant(-1));
        Expression Of(string name) => Expression.Property(asIcon, name);
        readIcon = Expression.Lambda<Func<object, Icon>>(Expression.New(typeof(Icon).GetConstructors().Single(c => c.GetParameters().Length == 6),
            Of("Group"), Of("Texture"), Of("Bounds"), Of("Colour"), Of("Angle"), town), o).Compile();
        tintIcon = Expression.Lambda<Func<object, Vector4, object>>(Expression.Convert(Expression.New(iconNew, Of("Group"), Of("Texture"), Of("Bounds"), colour,
            Of("Angle"), itsTip), typeof(object)), o, colour).Compile();
        var asLabel = Expression.Convert(o, label);
        readLabel = Expression.Lambda<Func<object, Label>>(Expression.New(typeof(Label).GetConstructors().Single(c => c.GetParameters().Length == 4),
            Expression.Property(asLabel, "Text"), Expression.Property(asLabel, "CenterX"), Expression.Property(asLabel, "TopY"), Expression.Property(asLabel, "Colour")), o).Compile();
        makeIcon = icons;      // last: set only when every call compiled
    }

    /// <summary>Runs <paramref name="draw"/> on this frame's map as a list of controls and puts the result into the game's two lists.</summary>
    internal static void Draw(UiRect viewport, UiRect imageBounds, object icons, object labels, Action<List<UiControl>> draw, Action<Exception> failed)
    {
        try
        {
            if (viewport.Width <= 0 || viewport.Height <= 0 || icons is not IList iconList || labels is not IList labelList) return;
            var controls = new List<UiControl>
            {
                new("MapImage", "ImageBox", imageBounds, "", "", "", true, None, Vector4.Zero, Pickable: true, Clip: viewport),
            };
            // The towns' own icon (the first of a town: a New mark may follow) and its label: the label the game centred under that icon.
            var townIcons = new Dictionary<string, int>(StringComparer.Ordinal);
            var townLabels = new Dictionary<string, int>(StringComparer.Ordinal);
            var labelAt = new Dictionary<float, int>();
            for (int i = 0; i < labelList.Count; i++) labelAt.TryAdd(MathF.Round(readLabel!(labelList[i]!).CentreX, 1), i);
            for (int i = 0; i < iconList.Count; i++)
            {
                var icon = readIcon!(iconList[i]!);
                if (icon.Town < 0) continue;
                string name = TownIcon + icon.Town.ToString(CultureInfo.InvariantCulture);
                if (!townIcons.TryAdd(name, i)) continue;
                controls.Add(new(name, "ImageBox", icon.Bounds, "", "", "", true,
                    new Dictionary<string, string> { ["Colour"] = Palette.Rgba(icon.Colour) }, default, Pickable: true, Clip: viewport));
                if (!labelAt.TryGetValue(MathF.Round(icon.Bounds.X + icon.Bounds.Width / 2, 1), out int at)) continue;
                var label = readLabel!(labelList[at]!);
                if (label.Top < icon.Bounds.Y || label.Top > icon.Bounds.Y + icon.Bounds.Height * 2) continue;
                townLabels[name + "-label"] = at;
                controls.Add(new(name + "-label", "TextBox", new(label.CentreX, label.Top, 0, 0), label.Text, "", "", true, None, default, label.Colour,
                    Pickable: false, Clip: viewport));
            }
            controls.Add(new(Mark, "Widget", viewport, "", "", "", true, None, default, Pickable: false, Clip: viewport));
            var before = controls.ToArray();
            draw(controls);

            int mark = controls.FindIndex(c => c.Name == Mark), under = 0;
            for (int i = 0; i < controls.Count; i++)
            {
                var c = controls[i];
                if (i == mark || c.Name == "MapImage") continue;
                if (townIcons.TryGetValue(c.Name, out int icon))
                {
                    if (Array.Find(before, b => b.Name == c.Name) is { } was && !ReferenceEquals(was.Properties, c.Properties) && Colour(c) is { } faded)
                        iconList[icon + under] = tintIcon!(iconList[icon + under]!, faded);
                }
                else if (townLabels.TryGetValue(c.Name, out int label))
                {
                    var was = readLabel!(labelList[label]!);
                    if (was.Top != c.Bounds.Y) labelList[label] = makeLabel!(was.Text, was.CentreX, c.Bounds.Y, was.Colour);
                }
                else if (c.Type == "ImageBox")
                {
                    if (Of(c) is not { } made) continue;
                    if (i < mark) iconList.Insert(under++, made);
                    else iconList.Add(made);
                }
                else if (c.Type == "TextBox" && !c.Name.EndsWith("-shadow", StringComparison.Ordinal))       // the map draws each label's shadow itself
                    labelList.Add(makeLabel!(c.Caption, c.Bounds.X + c.Bounds.Width / 2, c.Bounds.Y, c.TextColour ?? Vector4.One));
            }
        }
        catch (Exception e) { failed(e); }
    }

    static Vector4? Colour(UiControl c) => c.Properties.TryGetValue("Colour", out var text) ? Palette.ParseRgba(text) : Vector4.One;

    /// <summary>One of our pictures as the game's icon; null when it names none.</summary>
    static object? Of(UiControl c)
    {
        var p = c.Properties;
        string? texture = p.GetValueOrDefault("ImageTexture"), group = texture is null ? p.GetValueOrDefault("ImageGroup") : null;
        if (texture is null && group is null) return null;
        float angle = p.TryGetValue("ImageAngle", out var raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float a) ? a : 0;
        return makeIcon!(group, texture, c.Bounds, Colour(c) ?? Vector4.One, angle, p.GetValueOrDefault(UiTooltips.Data));
    }
}
