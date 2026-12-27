"""Nine-slice panels, keys and icons for the console, drawn at 3x with the same upper-left key light as the 3D machine."""
import sys, os, math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
root = sys.argv[1]; out = root + '/Assets/Overwound/Resources/UI/'; os.makedirs(out, exist_ok=True)
K = 3; SS = 4
rng = np.random.default_rng(4)

def sdf(w, h, r, inset=0.0):
    """Signed distance to a rounded box in points, sampled at 3x. Negative inside."""
    y, x = np.mgrid[0:h * K, 0:w * K]; x = (x + .5) / K - w / 2; y = (y + .5) / K - h / 2
    qx = np.abs(x) - (w / 2 - inset) + r; qy = np.abs(y) - (h / 2 - inset) + r
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r, x, y
cov = lambda d: np.clip(.5 - d * K, 0, 1)
def smooth(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def save(name, rgb, a):
    im = np.dstack([np.clip(rgb, 0, 1), np.clip(a, 0, 1)]); Image.fromarray((im * 255 + rng.random(im.shape) * .999).clip(0, 255).astype('uint8'), 'RGBA').save(out + name + '.png')
def c(h): return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])
def over(dst, da, src, sa):
    a = sa + da * (1 - sa); rgb = (src * sa[..., None] + dst * (da * (1 - sa))[..., None]) / np.maximum(a, 1e-6)[..., None]; return rgb, a

def well(name, w, h, r, fill, depth=1.0):
    d, x, y = sdf(w, h, r, 1.2); vy = y / (h / 2)
    base = np.ones(d.shape + (3,)) * c(fill)
    sh = np.exp(np.minimum(d, 0) / 2.4) * np.clip(.55 - vy * .8 - x / w * .3, 0, 1) * depth
    base = base * (1 - .75 * sh)[..., None]
    a = cov(d)
    # the lower lip of the milled edge catches the light
    lip = cov(np.abs(d - .45) - .45) * np.clip(.10 + .55 * smooth(-.2, 1, vy) + .25 * x / w, 0, 1) * .42
    rgb, al = over(np.zeros_like(base), np.zeros_like(a), np.ones_like(base) * c('e8d9bd'), lip)
    dark = cov(np.abs(d - .3) - .5) * np.clip(-vy * .7 + .1, 0, 1) * .6
    rgb, al = over(rgb, al, np.zeros_like(base), dark); rgb, al = over(rgb, al, base, a); save(name, rgb, al)

def key(name, w, h, r, top, bot, edge, pressed=False, glow=None, rim=.5):
    pad = 4; W, H = w + pad * 2, h + pad * 2
    d, x, y = sdf(W, H, r, pad + (.4 if pressed else 0)); t = np.clip((y + h / 2) / h, 0, 1)
    rgb = np.zeros(d.shape + (3,)); al = np.zeros(d.shape)
    ds, _, _ = sdf(W, H, r, pad); sh = np.roll(np.roll(ds, int((.6 if pressed else 1.7) * K), 0), int((.3 if pressed else 1.1) * K), 1)
    rgb, al = over(rgb, al, np.zeros_like(rgb), .62 * np.clip(np.exp(-np.maximum(sh, 0) / (.8 if pressed else 1.5)), 0, 1) * (1 if not pressed else .7) * smooth(3.9, 2.4, sh))
    if glow is not None: rgb, al = over(rgb, al, np.ones_like(rgb) * c(glow), .16 * np.exp(-np.maximum(ds, 0) / 1.1) * smooth(3.9, 2.0, ds))
    body = c(top) * (1 - t[..., None]) + c(bot) * t[..., None]
    inner = np.exp(np.minimum(d, 0) / 1.1)
    gy, gx = np.gradient(d); gl = np.maximum(np.hypot(gx, gy), 1e-6); facing = (gx * -.45 + gy * -.89) / gl # edges that look towards the key light at the upper left
    body = body * (1 - .42 * inner * np.clip(-facing, 0, 1))[..., None]
    hi = inner ** 2 * np.clip(facing, 0, 1) * (rim * (.35 if pressed else 1))
    body = body + (c('fff4da') - body) * hi[..., None]
    yy, xx = np.mgrid[0:H * K, 0:W * K]; al = al * np.clip(np.minimum(np.minimum(xx, W * K - 1 - xx), np.minimum(yy, H * K - 1 - yy)) / (1.4 * K), 0, 1) # nothing may touch the border, or it wraps to the far side
    rgb, al = over(rgb, al, np.ones_like(rgb) * c(edge), cov(d - .55)); rgb, al = over(rgb, al, body, cov(d)); save(name, rgb, al)

