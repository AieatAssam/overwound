"""Prime numerals for the ring engravings: one 256 px cell per prime, stacked."""
import sys
from PIL import Image, ImageDraw, ImageFont
root = sys.argv[1]
F = root + '/Assets/Overwound/Fonts/BarlowSemiCondensed_600SemiBold.ttf'
P = [3, 5, 7, 11, 13, 17, 19, 23]
im = Image.new('L', (256, 256 * len(P)), 0); d = ImageDraw.Draw(im)
for i, p in enumerate(P):
    f = ImageFont.truetype(F, 250 if p < 10 else 205)
    d.text((128, 256 * i + 128), str(p), font=f, fill=255, anchor='mm')
im.save(root + '/Assets/Overwound/Textures/numerals.png')
