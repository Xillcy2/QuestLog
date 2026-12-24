"""Writes the town plan's pictures beside QuestLogTownMap.png: a badge per building role (QuestLogMap-<role>.png), two shaded roofs and a soft shadow.
Icons: game-icons.net, CC BY 3.0 (tools/icons, white shapes made by render_svg.cjs): beer-stein, crossed-swords, breastplate, swap-bag, meat, gears,
open-book, crown by Lorc; medicines, first-aid-kit, closed-doors by Delapouite; shield by sbed."""
import os
from PIL import Image, ImageDraw, ImageFilter
here = os.path.dirname(os.path.abspath(__file__)); out = os.path.join(here, "..")
RING = dict(bar=(236, 150, 52), weapons=(222, 74, 60), armour=(96, 146, 235), general=(214, 196, 92), food=(122, 200, 90), drugs=(226, 112, 170),
            robotics=(64, 200, 200), medical=(236, 236, 236), books=(176, 112, 230), headquarters=(240, 200, 70), barracks=(150, 168, 200), gate=(190, 190, 186))
N, S = 64, 8                     # the picture, and how much larger it is drawn first
for role, ring in RING.items():
    big = N * S; im = Image.new("RGBA", (big, big), ring + (0,)); d = ImageDraw.Draw(im)
    def disc(r, c): d.ellipse((big / 2 - r * S, big / 2 - r * S, big / 2 + r * S, big / 2 + r * S), fill=c)
    disc(31, (12, 10, 8, 255)); disc(29, ring + (255,)); disc(25.5, (30, 26, 22, 255))
    a = Image.open(os.path.join(here, "icons", role + ".png")).convert("RGBA").getchannel("A"); a = a.crop(a.getbbox())
    k = 39 * S / max(a.size); a = a.resize((round(a.width * k), round(a.height * k)), Image.LANCZOS)
    im.paste(Image.new("RGBA", a.size, (246, 240, 226, 255)), ((big - a.width) // 2, (big - a.height) // 2), a)
    im.resize((N, N), Image.LANCZOS).save(os.path.join(out, f"QuestLogMap-{role}.png"))
# A pitched roof seen from above, grey (the plan tints it): a lit and a shaded slope, sheet-metal seams across the ridge, darker eaves.
roof = Image.new("RGBA", (64, 64)); p = roof.load()
for y in range(64):
    for x in range(64):
        v = (0.99 - 0.10 * (y / 31)) if y < 31 else 1.0 if y < 33 else 0.80 - 0.10 * ((y - 33) / 31)
        if x % 8 == 7: v -= 0.05
        if x < 2 or x > 61 or y < 2 or y > 61: v -= 0.10
        g = round(255 * max(0, min(1, v))); p[x, y] = (g, g, g, 255)
roof.save(os.path.join(out, "QuestLogMap-roof-x.png")); roof.transpose(Image.ROTATE_90).save(os.path.join(out, "QuestLogMap-roof-y.png"))
sh = Image.new("L", (64, 64), 0); ImageDraw.Draw(sh).rectangle((8, 8, 55, 55), fill=255); sh = sh.filter(ImageFilter.GaussianBlur(3.2))
im = Image.new("RGBA", (64, 64), (255, 255, 255, 0)); im.putalpha(sh); im.save(os.path.join(out, "QuestLogMap-shadow.png"))
