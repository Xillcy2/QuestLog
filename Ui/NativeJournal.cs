using System.Linq.Expressions;
using System.Numerics;
using System.Text.RegularExpressions;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Kit;
using QuestLog.Data;
using QuestLog.Live;

namespace QuestLog.Ui;

/// <summary>Draws the shared journal bindings using the same UI kit as Meitou's other Overview tabs.</summary>
static class NativeJournal
{
    static readonly Type Canvas = typeof(MyGuiScreenHost).Assembly.GetType("Meitou.Game.Ui.Kit.KitCanvas", true)!;
    static readonly Type Renderer = AccessTools.Property(Canvas, "Renderer").PropertyType;
    static readonly Type Input = AccessTools.Property(Canvas, "Input").PropertyType;
    static readonly Func<object, object> GetRenderer = Bind<Func<object, object>>(Canvas, "get_Renderer");
    static readonly Func<object, object> GetInput = Bind<Func<object, object>>(Canvas, "get_Input");
    static readonly Func<object, UiTokens> GetTokens = Bind<Func<object, UiTokens>>(Canvas, "get_Tokens");
    static readonly Action<object, UiRect, float> Well = Bind<Action<object, UiRect, float>>(Canvas, "Well");
    static readonly Action<object, float, float, float, bool> Rule = Bind<Action<object, float, float, float, bool>>(Canvas, "Rule");
    static readonly Func<object, ulong, UiRect, string, bool, bool, bool, float, bool, string?, bool, bool> Button =
        Bind<Func<object, ulong, UiRect, string, bool, bool, bool, float, bool, string?, bool, bool>>(Canvas, "ForgedButton");
    static readonly Action<object, ulong, UiRect, float, float, float, float> Scrollbar =
        Bind<Action<object, ulong, UiRect, float, float, float, float>>(Canvas, "Scrollbar");
    static readonly Func<object, ulong, UiRect, float, float, float, float, float, float> Scroll =
        Bind<Func<object, ulong, UiRect, float, float, float, float, float, float>>(Input, "Scroll");
    static readonly Action<object, ulong, float> SetScroll = Bind<Action<object, ulong, float>>(Input, "SetScroll");
    static readonly Action<object, UiRect> PushClip = Bind<Action<object, UiRect>>(Renderer, "PushClip");
    static readonly Action<object> PopClip = Bind<Action<object>>(Renderer, "PopClip");
    static readonly Func<object, string, float, float, float, Vector4, float, bool, bool, float> DrawText =      // the last one: a shadow (Meitou 0.57)
        Bind<Func<object, string, float, float, float, Vector4, float, bool, bool, float>>(Renderer, "DrawText");
    static readonly Func<object, string, float, float, float, bool, string> Fit =
        Bind<Func<object, string, float, float, float, bool, string>>(Renderer, "FitText");
    static readonly Func<object, string, float, float, IReadOnlyList<string>> Wrap =
        Bind<Func<object, string, float, float, IReadOnlyList<string>>>(Renderer, "WrapText");
    static readonly Regex ColourCodes = new(@"##|#[0-9A-Fa-f]{6}", RegexOptions.Compiled);
    static readonly string[] Pages = ["Active Quests", "Encyclopedia", "History"];
    const ulong ListId = 0x514C4F470100UL, DetailsId = 0x514C4F470200UL;

    static void Text(object renderer, string text, float x, float y, float size, Vector4 colour, float spacing, bool uppercase) =>
        DrawText(renderer, text, x, y, size, colour, spacing, uppercase, false);

    internal static void Validate() => _ = GetTokens;

    internal static void Draw(object canvas, UiRect area, float scale)
    {
        var ui = UiState.Current;
        var input = GetInput(canvas);
        var renderer = GetRenderer(canvas);
        var colours = GetTokens(canvas);
        var bindings = new UiBindings();
        TabView.Fill(bindings, CatalogStore.Current, CatalogStore.Status, Tracker.Published, ui, Options.Current);

        float gap = 10 * scale, pageH = 30 * scale, pageW = Math.Min(155 * scale, (area.Width - 2 * gap) / 3);
        for (int i = 0; i < Pages.Length; i++)
        {
            var rect = new UiRect(area.X + i * (pageW + gap), area.Y, pageW, pageH);
            if (Button(canvas, 0x514C4F470010UL + (ulong)i, rect, Pages[i], (int)ui.Page == i, false, false, 12, true, null, false))
            {
                QuestsTab.Handle(TabView.JournalPages[i], "click", "");
                SetScroll(input, ListId, 0);
                SetScroll(input, DetailsId, 0);
                return;
            }
        }

        float top = area.Y + pageH + gap, height = area.Height - pageH - gap;
        if (height < 60 * scale) return;
        float listWidth = area.Width * 0.35f;
        var list = new UiRect(area.X, top, listWidth, height);
        var details = new UiRect(area.X + listWidth + gap, top, area.Width - listWidth - gap, height);
        Well(canvas, list, -1);
        Well(canvas, details, -1);
        DrawList(canvas, renderer, input, list, scale, bindings, ui, colours);
        DrawDetails(canvas, renderer, input, details, scale, bindings, colours);
    }

