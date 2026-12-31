"""Draws Hub.ico: a drop of glass that divides into a bar and its tray. Needs Pillow."""
import sys
from PIL import Image, ImageChops, ImageDraw, ImageFilter

S = 1024


def shape(box, r):
    m = Image.new("L", (S, S), 0)
    ImageDraw.Draw(m).rounded_rectangle(box, r, fill=255)
    return m


def ramp(top, bottom):
    g = Image.linear_gradient("L").resize((S, S))
    return Image.composite(Image.new("RGBA", (S, S), bottom), Image.new("RGBA", (S, S), top), g)


def glow(box, colour, blur):
    m = Image.new("L", (S, S), 0)
    ImageDraw.Draw(m).ellipse(box, fill=colour[3])
    g = Image.new("RGBA", (S, S), colour[:3] + (255,))
    g.putalpha(m.filter(ImageFilter.GaussianBlur(blur)))
    return g


def pane(img, box, r, line):
    """Smoked glass: it blurs and darkens what is behind, and only its edge catches the light."""
    m = shape(box, r)
    shadow = Image.new("RGBA", (S, S), (4, 8, 20, 0))
    shadow.putalpha(ImageChops.offset(m, 0, 24).filter(ImageFilter.GaussianBlur(28)).point(lambda v: v * 120 // 255))
    img.alpha_composite(shadow)
    # The edge bends what is behind, so it shows a part from farther away.
    behind = img.filter(ImageFilter.GaussianBlur(22))
    smoke = Image.blend(behind, ramp((40, 46, 58, 255), (10, 12, 18, 255)), 0.66)
    smoke.putalpha(m)
    img.alpha_composite(smoke)
    x0, y0, x1, y1 = box
    # A soft inner light, stronger above and below, as on a thick border.
    inner = shape((x0 + 26, y0 + 26, x1 - 26, y1 - 26), max(1, r - 26)).filter(ImageFilter.GaussianBlur(16))
    band = ramp((130,) * 4, (70,) * 4).convert("L")
    depth = Image.new("RGBA", (S, S), (190, 210, 245, 255))
    depth.putalpha(ImageChops.multiply(ImageChops.multiply(ImageChops.subtract(m, inner), m), band))
    img.alpha_composite(depth)
    core = shape((x0 + line, y0 + line, x1 - line, y1 - line), max(1, r - line))
    light = Image.linear_gradient("L").resize((S, y1 - y0)).point(lambda v: 245 - v * 150 // 255)
    fall = Image.new("L", (S, S), 0)
    fall.paste(light, (0, y0))
    rim = Image.new("RGBA", (S, S), (255, 255, 255, 255))
    rim.putalpha(ImageChops.multiply(ImageChops.subtract(m, core), fall))
    img.alpha_composite(rim)


def draw(small):
    tile = shape((32, 32, 992, 992), 232)
    img = ramp((74, 92, 134, 255), (17, 21, 35, 255))
    # Without light behind it, smoked glass would be a black spot.
    img.alpha_composite(glow((300, 190, 760, 560), (150, 176, 228, 125), 80))
    img.alpha_composite(glow((390, 610, 640, 780), (120, 150, 212, 110), 55))
    line = 34 if small else 11
    if small:
        pane(img, (170, 200, 854, 510), 130, line)
        pane(img, (290, 610, 734, 810), 100, line)
    else:
        pane(img, (212, 238, 812, 540), 112, line)
        pane(img, (332, 622, 692, 768), 73, line)
    img.putalpha(tile)
    return img


big, little = draw(False), draw(True)
sizes = [256, 128, 64, 48, 32, 24, 16]
images = [(little if n <= 32 else big).resize((n, n), Image.LANCZOS) for n in sizes]
images[0].save(sys.argv[1], format="ICO", sizes=[(n, n) for n in sizes], append_images=images[1:])
if len(sys.argv) > 2:
    big.resize((256, 256), Image.LANCZOS).save(sys.argv[2])
