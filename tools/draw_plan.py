"""Draws QuestLogCheck's town-*.json dumps as the game paints them, in control order: the map panel (dark ground), the plan's turned, tinted shapes,
the game's icon (a box stands in for its picture), and text in its own colour (shadows too), centred across its box and at its top as "HCenter Top"."""
import json, math, sys
from PIL import Image, ImageDraw, ImageFont
font = ImageFont.load_default(size=15)          # about the game's Kenshi_StandardFont_Medium at 1080p
for path in sys.argv[1:]:
    dump = json.load(open(path)); v = dump["viewport"]
    im = Image.new("RGBA", (int(v["w"]) + 2, int(v["h"]) + 2), (70, 60, 50, 255))
    for c in dump["controls"]:
        if c["Name"] == "MapImage" or c["Type"] not in ("ImageBox", "TextBox"): continue
        layer = Image.new("RGBA", im.size, (0, 0, 0, 0)); g = ImageDraw.Draw(layer)
        x, y, w, h = c["x"] - v["x"], c["y"] - v["y"], c["w"], c["h"]
        r, gr, b, a = c["colour"]; fill = (int(r * 255), int(gr * 255), int(b * 255), int(a * 255))
        if c["Type"] == "ImageBox":
            an = c["angle"]; cx, cy, co, si = x + w / 2, y + h / 2, math.cos(an), math.sin(an)
            g.polygon([(cx + u * co - t * si, cy + u * si + t * co) for u, t in ((-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2))], fill=fill)
        else:
            left, top, right, bottom = g.textbbox((0, 0), c["Caption"], font=font)
            g.text((x + (w - (right - left)) / 2 - left, y), c["Caption"], fill=fill, font=font)
        im = Image.alpha_composite(im, layer)
    out = path.replace(".json", ".png"); im.convert("RGB").save(out); print("wrote", out)
