"""Draws LearnLock's icon (a padlock with a play button, our own design) into src/LearnLock/LearnLock.ico."""
import sys
from PIL import Image, ImageDraw

def draw(size):
    s = size / 256
    img = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    # Rounded square background, the page's blue to purple.
    top, bottom = (47, 71, 168), (74, 42, 140)
    for y in range(size):
        t = y / max(1, size - 1)
        col = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3)) + (255,)
        d.line([(0, y), (size, y)], fill=col)
    mask = Image.new('L', (size, size), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, size - 1, size - 1], radius=int(52 * s), fill=255)
    img.putalpha(mask)
    d = ImageDraw.Draw(img)
    # Shackle
    w = max(2, int(22 * s))
    d.arc([int(78 * s), int(34 * s), int(178 * s), int(150 * s)], 180, 360, fill=(255, 212, 59, 255), width=w)
    d.line([(int(78 * s) + w // 2, int(92 * s)), (int(78 * s) + w // 2, int(120 * s))], fill=(255, 212, 59, 255), width=w)
    d.line([(int(178 * s) - w // 2, int(92 * s)), (int(178 * s) - w // 2, int(120 * s))], fill=(255, 212, 59, 255), width=w)
    # Body
    d.rounded_rectangle([int(54 * s), int(112 * s), int(202 * s), int(222 * s)], radius=int(22 * s), fill=(255, 255, 255, 255))
    # Play triangle
    d.polygon([(int(112 * s), int(138 * s)), (int(112 * s), int(196 * s)), (int(162 * s), int(167 * s))], fill=(47, 111, 237, 255))
    return img

sizes = [16, 24, 32, 48, 64, 128, 256]
images = [draw(n) for n in sizes]
images[-1].save(sys.argv[1], format='ICO', sizes=[(n, n) for n in sizes], append_images=images[:-1])
images[-1].save(sys.argv[1].replace('.ico', '-256.png'))
