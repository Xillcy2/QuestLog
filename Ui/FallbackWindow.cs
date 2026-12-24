using System.Numerics;
using System.Text.RegularExpressions;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using QuestLog.Data;
using QuestLog.Live;
namespace QuestLog.Ui;

/// <summary>
/// A QUESTS button and a plain window, used when the Overview tab can't be added (docs/design.md §8). Reads only the published snapshot.
/// </summary>
sealed class FallbackWindow : IUiExtension
{
    internal static volatile bool Open;
    public string Id => "QuestLog";
    public void Register(UiRegistration r) => new View(r).Register();

    sealed class View(UiRegistration r)
    {
        static readonly Vector4 WindowBg = new(0.075f, 0.066f, 0.058f, 0.96f), ButtonBg = new(0.27f, 0.19f, 0.12f, 1),
            ButtonHover = new(0.42f, 0.29f, 0.17f, 1);
        static readonly Regex ColourTag = new("#[0-9a-fA-F]{6}", RegexOptions.Compiled);
        /// <summary>
        /// Entry rows per page, description lines shown, and about how many characters fit a description line (1080p, text scale 0.9).
        /// </summary>
        const int Rows = 15, DescriptionLines = 18, LineChars = 52;
        readonly Dictionary<string, string> styles = new(StringComparer.Ordinal);
        string? actToggle, actTabs, actEntry, actPage, actTrack, actMap;
        int ids, page;

        public void Register()
        {
            actToggle = r.RegisterAction("toggle", _ => Open = !Open);
            actTabs = r.RegisterAction("tabs", a =>
            {
                QuestsTab.Handle(a.Argument, "click", "");
                page = 0;
            });
            actEntry = r.RegisterAction("entry", a => QuestsTab.Handle("QuestEntries", "select", a.Argument));
            actPage = r.RegisterAction("page", a => page = Math.Max(0, page + (a.Argument == "+" ? 1 : -1)));
            actTrack = r.RegisterAction("track", _ => QuestsTab.Handle("QuestTrackButton", "click", ""));
            actMap = r.RegisterAction("map", _ =>
            {
                Open = false;
                QuestsTab.Handle("QuestMapButton", "click", "");
            });
            r.Contribute(UiSlots.Overlay, Build);
        }

        string Style(string role, float s)
        {
            string name = $"{role}-{(int)MathF.Round(s * 20)}";
            if (styles.TryGetValue(name, out var key)) return key;
            var pad = new UiInsets(8 * s, 0, 6 * s, 0);
            UiStyle style = role switch
            {
                "window" => new() { Background = WindowBg },
                "text" => new() { Text = Palette.Ink, TextScale = 0.9f * s, TextPadding = pad },
                "muted" => new() { Text = Palette.Muted, TextScale = 0.9f * s, TextPadding = pad },
                "title" => new() { Text = Palette.Gold, TextScale = 1.1f * s, TextPadding = pad },
                _ => new() { Background = ButtonBg, Hover = ButtonHover, Active = ButtonBg, Text = Palette.Ink, TextScale = 0.9f * s,
                    TextAlign = "Center VCenter" },
            };
            return styles[name] = r.RegisterStyle(name, style);
        }

        UiNode Node(float x, float y, float w, float h, string style, UiNodeKind kind = UiNodeKind.Panel, string text = "", string? action = null,
            string arg = "", bool pick = false) =>
            new(r.Key($"n{ids++}"), kind)
            {
                Placement = new UiPlacement(Math.Max(0, w), Math.Max(0, h), x, y), Style = style, Text = text, Action = action ?? "", Argument = arg,
                Pickable = pick || kind == UiNodeKind.Button,
            };

