"""Renders the VirtualDisk Inspector app icon (drive with platter + magnifier) as multi-size ICO and PNG.

Usage: python make_icon.py <out.ico> <out-256.png>   (needs numpy + Pillow)
Rendered with signed distance fields at 1024 px and downsampled, so all sizes stay crisp.
"""
import sys

import numpy as np
from PIL import Image, ImageFilter

S = 1024
yy, xx = np.mgrid[0:S, 0:S].astype(np.float32) + 0.5


def cov(sdf, aa=1.2):
    """Anti-aliased coverage from a signed distance (negative = inside)."""
    return np.clip(0.5 - sdf / aa, 0.0, 1.0)


def rrect(x0, y0, x1, y1, r):
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    hx, hy = (x1 - x0) / 2 - r, (y1 - y0) / 2 - r
    qx, qy = np.abs(xx - cx) - hx, np.abs(yy - cy) - hy
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r


def circle(cx, cy, r):
    return np.hypot(xx - cx, yy - cy) - r


def capsule(ax, ay, bx, by, r):
    pax, pay, bax, bay = xx - ax, yy - ay, bx - ax, by - ay
    h = np.clip((pax * bax + pay * bay) / (bax * bax + bay * bay), 0, 1)
    return np.hypot(pax - bax * h, pay - bay * h) - r


def lerp(c0, c1, t):
    t = np.clip(t, 0, 1)[..., None]
    return np.array(c0, np.float32) * (1 - t) + np.array(c1, np.float32) * t


def hexc(h):
    h = h.lstrip('#')
    return [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]


img = np.zeros((S, S, 4), np.float32)  # premultiplied RGBA


def paint(color, alpha):
    """Composite a colour layer (HxWx3 or rgb) with coverage alpha over the image (premultiplied 'over')."""
    global img
    a = np.clip(alpha, 0, 1)[..., None]
    col = np.broadcast_to(np.asarray(color, np.float32), (S, S, 3))
    img[..., :3] = col * a + img[..., :3] * (1 - a)
    img[..., 3:] = a + img[..., 3:] * (1 - a)