    static void DrawList(object canvas, object renderer, object input, UiRect list, float s, UiBindings b, UiState ui, UiTokens colours)
    {
        var rows = b.Lists["QuestEntries"];
        float rowH = 29 * s, pad = 8 * s;
        var inner = new UiRect(list.X + pad, list.Y + pad, list.Width - 2 * pad - 8 * s, list.Height - 2 * pad);
        float total = rows.Count * rowH;
        float offset = Scroll(input, ListId, list, total, rowH, inner.Height, pad, 14 * s);
        if (rows.Count == 0)
            Text(renderer, "No entries", inner.X + 4 * s, inner.Y + 4 * s, 13 * s, colours.Main, 0, false);

        PushClip(renderer, inner);
        try
        {
            int first = Math.Max(0, (int)(offset / rowH));
            for (int i = first; i < rows.Count; i++)
            {
                float y = inner.Y + i * rowH - offset;
                if (y >= inner.Y + inner.Height) break;
                var row = rows[i];
                string label = Fit(renderer, Plain(row.Caption), inner.Width - 14 * s, 12 * s, 0, false);
                var rect = new UiRect(inner.X, y, inner.Width, rowH - 3 * s);
                if (Button(canvas, 0x514C50000000UL + (ulong)i, rect, label, ui.Entry == row.Id, false, row.Id == "undiscovered", 12, false, null, false))
                {
                    QuestsTab.Handle("QuestEntries", "select", row.Id);
                    SetScroll(input, DetailsId, 0);
                }
            }
        }
        finally { PopClip(renderer); }
        Scrollbar(canvas, ListId, list, total, inner.Height, 4, 8);
    }

    static void DrawDetails(object canvas, object renderer, object input, UiRect details, float s, UiBindings b, UiTokens colours)
    {
        float pad = 14 * s, x = details.X + pad, y = details.Y + pad, width = details.Width - 2 * pad;
        string title = Fit(renderer, Label("QuestTitle"), width, 21 * s, 0, false);
        Text(renderer, title, x, y, 21 * s, colours.PaperLight, 0, false);
        y += 33 * s;
        foreach (string line in Wrap(renderer, Label("QuestObjective"), width, 13 * s))
        {
            if (line.Length == 0) continue;
            Text(renderer, line, x, y, 13 * s, colours.BrassLight, 0, false);
            y += 19 * s;
        }
        Rule(canvas, x, y + 4 * s, width, true);
        y += 15 * s;
        bool actions = !b.Hidden.Contains("QuestTrackButton") || !b.Hidden.Contains("QuestMapButton");
        float bottom = details.Y + details.Height - pad;
        float footer = actions ? 40 * s : 0;
        var body = new UiRect(x, y, width - 8 * s, Math.Max(1, bottom - footer - y));
        var lines = Wrap(renderer, Label("QuestDescription"), body.Width, 14 * s);
        float lineH = 20 * s, total = lines.Count * lineH;
        float offset = Scroll(input, DetailsId, body, total, lineH, body.Height, 4 * s, 10 * s);

        PushClip(renderer, body);
        try
        {
            for (int i = (int)(offset / lineH); i < lines.Count && i * lineH - offset < body.Height; i++)
                Text(renderer, lines[i], body.X, body.Y + i * lineH - offset, 14 * s, colours.Main, 0, false);
        }
        finally { PopClip(renderer); }
        Scrollbar(canvas, DetailsId, body, total, body.Height, 0, 4);
        ActionButton("QuestTrackButton", b.Text.GetValueOrDefault("QuestTrackButton", "PIN"), x, 0x514C4F470050UL);
        ActionButton("QuestMapButton", "SHOW ON MAP", x + 142 * s, 0x514C4F470051UL);

        string Label(string key) => Plain(b.Text.GetValueOrDefault(key, ""));
        void ActionButton(string key, string label, float left, ulong id)
        {
            if (b.Hidden.Contains(key)) return;
            var rect = new UiRect(left, bottom - 30 * s, 132 * s, 30 * s);
            if (Button(canvas, id, rect, label, false, false, b.Disabled.Contains(key), 12, true, null, false))
                QuestsTab.Handle(key, "click", "");
        }
    }

    static string Plain(string text) => ColourCodes.Replace(text, m => m.Value == "##" ? "#" : "");

    static T Bind<T>(Type owner, string name) where T : Delegate
    {
        var signature = typeof(T).GetMethod("Invoke")!;
        var args = signature.GetParameters().Select(p => Expression.Parameter(p.ParameterType)).ToArray();
        var method = AccessTools.Method(owner, name, args.Skip(1).Select(p => p.Type).ToArray())
            ?? throw new MissingMethodException(owner.FullName, name);
        var call = Expression.Call(Expression.Convert(args[0], owner), method, args.Skip(1));
        Expression body = call.Type == signature.ReturnType ? call : Expression.Convert(call, signature.ReturnType);
        return Expression.Lambda<T>(body, args).Compile();
    }
}
