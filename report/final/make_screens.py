"""Compose the screenshot figures for the final report. Usage: python make_screens.py <screens dir> <out dir>"""
import sys
from PIL import Image, ImageDraw, ImageFont
SRC, OUT = sys.argv[1], sys.argv[2]
FONT = ImageFont.truetype("/usr/share/fonts/truetype/liberation/LiberationSerif-Bold.ttf", 44)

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

C, W = "check_2026-12-13", "walkthrough_2026-12-09"
OLD = (120, 70, 1800, 1015)  # 9 Dec screens: crop off the old HUD corner
grid([
    (f"{C}/14_highway_timer.png", None, "a"),
    (f"{C}/hub_arrival_after.png", None, "b"),
    (f"{C}/01_hub_topbar_quests_stats_strips.png", None, "c"),
    (f"{W}/10_v1_forum_source.png", OLD, "d"),
    (f"{C}/21_wait_caption_autoplay.png", None, "e"),
    (f"{C}/27_ending_card_two_buttons_autoplay.png", None, "f"),
], 3, f"{OUT}/fig_screens_main.jpg")
grid([
    (f"{W}/11_v1_forum_reply_choices.png", OLD, "a"),
    (f"{W}/14_game_healthpal_consent.png", OLD, "b"),
    (f"{W}/16_v1_daniel_choices.png", OLD, "c"),
    (f"{W}/24_game_call118_dial.png", OLD, "d"),
    (f"{C}/19_shoulder_blue_light_autoplay.png", None, "e"),
    (f"{C}/05_rear_doors_open_loading.png", None, "f"),
], 3, f"{OUT}/fig_screens_appendix.jpg")
