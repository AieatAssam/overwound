"""Derives game-ready maps from the generated source scans. Usage: maps.py <repo root>"""
import sys, numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as nd
root = sys.argv[1]; src = root + '/ArtSource/textures/'; out = root + '/Assets/Elapsong/Textures/'
rng = np.random.default_rng(4)

def save(a, name): Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)).save(out + name)

def wood():
    im = Image.open(src + 'walnut_a.png').convert('RGB').resize((1024, 1536), Image.LANCZOS)
    a = np.asarray(im, np.float32) / 255
    lum = a @ np.array([.3, .59, .11], np.float32)
    # Even out large-scale lighting so the game's own light does the shading.
    low = nd.gaussian_filter(lum, 260, mode='reflect')
    a *= (low.mean() / low)[..., None]
    lum = a @ np.array([.3, .59, .11], np.float32)
    pores = np.clip((nd.gaussian_filter(lum, (9, 1.6)) - nd.gaussian_filter(lum, (1.2, .5))) * 9, 0, 1)
    fig = lum - nd.gaussian_filter(lum, 40)
    save(a, 'walnut_albedo.png')
    h = -pores * 1.0 + nd.gaussian_filter(fig, 2) * .6
    gx = nd.sobel(h, 1) * .5; gy = nd.sobel(h, 0) * .5
    n = np.dstack([.5 - gx * .5, .5 + gy * .5, np.clip(.46 + pores * .5 - fig * .8, 0, 1)])
    save(n, 'walnut_detail.png')  # RG = normal, B = roughness

def streaks():
    """Tileable machining marks: long along X, random across Y. R fine, G coarse, B blotch, A unused."""
    n = 1024
    def layer(sx, sy, seed):
        r = np.random.default_rng(seed).standard_normal((n, n)).astype(np.float32)
        r = nd.gaussian_filter(r, (sy, sx), mode='wrap'); return r / r.std()
    fine = layer(90, .55, 1) * .8 + layer(260, .8, 2) * .6
    coarse = layer(300, 3.2, 3) * .7 + layer(120, 9, 4) * .5
    blotch = layer(40, 40, 5)
    save(.5 + np.dstack([fine, coarse, blotch]) * .16, 'streaks.png')

def tape():
    """Radial profile of a tape pack: brightness and height of each layer edge. 1D, tileable."""
    n = 1024; r = rng.standard_normal(n)
    a = nd.gaussian_filter1d(r, .7, mode='wrap'); b = nd.gaussian_filter1d(rng.standard_normal(n), 5, mode='wrap'); c = nd.gaussian_filter1d(rng.standard_normal(n), 40, mode='wrap')
    v = .5 + .13 * a / a.std() + .09 * b / b.std() + .06 * c / c.std()
    popped = np.zeros(n); popped[rng.integers(0, n, 14)] = 1
    v += nd.gaussian_filter1d(popped, .8, mode='wrap') * .5
    save(np.repeat(np.repeat(v[None, :, None], 4, 0), 3, 2), 'tape_pack.png')

def digits():
    """Drum strip: 0-9 and 0 again, then a second strip of suffix characters."""
    f = ImageFont.truetype(root + '/Assets/Elapsong/Fonts/BarlowSemiCondensed_500Medium.ttf', 150)
    for name, chars in (('drum_digits', '0123456789'), ('drum_suffix', ' KMBTabcdefghijk')):
        ch = 160; w = 128; im = Image.new('L', (w, ch * len(chars)), 0); d = ImageDraw.Draw(im)
        for i, c in enumerate(chars):
            bb = d.textbbox((0, 0), c, font=f); capbb = d.textbbox((0, 0), '0', font=f)
            d.text((w / 2 - (bb[0] + bb[2]) / 2, i * ch + ch / 2 - (capbb[1] + capbb[3]) / 2), c, font=f, fill=255)
        im.save(out + name + '.png')

for f in (wood, streaks, tape, digits): f()
