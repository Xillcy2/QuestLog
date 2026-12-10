"""Draws QuestLogCheck's ui-dump.json: one PNG per size, a box and caption per control (widths checked by eye)."""
import json, os, sys
from PIL import Image, ImageDraw
path = sys.argv[1] if len(sys.argv) > 1 else "ui-dump.json"
prefix = os.path.basename(path).replace("-dump.json", "").replace(".json", "")
dump = json.load(open(path))
for frame in dump:
    im = Image.new("RGB", (frame["width"], frame["height"]), (24, 20, 16)); d = ImageDraw.Draw(im)
    for c in frame["controls"]:
        x, y, w, h = c["x"], c["y"], c["w"], c["h"]
        if w <= 0 or h <= 0: continue
        colour = (220, 180, 90) if c["Name"].startswith(("Quest", "TabsMain@tab")) else (90, 80, 70)
        d.rectangle([x, y, x + w, y + h], outline=colour)
        if c["Caption"]: d.text((x + 3, y + 2), c["Caption"][:80], fill=(235, 225, 205))
    out = f"{prefix}-{frame['width']}x{frame['height']}.png"; im.save(out); print("wrote", out)
