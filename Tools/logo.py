import math, sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT = sys.argv[1]
SS = 4  # supersampling

LAVA = (232, 84, 38)
LAVA_DARK = (150, 40, 22)
JUNGLE = (62, 150, 72)
LAKE = (52, 132, 196)
SAND = (232, 196, 120)
INK = (40, 32, 30)
CREAM = (250, 242, 225)


def hex_points(cx, cy, r):
    # pointy top hex
    return [(cx + r * math.cos(math.radians(60 * i - 90)), cy + r * math.sin(math.radians(60 * i - 90))) for i in range(6)]


def draw_mark(img, cx, cy, r):
    d = ImageDraw.Draw(img)
    w = math.sqrt(3) * r  # pointy hex width
    gap = r * 0.08
    rr = r - gap
    # three hexes of a tile: volcano on top, two terrains below
    cells = [
        ((cx, cy - r * 0.75), LAVA),
        ((cx - w / 2, cy + r * 0.75), JUNGLE),
        ((cx + w / 2, cy + r * 0.75), LAKE),
    ]
    outline = max(2, int(r * 0.07))
    # shadow
    shadow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    for (x, y), _ in cells:
        sd.polygon(hex_points(x + r * 0.06, y + r * 0.1, rr), fill=(0, 0, 0, 90))
    shadow = shadow.filter(ImageFilter.GaussianBlur(r * 0.06))
    img.alpha_composite(shadow)
    d = ImageDraw.Draw(img)
    for (x, y), color in cells:
        d.polygon(hex_points(x, y, rr), fill=color + (255,), outline=INK + (255,), width=outline)

    # volcano peak on the top hex
    (vx, vy), _ = cells[0]
    base = vy + rr * 0.42
    top = vy - rr * 0.38
    half = rr * 0.62
    crater = rr * 0.18
    d.polygon([(vx - half, base), (vx - crater, top), (vx + crater, top), (vx + half, base)],
              fill=LAVA_DARK + (255,), outline=INK + (255,), width=outline)
    # lava running down
    d.polygon([(vx - crater * 0.8, top), (vx + crater * 0.8, top), (vx + crater * 0.25, base - rr * 0.25),
               (vx - crater * 0.1, base - rr * 0.05)], fill=(255, 170, 60, 255))
    # smoke puffs
    for i, (dx, dy, s) in enumerate([(0.05, -0.62, 0.13), (0.22, -0.8, 0.1), (0.42, -0.92, 0.075)]):
        px, py, pr = vx + rr * dx, vy + rr * dy, rr * s
        d.ellipse([px - pr, py - pr, px + pr, py + pr], fill=CREAM + (255,), outline=INK + (255,), width=max(1, outline // 2))

    # small hut on the jungle hex, tower hint on the lake hex as sand island
    (jx, jy), _ = cells[1]
    hw = rr * 0.22
    d.rectangle([jx - hw, jy - hw * 0.2, jx + hw, jy + hw * 1.1], fill=CREAM + (255,), outline=INK + (255,), width=max(1, outline // 2))
    d.polygon([(jx - hw * 1.35, jy - hw * 0.1), (jx, jy - hw * 1.2), (jx + hw * 1.35, jy - hw * 0.1)],
              fill=SAND + (255,), outline=INK + (255,), width=max(1, outline // 2))
    (lx, ly), _ = cells[2]
    for k in range(2):
        yy = ly - rr * 0.12 + k * rr * 0.3
        d.arc([lx - rr * 0.4, yy - rr * 0.12, lx, yy + rr * 0.12], 200, 340, fill=CREAM + (255,), width=max(2, outline // 2))
        d.arc([lx, yy - rr * 0.12, lx + rr * 0.4, yy + rr * 0.12], 200, 340, fill=CREAM + (255,), width=max(2, outline // 2))


def font(size):
    f = ImageFont.truetype("C:/Windows/Fonts/bahnschrift.ttf", size)
    try:
        f.set_variation_by_name("Bold")
    except Exception:
        pass
    return f


def wordmark(img, x, cy, size):
    d = ImageDraw.Draw(img)
    f = font(size)
    text = "PLATUVA"
    stroke = max(2, size // 14)
    box = d.textbbox((0, 0), text, font=f, stroke_width=stroke)
    y = cy - (box[1] + box[3]) / 2
    # drop shadow
    sh = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ImageDraw.Draw(sh).text((x + size * 0.04, y + size * 0.06), text, font=f, fill=(0, 0, 0, 110),
                            stroke_width=stroke, stroke_fill=(0, 0, 0, 110))
    img.alpha_composite(sh.filter(ImageFilter.GaussianBlur(size * 0.03)))
    # lava gradient fill through a mask
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).text((x, y), text, font=f, fill=255)
    grad = Image.new("RGBA", img.size)
    gd = ImageDraw.Draw(grad)
    top, bottom = y + box[1], y + box[3]
    for yy in range(int(top), int(bottom) + 1):
        t = (yy - top) / max(1, bottom - top)
        c = tuple(int(a + (b - a) * t) for a, b in zip((255, 176, 64), LAVA_DARK))
        gd.line([(0, yy), (img.size[0], yy)], fill=c + (255,))
    d.text((x, y), text, font=f, fill=(0, 0, 0, 0), stroke_width=stroke, stroke_fill=INK + (255,))
    img.paste(grad, (0, 0), mask)
    return box[2] - box[0]


def save(img, path, pad=24):
    l, t, r_, b = img.getbbox()
    p = pad * SS
    img = img.crop((max(0, l - p), max(0, t - p), min(img.size[0], r_ + p), min(img.size[1], b + p)))
    img.resize((img.size[0] // SS, img.size[1] // SS), Image.LANCZOS).save(path)


# horizontal logo
W, H = 1600 * SS, 480 * SS
img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
r = 118 * SS
mw = math.sqrt(3) * r
cx = 60 * SS + mw
draw_mark(img, cx, H / 2, r)
wordmark(img, cx + mw + 40 * SS, H / 2 + 6 * SS, 220 * SS)
save(img, OUT + "/PlatuvaLogo.png")

# square icon
S = 512 * SS
icon = Image.new("RGBA", (S, S), (0, 0, 0, 0))
draw_mark(icon, S / 2, S / 2, 128 * SS)
# icon stays square: no crop
icon.resize((512, 512), Image.LANCZOS).save(OUT + "/PlatuvaIcon.png")