# ── soft drop shadow ─────────────────────────────────────────────
shadow = Image.fromarray((cov(rrect(130, 210, 830, 820, 100)) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(28))
paint(hexc('#0B1B3A'), np.asarray(shadow, np.float32) / 255 * 0.35)

# ── drive body ───────────────────────────────────────────────────
body = rrect(110, 160, 830, 790, 96)
paint(lerp(hexc('#3A80E8'), hexc('#1442A0'), (yy - 160) / 630), cov(body))
# subtle top sheen + inner highlight line
paint(hexc('#FFFFFF'), cov(body) * np.clip(1 - (yy - 160) / 260, 0, 1) * 0.10)
paint(hexc('#9CC4FF'), cov(np.abs(rrect(118, 168, 822, 782, 88)) - 3) * np.clip(1 - (yy - 170) / 400, 0, 1) * 0.55)

# bottom bezel with LED and vents
bezel = np.maximum(body, -(yy - 680))
paint(lerp(hexc('#163D8F'), hexc('#0E2F74'), (yy - 680) / 110), cov(bezel))
paint(hexc('#5B8FE0'), cov(np.abs(yy - 681) - 2.5) * cov(body) * 0.6)
for i in range(5):
    paint(hexc('#0A245C'), cov(capsule(250 + i * 52, 735, 250 + i * 52 + 22, 735, 9)))
glow = Image.fromarray((cov(circle(185, 735, 22)) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(18))
paint(hexc('#5CFF8F'), np.asarray(glow, np.float32) / 255 * 0.7)
paint(lerp(hexc('#B6FFCB'), hexc('#22C55E'), np.hypot(xx - 178, yy - 728) / 24), cov(circle(185, 735, 17)))

# ── platter ──────────────────────────────────────────────────────
pcx, pcy, pr = 400, 420, 215
d = np.hypot(xx - pcx, yy - pcy)
paint(hexc('#0F3584'), cov(circle(pcx, pcy + 8, pr + 6)) * 0.45)
platter = lerp(hexc('#FBFDFF'), hexc('#B9C6D8'), d / pr)
# anisotropic "brushed" sheen
ang = np.arctan2(yy - pcy, xx - pcx)
platter = platter + (np.cos(ang * 2 - 0.8) * 0.06)[..., None]
paint(np.clip(platter, 0, 1), cov(circle(pcx, pcy, pr)))
for rr in (170, 128, 92):
    paint(hexc('#8FA2BD'), cov(np.abs(d - rr) - 1.6) * 0.45)
paint(lerp(hexc('#6E829F'), hexc('#4A5D7A'), d / 46), cov(circle(pcx, pcy, 46)))
paint(hexc('#E8EEF6'), cov(circle(pcx, pcy, 16)))
# read arm
paint(hexc('#0F3584'), cov(capsule(700, 250, 520, 400, 20)) * 0.35)
paint(lerp(hexc('#F1F5FA'), hexc('#AEBBCD'), (yy - 240) / 180), cov(capsule(695, 240, 515, 390, 15)))
paint(lerp(hexc('#DCE4EE'), hexc('#8D9DB5'), np.hypot(xx - 695, yy - 240) / 40), cov(circle(695, 240, 36)))

# ── magnifier ────────────────────────────────────────────────────
mcx, mcy, mr, ring = 690, 655, 185, 42
# handle (behind ring)
hx0, hy0 = mcx + (mr + 10) * 0.7071, mcy + (mr + 10) * 0.7071
paint(hexc('#0B1B3A'), cov(capsule(hx0 + 8, hy0 + 10, 940, 948, 44)) * 0.18)
handle = capsule(hx0, hy0, 930, 935, 46)
t = ((xx - hx0) - (yy - hy0)) / 130 + 0.5  # across the handle
paint(lerp(hexc('#FFC955'), hexc('#D9820B'), t), cov(handle))
paint(hexc('#FFE7A8'), cov(capsule(hx0 - 8, hy0 + 6, 915, 922, 9)) * 0.55)
# glass: tint + darken behind for depth
glass = circle(mcx, mcy, mr - ring / 2)
paint(hexc('#E7F4FF'), cov(glass) * 0.42)
paint(lerp(hexc('#FFFFFF'), hexc('#BFE3FF'), np.hypot(xx - (mcx - 60), yy - (mcy - 70)) / mr), cov(glass) * 0.28)
# highlight crescent
crescent = np.maximum(circle(mcx - 18, mcy - 18, mr - ring / 2 - 26), -circle(mcx + 26, mcy + 26, mr - ring / 2 - 20))
paint(hexc('#FFFFFF'), cov(crescent) * 0.55)
# ring
ring_sdf = np.abs(np.hypot(xx - mcx, yy - mcy) - mr) - ring / 2
paint(lerp(hexc('#56657C'), hexc('#1E2836'), ((yy - mcy) + (xx - mcx)) / (2.4 * mr) + 0.5), cov(ring_sdf))
paint(hexc('#A9B6C8'), cov(np.abs(np.hypot(xx - mcx, yy - mcy) - (mr - ring / 2 + 3)) - 2.2) * np.clip((-(yy - mcy) - (xx - mcx)) / mr, 0, 1) * 0.8)
paint(hexc('#8796AB'), cov(np.abs(np.hypot(xx - mcx, yy - mcy) - (mr + ring / 2 - 3)) - 2) * np.clip((-(yy - mcy) - (xx - mcx)) / mr, 0, 1) * 0.6)

# ── export ───────────────────────────────────────────────────────
rgba = img.copy()
a = rgba[..., 3:4]
rgba[..., :3] = np.where(a > 0, rgba[..., :3] / np.maximum(a, 1e-6), 0)
big = Image.fromarray((np.clip(rgba, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGBA')

sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
frames = []
for s in sizes:
    im = big.resize((s, s), Image.LANCZOS)
    if s <= 32:
        im = im.filter(ImageFilter.UnsharpMask(radius=0.6, percent=60, threshold=0))
    frames.append(im)
frames[-1].save(sys.argv[1], format='ICO', sizes=[(s, s) for s in sizes], append_images=frames[:-1])
big.resize((256, 256), Image.LANCZOS).save(sys.argv[2])
if len(sys.argv) > 3:
    big.save(sys.argv[3])
