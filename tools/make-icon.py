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


def pane(img, box, r, line):
    m = shape(box, r)
    shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    shadow.putalpha(ImageChops.offset(m, 0, 22).filter(ImageFilter.GaussianBlur(26)).point(lambda v: v * 90 // 255))
    img.alpha_composite(shadow)
    face = ramp((255, 255, 255, 255), (170, 190, 220, 255))
    a = Image.linear_gradient("L").resize((S, S)).point(lambda v: 235 - v * 120 // 255)
    face.putalpha(ImageChops.multiply(a, m))
    img.alpha_composite(face)
    x0, y0, x1, y1 = box
    inner = shape((x0 + line, y0 + line, x1 - line, y1 - line), max(1, r - line))
    rim = Image.new("RGBA", (S, S), (255, 255, 255, 255))
    rim.putalpha(ImageChops.multiply(ImageChops.subtract(m, inner), ramp((255,) * 4, (120,) * 4).convert("L")))
    img.alpha_composite(rim)


def draw(small):
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    base = ramp((58, 72, 104, 255), (14, 17, 26, 255))
    base.putalpha(shape((32, 32, 992, 992), 232))
    img.alpha_composite(base)
    line = 0 if small else 10
    if small:
        pane(img, (190, 210, 834, 500), 120, line)
        pane(img, (300, 610, 724, 790), 90, line)
    else:
        pane(img, (212, 238, 812, 540), 112, line)
        pane(img, (332, 622, 692, 768), 73, line)
    return img


big, little = draw(False), draw(True)
sizes = [256, 128, 64, 48, 32, 24, 16]
images = [(little if n <= 32 else big).resize((n, n), Image.LANCZOS) for n in sizes]
images[0].save(sys.argv[1], format="ICO", sizes=[(n, n) for n in sizes], append_images=images[1:])
if len(sys.argv) > 2:
    big.resize((256, 256), Image.LANCZOS).save(sys.argv[2])
