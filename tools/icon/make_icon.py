"""Draws LearnLock's icon (a padlock with a play button, our own design) into src/LearnLock/LearnLock.ico.

Every size is drawn on its own at 16 times its size and scaled down, so edges are smooth, and the small sizes
get bolder, simpler shapes instead of a shrunken large picture.
"""
import io
import struct
import sys

from PIL import Image, ImageDraw

NAVY, VIOLET, LILAC, WHITE = (0, 0, 81), (96, 0, 224), (181, 146, 255), (255, 255, 255)
SIZES = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
OVER = 16


def draw(size):
    side = min(size * OVER, 4096)
    u = side / 256
    small = size <= 24
    img = Image.new('RGBA', (side, side), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    box = lambda x0, y0, x1, y1: [x0 * u, y0 * u, x1 * u - 1, y1 * u - 1]
    d.rounded_rectangle(box(0, 0, 256, 256), radius=56 * u, fill=NAVY)
    w = 30 if small else 22
    d.arc(box(72, 30, 184, 142), 180, 360, fill=LILAC, width=round(w * u))
    d.rectangle(box(72, 84, 72 + w, 124), fill=LILAC)
    d.rectangle(box(184 - w, 84, 184, 124), fill=LILAC)
    d.rounded_rectangle(box(44, 108, 212, 226), radius=24 * u, fill=WHITE)
    tri = [(100, 128), (100, 206), (168, 167)] if small else [(106, 134), (106, 200), (162, 167)]
    d.polygon([(x * u, y * u) for x, y in tri], fill=VIOLET)
    return img.resize((size, size), Image.LANCZOS)


def write_ico(path, images):
    # Written by hand: Pillow would scale all sizes from one picture instead of using ours.
    blobs = []
    for im in images:
        buf = io.BytesIO()
        im.save(buf, 'PNG', optimize=True)
        blobs.append(buf.getvalue())
    offset = 6 + 16 * len(images)
    out = struct.pack('<HHH', 0, 1, len(images))
    for im, blob in zip(images, blobs):
        n = im.width % 256
        out += struct.pack('<BBBBHHII', n, n, 0, 0, 1, 32, len(blob), offset)
        offset += len(blob)
    with open(path, 'wb') as f:
        f.write(out + b''.join(blobs))


frames = [draw(n) for n in SIZES]
write_ico(sys.argv[1], frames)
if len(sys.argv) > 2:  # a contact sheet to look at
    sheet = Image.new('RGB', (sum(SIZES) + 10 * len(SIZES), 256), (236, 236, 240))
    x = 5
    for f in frames:
        sheet.paste(f, (x, 0), f)
        x += f.width + 10
    sheet.save(sys.argv[2])
