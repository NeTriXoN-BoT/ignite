"""Draws assets/ignite.ico: a dark rounded tile with a glowing blue power ring."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

S = 1024
OUT = Path(__file__).resolve().parent.parent / "assets" / "ignite.ico"
C1, C2 = (47, 123, 255, 255), (46, 230, 255, 255)


def gradient(size):
    g = Image.linear_gradient("L").rotate(-45, expand=True).resize((size, size))
    return Image.composite(Image.new("RGBA", (size, size), C2), Image.new("RGBA", (size, size), C1), g)


def glyph_mask(size):
    m = Image.new("L", (size, size), 0)
    d = ImageDraw.Draw(m)
    cx = cy = size / 2
    r, w = size * 0.29, size * 0.085
    d.arc((cx - r, cy - r + size * 0.03, cx + r, cy + r + size * 0.03), start=-58, end=238, fill=255, width=int(w))
    d.rounded_rectangle((cx - w / 2, cy - r - size * 0.04, cx + w / 2, cy - size * 0.02), radius=int(w / 2), fill=255)
    return m


def main():
    tile = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(tile)
    d.rounded_rectangle((40, 40, S - 40, S - 40), radius=210, fill=(13, 19, 34, 255), outline=(47, 123, 255, 150), width=14)

    mask = glyph_mask(S)
    glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    glow.paste(gradient(S), (0, 0), mask.filter(ImageFilter.GaussianBlur(38)))
    tile = Image.alpha_composite(tile, glow)
    sharp = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    sharp.paste(gradient(S), (0, 0), mask)
    tile = Image.alpha_composite(tile, sharp)

    OUT.parent.mkdir(parents=True, exist_ok=True)
    tile.save(OUT, sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    print("wrote", OUT)


if __name__ == "__main__":
    main()