        UiNode Build(UiFrameContext ctx)
        {
            ids = 0;
            var screen = ctx.Viewport;
            float s = Math.Clamp(screen.Height / 1080f, 0.75f, 2.5f);
            var root = new UiNode(r.Key("root")) { Pickable = false };
            if (QuestsTab.Available) return root;                      // the Overview tab is working: no button, no window
            if (Options.Current.ShowWorldButton)
                root.Children.Add(Node(screen.Width - 92 * s, screen.Height * 0.03f + 40 * s, 84 * s, 26 * s, Style("button", s), UiNodeKind.Button,
                "QUESTS", actToggle));
            if (!Open) return root;
            float ww = 900 * s, wh = 640 * s, x0 = (screen.Width - ww) / 2, y0 = (screen.Height - wh) / 2;
            var win = Node(x0, y0, ww, wh, Style("window", s), pick: true);
            root.Children.Add(win);
            win.Children.Add(Node(0, 0, ww - 40 * s, 36 * s, Style("title", s), UiNodeKind.Label, "QUESTS"));
            win.Children.Add(Node(ww - 38 * s, 4 * s, 30 * s, 28 * s, Style("button", s), UiNodeKind.Button, "X", actToggle));
            var cat = CatalogStore.Current; var snap = Tracker.Published; var ui = UiState.Current; var o = Options.Current;
            if (cat is null || snap.IsEmpty)
            {
                string waiting = cat is null ? CatalogStore.Status : "Waiting for the game...";
                win.Children.Add(Node(10 * s, 50 * s, ww - 20 * s, 30 * s, Style("text", s), UiNodeKind.Label, waiting));
                return root;
            }
            ui.Follow(snap);
            var bindings = new UiBindings();
            TabView.Fill(bindings, cat, "", snap, ui, o);
            string[] tabs = ["Active Quests", "Encyclopedia", "History"];
            for (int i = 0; i < tabs.Length; i++)
                win.Children.Add(Node((10 + i * 130) * s, 42 * s, 124 * s, 28 * s, Style("button", s), UiNodeKind.Button,
                    tabs[i], actTabs, TabView.JournalPages[i]));

            var entries = bindings.Lists["QuestEntries"];
            page = Math.Min(page, Math.Max(0, (entries.Count - 1) / Rows));
            foreach (var (e, i) in entries.Skip(page * Rows).Take(Rows).Select((e, i) => (e, i)))
                win.Children.Add(Node(10 * s, (84 + i * 26) * s, 320 * s, 24 * s, Style(e.Id == ui.Entry ? "button" : "text", s), UiNodeKind.Button,
                    ColourTag.Replace(e.Caption, ""), actEntry, e.Id));
            win.Children.Add(Node(10 * s, (92 + Rows * 26) * s, 60 * s, 26 * s, Style("button", s), UiNodeKind.Button, "<", actPage, "-"));
            win.Children.Add(Node(80 * s, (92 + Rows * 26) * s, 60 * s, 26 * s, Style("button", s), UiNodeKind.Button, ">", actPage, "+"));

            string text = string.Join("\n", new[] { "QuestTitle", "QuestObjective", "QuestDescription" }
                .Select(key => bindings.Text.GetValueOrDefault(key, "")));
            var lines = Wrap(text, LineChars).Take(DescriptionLines).ToList();
            for (int i = 0; i < lines.Count; i++)
                win.Children.Add(Node(340 * s, (84 + i * 24) * s, 540 * s, 22 * s, Style(i == 0 ? "title" : "text", s), UiNodeKind.Label, lines[i]));
            float by = 560 * s;
            if (!bindings.Disabled.Contains("QuestTrackButton") && !bindings.Hidden.Contains("QuestTrackButton"))
                win.Children.Add(Node(340 * s, by, 125 * s, 26 * s, Style("button", s), UiNodeKind.Button,
                    bindings.Text.GetValueOrDefault("QuestTrackButton", "TRACK"), actTrack, ui.Entry ?? ""));
            if (Hooks.Host is not null && !bindings.Disabled.Contains("QuestMapButton") && !bindings.Hidden.Contains("QuestMapButton"))
                win.Children.Add(Node(478 * s, by, 135 * s, 26 * s, Style("button", s), UiNodeKind.Button, "SHOW ON MAP", actMap, ui.Entry ?? ""));
            return root;
        }

        /// <summary>
        /// The description as plain lines (its colour tags removed, "##" back to "#"), each wrapped at about <paramref name="width"/> characters.
        /// </summary>
        static IEnumerable<string> Wrap(string text, int width)
        {
            foreach (string raw in text.Replace("##", "\u0001").Split('\n'))
            {
                string line = ColourTag.Replace(raw, "").Replace('\u0001', '#');
                while (line.Length > width)
                {
                    int cut = line.LastIndexOf(' ', width);
                    if (cut <= 0) cut = width;
                    yield return line[..cut];
                    line = "  " + line[cut..].TrimStart();
                }
                yield return line;
            }
        }
    }
}
