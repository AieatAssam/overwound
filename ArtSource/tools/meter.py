"""Printed face of the tape health meter, 1024x576. Arc geometry must match Meter.shader: pivot (0.5, -0.20), radius 0.86 of the height units."""
import sys, math
from PIL import Image, ImageDraw, ImageFont
root = sys.argv[1]; K = 2; W, H = 1024 * K, 576 * K
fb = lambda s: ImageFont.truetype(root + '/Assets/Elapsong/Fonts/BarlowSemiCondensed_600SemiBold.ttf', int(s * K))
im = Image.new('RGB', (W, H), (255, 255, 255)); d = ImageDraw.Draw(im)
ink = (38, 26, 20); red = (176, 34, 22)
px, py = W * .5, H * 1.16; R = H * .86; A = 47
def pt(a, r): t = math.radians(a); return px + math.sin(t) * r, py - math.cos(t) * r
ang = lambda v: -A + 2 * A * v
def arc(v0, v1, r, w, c):
    n = 200; p = [pt(ang(v0 + (v1 - v0) * i / n), r) for i in range(n + 1)]; q = [pt(ang(v0 + (v1 - v0) * i / n), r - w) for i in range(n + 1)]
    d.polygon(p + q[::-1], fill=c)
arc(0, .30, R + 1 * K, 13 * K, red); arc(.30, 1, R, 5 * K, ink)
for i in range(21):
    v = i / 20; major = i % 4 == 0; c = red if v < .3 else ink
    a = ang(v); w = .30 if major else .16
    r0, r1 = R - 2 * K, R + (40 if major else 22) * K
    d.polygon([pt(a - w, r0), pt(a + w, r0), pt(a + w, r1), pt(a - w, r1)], fill=c)
    if major:
        t = Image.new('L', (200 * K, 90 * K), 0); ImageDraw.Draw(t).text((100 * K, 45 * K), str(i * 5), font=fb(50), fill=255, anchor='mm')
        t = t.rotate(-a, resample=Image.BICUBIC, expand=True); x, y = pt(a, R + 72 * K); im.paste(c, (int(x - t.width / 2), int(y - t.height / 2)), t)
d.text((W / 2, H * .575), 'TAPE HEALTH', font=fb(47), fill=ink, anchor='mm')
d.text((W / 2, H * .665), 'PERCENT', font=fb(27), fill=ink, anchor='mm')
im.resize((1024, 576), Image.LANCZOS).save(root + '/Assets/Elapsong/Textures/meter_face.png')
