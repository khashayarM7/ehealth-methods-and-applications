"""Compose the screenshot figures for the final report. Usage: python make_screens.py <screens dir> <out dir>"""
import sys
from PIL import Image, ImageDraw, ImageFont
SRC, OUT = sys.argv[1], sys.argv[2]
for _f in ("/usr/share/fonts/truetype/liberation/LiberationSerif-Bold.ttf",
           "/System/Library/Fonts/Supplemental/Times New Roman Bold.ttf"):
    try:
        FONT = ImageFont.truetype(_f, 44); break
    except OSError:
        pass

def tile(path, crop=None, w=960):
    im = Image.open(f"{SRC}/{path}").convert("RGB")
    if crop:
        im = im.crop(crop)
    W, H = im.size
    th = round(W * 9 / 16)
    if th < H:  # centre crop to 16:9
        top = (H - th) // 2
        im = im.crop((0, top, W, top + th))
    elif th > H:
        tw = round(H * 16 / 9); left = (W - tw) // 2
        im = im.crop((left, 0, left + tw, H))
    return im.resize((w, round(w * 9 / 16)), Image.LANCZOS)

def grid(items, cols, out):
    tiles = [tile(p, c) for p, c, _ in items]
    w, h = tiles[0].size
    gap = 14
    rows = (len(tiles) + cols - 1) // cols
    canvas = Image.new("RGB", (cols * w + (cols - 1) * gap, rows * h + (rows - 1) * gap), "white")
    d = ImageDraw.Draw(canvas)
    for k, (t, (_, _, lab)) in enumerate(zip(tiles, items)):
        x, y = (k % cols) * (w + gap), (k // cols) * (h + gap)
        canvas.paste(t, (x, y))
        d.rectangle([x + 8, y + h - 62, x + 68, y + h - 8], fill="white")
        d.text((x + 16, y + h - 62), lab, font=FONT, fill="black")
    canvas.save(out, quality=90)

R = "report_2026-12-14"  # 14 Dec screens with the blue colours (autoplay runs of the current build)
grid([
    (f"{R}/main_a_highway_timed.png", None, "a"),
    (f"{R}/main_b_hub_arrival.png", None, "b"),
    (f"{R}/main_c_symptom_stage.png", None, "c"),
    (f"{R}/main_d_source_check.png", None, "d"),
    (f"{R}/main_e_wait_after_118.png", None, "e"),
    (f"{R}/main_f_ending_card.png", None, "f"),
], 3, f"{OUT}/fig_screens_main.jpg")
grid([
    (f"{R}/app_a_option_locked.png", None, "a"),
    (f"{R}/app_b_healthpal_consent.png", None, "b"),
    (f"{R}/app_c_daniel_cuff_app.png", None, "c"),
    (f"{R}/app_d_dial_118.png", None, "d"),
    (f"{R}/app_e_shoulder_ambulance.png", None, "e"),
    (f"{R}/app_f_stretcher_loaded.png", None, "f"),
], 3, f"{OUT}/fig_screens_appendix.jpg")
