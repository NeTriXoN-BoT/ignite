"""Draws the Inno Setup wizard images in installer/ from the README banner and the app icon.

wizard-large-*.png  the power ring from assets/banner.jpg with the Ignite name, for the welcome and finish pages
wizard-small-*.png  the app icon, for the top corner of the other pages

Run it after changing the banner or the icon: python tools/make_installer_art.py (needs Pillow and numpy).
"""
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "installer"
BANNER = ROOT / "assets" / "banner.jpg"
ICON = ROOT / "assets" / "ignite.ico"
FONT = Path("C:/Windows/Fonts/bahnschrift.ttf")

# Same as WizardBackColor in installer/Ignite.iss, so the image runs into the page without an edge.
BACK = (10, 16, 32)
TOP = (13, 28, 52)
LARGE = [(202, 386), (336, 643), (430, 824)]  # 100 %, 175 %, 225 % (Inno picks the best match)
SMALL = [58, 77, 97, 116, 124]

RING_CENTER = (1567, 362)  # the power button in the banner
RING_SIDE = 720


def vertical_gradient(w, h, top, bottom):
    t = np.linspace(0, 1, h)[:, None, None] ** 1.4
    rows = np.array(top)[None, None, :] * (1 - t) + np.array(bottom)[None, None, :] * t
    return Image.fromarray(np.repeat(rows, w, axis=1).astype(np.uint8), "RGB")


def soft_circle(size, solid, edge):
    """Opaque inside solid*size/2, fading to clear at edge*size/2."""
    yy, xx = np.mgrid[0:size, 0:size]
    d = np.hypot(xx - size / 2, yy - size / 2) / (size / 2)
    a = np.clip((edge - d) / (edge - solid), 0, 1) ** 1.6
    return Image.fromarray((a * 255).astype(np.uint8), "L")


def text_center(draw, y, text, font, fill, width):
    l, t, r, b = draw.textbbox((0, 0), text, font=font)
    draw.text(((width - (r - l)) / 2 - l, y - t), text, font=font, fill=fill)


def large(w=430, h=824):
    img = vertical_gradient(w, h, TOP, BACK)

    cx, cy = RING_CENTER
    half = RING_SIDE // 2
    ring = Image.open(BANNER).convert("RGB").crop((cx - half, cy - half, cx + half, cy + half))
    side = int(w * 1.02)
    ring = ring.resize((side, side), Image.LANCZOS)
    img.paste(ring, ((w - side) // 2, int(h * 0.36) - side // 2), soft_circle(side, 0.80, 1.0))

    d = ImageDraw.Draw(img)
    name = ImageFont.truetype(str(FONT), int(w * 0.20))
    name.set_variation_by_name("SemiBold")
    sub = ImageFont.truetype(str(FONT), int(w * 0.066))
    sub.set_variation_by_name("Regular")
    text_center(d, int(h * 0.70), "Ignite", name, (243, 246, 251), w)
    text_center(d, int(h * 0.70) + int(w * 0.26), "Windows boot notifier", sub, (150, 190, 236), w)

    # A thin accent line under the name, blue to cyan like the card's progress bar.
    y = int(h * 0.70) + int(w * 0.37)
    line = np.zeros((max(2, w // 160), int(w * 0.36), 3), np.uint8)
    t = np.linspace(0, 1, line.shape[1])[None, :, None]
    line[:] = (np.array([47, 123, 255]) * (1 - t) + np.array([46, 230, 255]) * t).astype(np.uint8)
    img.paste(Image.fromarray(line, "RGB"), ((w - line.shape[1]) // 2, y))
    return img


def main():
    OUT.mkdir(exist_ok=True)
    master = large()
    for w, h in LARGE:
        master.resize((w, h), Image.LANCZOS).save(OUT / f"wizard-large-{w}x{h}.png", optimize=True)

    icon = Image.open(ICON)
    icon.size = (256, 256)
    icon = icon.convert("RGBA")
    for s in SMALL:
        icon.resize((s, s), Image.LANCZOS).save(OUT / f"wizard-small-{s}.png", optimize=True)
    print("wrote", OUT)


if __name__ == "__main__":
    main()