well('well', 40, 40, 8, '1d1a17'); well('well_soft', 40, 40, 8, '29251f', .6); well('groove', 24, 24, 12, '0d0b0a'); well('slot', 16, 10, 5, '0d0b0a')
save('fade', np.ones((32, 8, 3)), np.repeat(smooth(0, 1, np.linspace(0, 1, 32))[:, None], 8, 1))
key('key_dark', 40, 40, 7, '4b4640', '2f2b27', '100e0c', rim=.42); key('key_dark_down', 40, 40, 7, '2c2824', '38332d', '100e0c', True, rim=.2)
key('key_amber', 40, 40, 7, 'ffdf9f', 'f0a640', '3a1d08', glow='ff8a1c', rim=.9); key('key_amber_down', 40, 40, 7, 'f3b75c', 'ffd58a', '3a1d08', True, glow='ff8a1c')
key('key_off', 40, 40, 7, '6b6050', '4d4437', '14100c', rim=.35)
key('tab_on', 40, 40, 6, '5a3414', '2e1a0c', '0c0806', True, rim=.3); key('tab_off', 40, 40, 6, '3d3833', '2a2622', '0c0a08', rim=.32)
key('knob', 26, 26, 13, 'f4e2bd', 'a98c5b', '1a120a', rim=1.0); key('lens', 14, 14, 7, 'ffd27a', 'ff8a1c', '2a1204', glow='ff8a1c', rim=1)
key('lens_off', 14, 14, 7, '4a2f18', '2a1a0e', '0f0906', rim=.4)
key('badge', 36, 36, 18, 'e9d6ae', 'a88c5c', '1a130b', rim=1.0); key('badge_off', 36, 36, 18, '5b5347', '3a342c', '100d0a', rim=.4)
key('sheet', 72, 72, 16, '3a3530', '221f1c', '080706', rim=.35)
key('key_coral', 40, 40, 7, 'ffbda2', 'e8694a', '3a0f08', glow='ff5a36', rim=.9); key('key_coral_down', 40, 40, 7, 'e87c5c', 'ffb094', '3a0f08', True, glow='ff5a36')
def window(name, w, h, r):
    """A small backlit window in a dark frame, like the tempo readout."""
    key(name, w, h, r, '3a3632', '262320', '0c0a08', rim=.55); im = np.asarray(Image.open(out + name + '.png')).astype(float) / 255
    d, x, y = sdf(w + 8, h + 8, r - 2.6, 6.6); vy = y / (h / 2); fill = np.ones(d.shape + (3,)) * c('170d07') + np.exp(-(vy ** 2) * 1.6)[..., None] * c('2a1608') * .55
    fill = fill * (1 - .7 * np.exp(np.minimum(d, 0) / 2.2) * np.clip(.6 - vy * .6, 0, 1))[..., None]
    lip = cov(np.abs(d - .5) - .4) * np.clip(.1 + .6 * vy, 0, 1) * .35
    rgb, al = over(im[..., :3], im[..., 3], np.ones_like(fill) * c('e8d9bd'), lip); rgb, al = over(rgb, al, fill, cov(d)); save(name, rgb, al)
window('ticket', 48, 40, 7)

def icon(name, draw, n=28):
    s = n * K * SS; im = Image.new('L', (s, s), 0); d = ImageDraw.Draw(im); draw(d, s / n); im = im.resize((n * K, n * K), Image.LANCZOS)
    o = Image.new('RGBA', im.size, (255, 255, 255, 0)); o.putalpha(im); o.save(out + 'icon_' + name + '.png')
def gear(d, u):
    q = 14 * u; pts = []
    for i in range(8):
        for a, r in ((-.17, 8.2), (-.12, 11.2), (.12, 11.2), (.17, 8.2)):
            t = i * math.pi / 4 + a; pts.append((q + math.cos(t) * r * u, q + math.sin(t) * r * u))
    d.polygon(pts, fill=255); d.ellipse([q - 8.6 * u, q - 8.6 * u, q + 8.6 * u, q + 8.6 * u], fill=255); d.ellipse([q - 3.7 * u, q - 3.7 * u, q + 3.7 * u, q + 3.7 * u], fill=0)
def reel(d, u):
    q = 14 * u; d.ellipse([q - 11 * u, q - 11 * u, q + 11 * u, q + 11 * u], fill=255)
    for i in range(3):
        t = math.radians(-90 + 120 * i); x, y = q + math.cos(t) * 6 * u, q + math.sin(t) * 6 * u; d.ellipse([x - 3 * u, y - 3 * u, x + 3 * u, y + 3 * u], fill=0)
    d.ellipse([q - 1.6 * u, q - 1.6 * u, q + 1.6 * u, q + 1.6 * u], fill=0)
def close(d, u):
    for a, b in (((8, 8), (20, 20)), ((20, 8), (8, 20))): d.line([a[0] * u, a[1] * u, b[0] * u, b[1] * u], fill=255, width=int(2.4 * u))
def speaker(d, u): d.polygon([(5 * u, 11 * u), (9 * u, 11 * u), (15 * u, 6 * u), (15 * u, 22 * u), (9 * u, 17 * u), (5 * u, 17 * u)], fill=255); [d.arc([(14 - r) * u, (14 - r) * u, (14 + r) * u, (14 + r) * u], -42, 42, fill=255, width=int(2 * u)) for r in (6, 10)]
def muted(d, u): d.polygon([(5 * u, 11 * u), (9 * u, 11 * u), (15 * u, 6 * u), (15 * u, 22 * u), (9 * u, 17 * u), (5 * u, 17 * u)], fill=255); d.line([18 * u, 11 * u, 24 * u, 17 * u], fill=255, width=int(2 * u)); d.line([24 * u, 11 * u, 18 * u, 17 * u], fill=255, width=int(2 * u))
def arrow(d, u): [d.line([(x + 0) * u, 8 * u, (x + 6) * u, 14 * u, x * u, 20 * u], fill=255, width=int(2.4 * u), joint='curve') for x in (8, 14)]
def crate(d, u):
    d.rounded_rectangle([4 * u, 8 * u, 24 * u, 22 * u], 2 * u, outline=255, width=int(2 * u)); d.line([4 * u, 15 * u, 24 * u, 15 * u], fill=255, width=int(1.6 * u)); [d.line([x * u, 5 * u, x * u, 8 * u], fill=255, width=int(2 * u)) for x in (9, 14, 19)]
for n, f in dict(gear=gear, reel=reel, close=close, speaker=speaker, muted=muted, arrow=arrow, crate=crate).items(): icon(n, f)
