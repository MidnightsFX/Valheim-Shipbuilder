"""Draws Shipbuilder's ship textures and a review sheet.

Usage: python make_textures.py [reference_dir]

Every texture is drawn in code at four times its size and averaged down, so the set is the same on every run.
They are written into Shipbuilder/Assets/Textures, which the mod embeds and loads at start-up.
The colours are near-neutral: the game tints each one with its tier's colour from ShipTiers.yaml, so the sheet
shows them tinted the way the game will. reference_dir, if given, is a texture dump from the game
(ShipbuilderAutoTest with VALHEIM_TEST_SB_DUMP) and puts the game's own boat textures on the sheet.

The game's own textures are small (the Karve's whole hull is 256 px, a wall plank 128 px), so these are too:
a plank strip is 64 px across and 256 px along 2 m.
"""
import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "Shipbuilder", "Assets", "Textures")
SHEET = os.path.join(HERE, "..", "..", "docs", "plans", "texture-sheet.png")
SCALE = 4

# The planks texture has four strips of 64 px, from the bottom: two hull planks, the top plank under the
# gunwale and a deck board. Each strip runs 2 m along its plank.
PLANK_PX = (256, 256)
STRIP = 64
TIMBER_PX = 128
METAL_PX = 64
ROPE_PX = (64, 32)
# The Great Slipway's stone: one tile is 2 m of wall in four courses (SlipwayGeometry.StoneUv).
STONE_PX = 256


def noise(rng, h, w, sx, sy):
    """Gaussian-filtered white noise, periodic in both directions; sx and sy are feature sizes in pixels."""
    white = rng.standard_normal((h, w))
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.fftfreq(w)[None, :]
    filt = np.exp(-2.0 * math.pi ** 2 * ((fx * sx) ** 2 + (fy * sy) ** 2))
    n = np.real(np.fft.ifft2(np.fft.fft2(white) * filt))
    return (n - n.mean()) / (n.std() + 1e-9)


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def wrap(d, period):
    return (d + period / 2.0) % period - period / 2.0


def shrink(a, factor=SCALE):
    """Box-averages an (h, w) or (h, w, c) array down by `factor`."""
    h, w = a.shape[:2]
    shape = (h // factor, factor, w // factor, factor) + a.shape[2:]
    return a.reshape(shape).mean(axis=(1, 3))


def cells(rng, h, w, count):
    """Distances to the nearest and second-nearest of `count` random points, periodic in both directions."""
    pts = rng.random((count, 2)) * [h, w]
    y = np.arange(h)[:, None, None]
    x = np.arange(w)[None, :, None]
    d = np.sqrt(wrap(y - pts[None, None, :, 0], h) ** 2 + wrap(x - pts[None, None, :, 1], w) ** 2)
    d.sort(axis=2)
    return d[:, :, 0], d[:, :, 1]


# Each wood's grain: brightness, how dark the grain lines are, grain lines across a plank, how much the grain
# wanders, fibre streaks, knots per strip (and how big they are and how far the grain swirls round them), hue,
# and its extra marks.
WOODS = {
    "wood": dict(base=0.80, contrast=0.24, rings=11, warp=1.4, fibre=0.08, knots=2, hue=(1.0, 0.96, 0.90), pegs=True),
    "finewood": dict(base=0.86, contrast=0.16, rings=17, warp=0.9, fibre=0.06, knots=1, hue=(1.0, 0.97, 0.92)),
    "elderbark": dict(base=0.76, contrast=0.28, rings=9, warp=2.0, fibre=0.13, knots=2, hue=(0.96, 1.0, 0.93), checks=10),
    "roundlog": dict(base=0.82, contrast=0.30, rings=10, warp=1.2, fibre=0.07, knots=2, hue=(1.0, 0.94, 0.88), resin=True),
    # Yggdrasil shoots are knotted all along, so the grain swirls everywhere.
    "yggdrasil": dict(base=0.84, contrast=0.32, rings=14, warp=3.0, fibre=0.10, knots=30, knot_size=1.3, swirl=2.6,
                      hue=(1.0, 0.96, 0.88)),
    "blackwood": dict(base=0.95, contrast=0.30, rings=12, warp=1.0, fibre=0.08, knots=1, hue=(1.0, 0.97, 0.95), char=True, scales=True),
    # Hard, close and straight grained like the game's Deep North timber, worn pale at the edges, with a pale top
    # plank carrying the carved band.
    "frostwood": dict(base=0.74, contrast=0.20, rings=26, warp=0.3, fibre=0.04, knots=0, hue=(1.0, 0.97, 0.92),
                      worn=True, carving=True, pale_top=True),
}
# Wood is drawn light so the tier colour sets its hue, but not so light that a pale tier colour turns white in
# daylight.
WOOD_LEVEL = 0.88

# The tiers, as ShipTiers.yaml has them by default: wood, reinforcement, wood colour, metal colour.
TIERS = [
    ("Meadows", "wood", "resin", "#B08850", "#C98A2E"),
    ("Black Forest", "finewood", "bronze", "#946842", "#B08D57"),
    ("Swamp", "elderbark", "iron", "#5E4A36", "#6B6E70"),
    ("Mountain", "roundlog", "silver", "#B08A66", "#C9D1D8"),
    ("Plains", "finewood", "blackmetal", "#4A382C", "#2B2E31"),
    ("Mistlands", "yggdrasil", "eitr", "#AE8444", "#46B4F0"),
    ("Ashlands", "blackwood", "flametal", "#3A2724", "#E0652A"),
    ("Deep North", "frostwood", "bloodgold", "#8D6F52", "#C23B3B"),
]
ROPE_COLOR = (0.55, 0.44, 0.29)
DARK = 0.62  # ShipMaterials darkens the wood colour by this for frames, keel and stems


def grain(rng, p, h, w, rings, y01):
    """Weathered grain along x: fine streaks, thin latewood lines that come and go, knots, and the blotches and
    water stains the game's own boats have."""
    phase = rings * y01 + p["warp"] * 0.35 * noise(rng, h, w, w / 2.5, h / 1.5) + 0.12 * noise(rng, h, w, w / 10.0, h / 5.0)
    dark = np.zeros((h, w))
    height = np.zeros((h, w))
    yy = np.arange(h)[:, None].astype(float)
    xx = np.arange(w)[None, :].astype(float)
    spread = 0.7 if p["knots"] > 4 else 0.4
    for _ in range(p["knots"]):
        if rng.random() < 0.35:
            continue
        kx, ky = rng.random() * w, (0.5 - spread / 2 + spread * rng.random()) * h
        r = h * (0.03 + 0.04 * rng.random()) * p.get("knot_size", 1.0)
        dx = wrap(xx - kx, w)
        dy = yy - ky
        d2 = (dx / 1.8) ** 2 + dy ** 2
        phase += p.get("swirl", 1.0) * np.exp(-d2 / (2 * (2.4 * r) ** 2))
        core = np.exp(-d2 / (2 * r ** 2))
        dark += 0.5 * core / max(1.0, p.get("knot_size", 1.0))
        height -= 0.6 * core
    strength = np.clip(0.55 + 0.45 * noise(rng, h, w, w / 6.0, h / 2.0), 0, 1)
    lines = (0.5 - 0.5 * np.cos(2 * math.pi * phase)) ** 5 * strength
    streaks = 0.6 * noise(rng, h, w, 60.0, 1.6) + 0.4 * noise(rng, h, w, 220.0, 5.0)
    # Long and faint: each strip repeats every 2 m, and round blotches would show the repeat as a pattern.
    blotch = noise(rng, h, w, w / 3.0, h / 1.3)
    stains = np.clip(noise(rng, h, w, 70.0, 22.0) - 1.1, 0, None)
    lum = (p["base"] - p["contrast"] * lines + p["fibre"] * streaks + 0.04 * blotch
           - 0.22 * np.clip(stains, 0, 1) - 0.35 * dark)
    height += -0.6 * lines + 0.35 * streaks
    return lum, height


def worn_scuffs(rng, h, w):
    """Long, thin pale patches along the grain where the surface has worn down."""
    return np.clip(noise(rng, h, w, 90.0, 2.0) - 1.3, 0, 1)


def checks(rng, h, w, count, length):
    """Thin cracks along the grain."""
    mask = np.zeros((h, w))
    xx = np.arange(w)[None, :].astype(float)
    yy = np.arange(h)[:, None].astype(float)
    for _ in range(count):
        x0, y0 = rng.random() * w, rng.random() * h
        span = length * (0.5 + rng.random())
        t = wrap(xx - x0, w) / span
        along = np.clip(1.0 - (2 * t) ** 2, 0, 1)
        dy = wrap(yy - y0 - 2.0 * np.sin(t * 3 + rng.random() * 6), h)
        mask = np.maximum(mask, along * np.exp(-(dy / 1.6) ** 2))
    return mask


def char_marks(rng, h, w, count):
    """Alligatored charring on timber: dark cracks between raised blocks."""
    d1, d2 = cells(rng, h, w, count)
    edge = np.exp(-((d2 - d1) / 2.5) ** 2)
    return edge, (d2 - d1)


def fasteners(h, w, y, spacing, radius, pegs, jitter_rng):
    """A row of rivet heads (or wooden pegs) at height y: albedo multiplier and height."""
    alb = np.ones((h, w))
    hgt = np.zeros((h, w))
    n = max(1, int(round(w / spacing)))
    yy = np.arange(h)[:, None].astype(float)
    xx = np.arange(w)[None, :].astype(float)
    for i in range(n):
        cx = (i + 0.5) * w / n + jitter_rng.normal(0, 2.0)
        cy = y + jitter_rng.normal(0, 1.0)
        d = np.sqrt(wrap(xx - cx, w) ** 2 + (yy - cy) ** 2) / radius
        head = np.clip(1 - d ** 2, 0, 1)
        if pegs:
            alb *= 1 - 0.25 * np.exp(-((d - 0.85) / 0.25) ** 2) + 0.08 * head
            hgt += 0.3 * head
        else:
            rim = np.exp(-((d - 1.0) / 0.35) ** 2)
            stain = np.exp(-(wrap(xx - cx, w) / (radius * 1.2)) ** 2 - ((yy - cy + radius * 1.5) / (radius * 2.5)) ** 2)
            glint = np.exp(-(((wrap(xx - cx, w) + radius * 0.35) ** 2 + (yy - cy + radius * 0.35) ** 2) / (radius * 0.35) ** 2))
            alb *= np.where(d < 1, 0.32 + 0.9 * glint, 1.0) * (1 - 0.35 * rim) * (1 - 0.30 * stain)
            hgt += 1.6 * np.sqrt(head)
    return alb, hgt


def scales(h, w, size):
    """Overlapping fish scales, like the Drakkar's hull: the outline of each scale's lower edge."""
    yy = np.arange(h)[:, None].astype(float)
    xx = np.arange(w)[None, :].astype(float)
    line = np.zeros((h, w))
    rows = int(math.ceil(h / (size * 0.55))) + 2
    cols = int(round(w / size))
    for j in range(-1, rows):
        cy = j * size * 0.55
        for i in range(cols):
            cx = (i + 0.5 * (j % 2)) * w / cols
            d = np.sqrt(wrap(xx - cx, w) ** 2 + (yy - cy) ** 2)
            arc = np.exp(-((d - size * 0.5) / 2.2) ** 2) * (yy < cy)
            line = np.maximum(line, arc)
    return line


def interlace(h, w, band_y, band_h, waves):
    """A carved band: two crossing waves between two border lines."""
    yy = np.arange(h)[:, None].astype(float)
    xx = np.arange(w)[None, :].astype(float)
    s = np.sin(2 * math.pi * waves * xx / w)
    line = np.zeros((h, w))
    for sign in (1, -1):
        line = np.maximum(line, np.exp(-((yy - band_y - sign * s * band_h * 0.32) / 3.0) ** 2))
    for edge in (band_y - band_h / 2, band_y + band_h / 2):
        line = np.maximum(line, np.exp(-((yy - edge) / 2.2) ** 2))
    return line


def plank_strip(rng, p, kind):
    """One 2 m strip, drawn at SCALE times its size: 'hull', 'top' (the plank under the gunwale) or 'deck'."""
    h, w = STRIP * SCALE, PLANK_PX[0] * SCALE
    y01 = (h - 1 - np.arange(h))[:, None] / (h - 1)  # 0 at the strip's bottom edge, 1 at its top
    lum, hgt = grain(rng, p, h, w, p["rings"] * (1.0 if kind != "deck" else 0.8), y01)
    yy = (h - 1 - np.arange(h))[:, None].astype(float)
    xx = np.arange(w)[None, :].astype(float)
    alb = np.ones((h, w))
    if p.get("checks"):
        c = checks(rng, h, w, p["checks"] // 2, w / 8)
        alb *= 1 - 0.45 * c
        hgt -= 0.8 * c
    if p.get("resin"):
        r = np.clip(noise(rng, h, w, 40.0, 3.0) - 1.6, 0, None)
        alb *= 1 - 0.35 * np.clip(r, 0, 1)
    if p.get("worn"):
        # Worn pale along the rounded lower edge and in long scuffs with the grain.
        edge = smoothstep(0.0, 0.04, y01) * (1 - smoothstep(0.05, 0.18, y01))
        lum += 0.26 * edge + 0.30 * worn_scuffs(rng, h, w)
    if p.get("pale_top") and kind == "top":
        lum += 0.24
    if kind in ("hull", "top"):
        # The plank above laps over this one's top edge and shades it; the bottom edge is rounded and catches
        # the light, with a dark seam under it.
        alb *= 1 - 0.38 * smoothstep(0.78, 1.0, y01) ** 1.4
        alb *= 1 + 0.10 * (1 - smoothstep(0.0, 0.08, y01))
        alb *= 1 - 0.50 * (1 - smoothstep(0.0, 0.025, y01))
        hgt -= 3.0 * (1 - smoothstep(0.0, 0.07, y01)) ** 2
        if p.get("scales") and kind == "hull":
            line = scales(h, w, h * 0.55)
            alb *= 1 - 0.55 * line
            hgt -= 1.2 * line
        if p.get("carving") and kind == "top":
            line = interlace(h, w, h * 0.5, h * 0.42, 6)
            alb *= 1 - 0.40 * line
            hgt -= 1.5 * line
        a, b = fasteners(h, w, h * 0.10, w / 12.0, 6.5 if not p.get("pegs") else 7.5, p.get("pegs", False), rng)
        alb *= a
        hgt += b
        # One scarf joint per strip, slanted, with a fastener at each end.
        sx = rng.random() * w
        seam = np.exp(-(wrap(xx - sx - 0.07 * w * y01, w) / 2.2) ** 2)
        alb *= 1 - 0.55 * seam
        hgt -= 1.2 * seam
    else:
        # Deck boards: tarred seams along both edges, a butt end and a pair of nails every metre.
        alb *= 1 - 0.65 * (1 - smoothstep(0.0, 0.05, y01))
        alb *= 1 - 0.65 * smoothstep(0.95, 1.0, y01)
        hgt -= 2.5 * ((1 - smoothstep(0.0, 0.06, y01)) + smoothstep(0.94, 1.0, y01))
        sx = rng.random() * w
        seam = np.exp(-(wrap(xx - sx, w) / 2.0) ** 2)
        alb *= 1 - 0.6 * seam
        hgt -= 1.5 * seam
        for y in (h * 0.28, h * 0.72):
            a, b = fasteners(h, w, y, w / 2.0, 5.0, False, rng)
            alb *= a
            hgt += 0.6 * b
        grime = np.clip(noise(rng, h, w, w / 10.0, h / 2.0), 0, None)
        alb *= 1 - 0.10 * grime
    return WOOD_LEVEL * np.clip(lum, 0, 1.2) * alb, hgt


def timber(rng, p):
    """A tile of plain timber for frames, keel and stems: grain along x, tiling both ways."""
    h = w = TIMBER_PX * SCALE
    y01 = np.arange(h)[:, None] / h
    lum, hgt = grain(rng, p, h, w, int(round(p["rings"] * 2.5)), y01)
    alb = np.ones((h, w))
    c = checks(rng, h, w, 3 + p.get("checks", 0) // 2, w / 3)
    alb *= 1 - 0.5 * c
    hgt -= c
    if p.get("char"):
        edge, block = char_marks(rng, h, w, 30)
        alb *= 1 - 0.35 * edge
        hgt += 0.5 * np.clip(block / 12.0, 0, 1)
    if p.get("worn"):
        lum += 0.30 * worn_scuffs(rng, h, w)
    return WOOD_LEVEL * np.clip(lum, 0, 1.2) * alb, hgt


# Each metal: brightness, hammer dents, scratches, speckle, a colour shift where it has weathered, and whether
# it glows (veins or cracks, drawn into an emission map).
METALS = {
    "bronze": dict(base=0.94, dents=0.3, scratches=10, speckle=0.02, spots=(0.80, 1.06, 1.02), spot_amt=0.22),
    "iron": dict(base=0.66, dents=1.0, scratches=8, speckle=0.06, spots=(1.12, 0.90, 0.76), spot_amt=0.45),
    "silver": dict(base=0.92, dents=0.25, scratches=14, speckle=0.02),
    "blackmetal": dict(base=0.58, dents=0.8, scratches=4, speckle=0.12),
    "eitr": dict(base=0.78, dents=0.2, scratches=3, speckle=0.03, glow="veins"),
    "flametal": dict(base=0.62, dents=0.6, scratches=2, speckle=0.06, glow="cracks"),
    "bloodgold": dict(base=0.90, dents=0.2, scratches=5, speckle=0.02, engraved=True),
}


def metal(rng, m):
    h = w = METAL_PX * SCALE
    d1, d2 = cells(rng, h, w, 26)
    dents = (d1 / 22.0) ** 2
    hgt = -m["dents"] * np.clip(1 - dents, 0, 1)
    lum = m["base"] + 0.06 * noise(rng, h, w, 40.0, 40.0) + m["speckle"] * noise(rng, h, w, 1.2, 1.2)
    lum -= 0.06 * m["dents"] * np.exp(-((d2 - d1) / 3.0) ** 2)
    xx = np.arange(w)[None, :].astype(float)
    yy = np.arange(h)[:, None].astype(float)
    for _ in range(m["scratches"]):
        a = rng.random() * math.pi
        cx, cy, length = rng.random() * w, rng.random() * h, w * (0.1 + 0.25 * rng.random())
        dx, dy = wrap(xx - cx, w), wrap(yy - cy, h)
        along = dx * math.cos(a) + dy * math.sin(a)
        across = -dx * math.sin(a) + dy * math.cos(a)
        lum += 0.10 * np.exp(-(across / 1.2) ** 2) * (np.abs(along) < length / 2)
    rgb = np.repeat(np.clip(lum, 0, 1.1)[:, :, None], 3, axis=2)
    if "spots" in m:
        s = np.clip(noise(rng, h, w, 6.0, 6.0) - 0.9, 0, None)
        s = np.clip(s * m["spot_amt"], 0, 1)[:, :, None]
        rgb = rgb * (1 - s) + rgb * np.array(m["spots"]) * 0.85 * s
    glow = None
    if m.get("glow") == "veins":
        v = np.exp(-(noise(rng, h, w, 14.0, 14.0) / 0.10) ** 2)
        glow = np.clip(v, 0, 1)
        hgt -= 0.6 * glow
    elif m.get("glow") == "cracks":
        e1, e2 = cells(rng, h, w, 18)
        glow = np.exp(-((e2 - e1) / 2.2) ** 2)
        rgb *= (1 - 0.5 * glow)[:, :, None]
        hgt -= 1.0 * glow
    if m.get("engraved"):
        line = interlace(h, w, h * 0.5, h * 0.6, 2)
        rgb *= (1 - 0.35 * line)[:, :, None]
        hgt -= 1.0 * line
    return rgb, hgt, glow


def rope(rng):
    """Three strands twisted along the rope, which runs along v."""
    w, h = ROPE_PX[0] * SCALE, ROPE_PX[1] * SCALE
    u = np.arange(w)[None, :] / w
    v = np.arange(h)[:, None] / h
    phase = (3 * u + 2 * v) % 1.0
    strand = np.sin(math.pi * ((phase * 3) % 1.0))
    fibre = noise(rng, h, w, 6.0, 1.0)
    lum = 0.55 + 0.35 * strand + 0.05 * fibre
    hgt = 2.0 * strand + 0.2 * fibre
    return lum, hgt


def stone(rng):
    """Dressed stone blocks in four courses, each course's joints staggered from the last, with sunken mortar,
    chamfered edges, a chiselled face and a little lichen. Tiles both ways."""
    h = w = STONE_PX * SCALE
    courses = 4
    course = h // courses
    # Wobbles the joints so the blocks are hewn, not sawn.
    wy = 6.0 * noise(rng, h, w, 60.0, 60.0)
    wx = 6.0 * noise(rng, h, w, 60.0, 60.0)
    yy = (np.arange(h)[:, None] + wy) % h
    xx = (np.arange(w)[None, :] + wx) % w
    row = (yy // course).astype(int) % courses
    in_row = yy - row * course
    edge_y = np.minimum(in_row, course - in_row)
    edge_x = np.full((h, w), 1e9)
    block = np.zeros((h, w), dtype=int)
    shade = np.zeros(courses * 8)
    tone = rng.normal(0.0, 1.0, courses * 8)
    for r in range(courses):
        # Joints along the course: blocks 0.6 to 1.2 m long, the course starting where the last one's middle was.
        joints, x = [], rng.uniform(0.0, w)
        while not joints or (x - joints[0]) < w - 0.6 * course * 2:
            joints.append(x)
            x += rng.uniform(1.2, 2.4) * course
        joints = np.array(joints) % w
        mask = row == r
        d = wrap(xx[mask][:, None] - joints[None, :], w)
        edge_x[mask] = np.abs(d).min(axis=1)
        # A pixel belongs to the block whose left joint it is right of and nearest to.
        right = np.where(d >= 0, d, np.inf)
        block[mask] = r * 8 + right.argmin(axis=1)
    edge = np.minimum(edge_x, edge_y)
    mortar = 7.0
    chamfer = 22.0
    face = smoothstep(mortar, mortar + chamfer, edge)
    chisel = noise(rng, h, w, 5.0, 5.0) + 0.6 * noise(rng, h, w, 14.0, 14.0)
    hgt = 3.0 * face + 0.35 * chisel * face - 1.0 * (edge < mortar)
    # Each block its own shade of grey, a touch warmer or cooler; the mortar is dark and the edges worn pale.
    lum = 0.50 + 0.06 * tone[block] + 0.05 * noise(rng, h, w, 30.0, 30.0) + 0.04 * chisel
    lum += 0.05 * (1 - face) * (edge >= mortar)
    lum = np.where(edge < mortar, 0.26 + 0.03 * noise(rng, h, w, 4.0, 4.0), lum)
    warm = 0.5 + 0.5 * np.tanh(tone[block] * 0.8)
    rgb = lum[:, :, None] * (np.array([1.0, 1.0, 1.02]) + (warm[:, :, None] - 0.5) * np.array([0.06, 0.02, -0.06]))
    lichen = smoothstep(1.3, 2.2, noise(rng, h, w, 40.0, 40.0) + 0.5 * noise(rng, h, w, 6.0, 6.0)) * face
    rgb = rgb * (1 - 0.35 * lichen[:, :, None]) + lichen[:, :, None] * np.array([0.36, 0.40, 0.26]) * 0.35
    return np.clip(rgb, 0, 1), hgt


def normal_map(height, strength, tiles_down=False):
    """Tangent-space normals (y up, as Unity expects) from a height map that tiles across its width, and down it
    too with `tiles_down`."""
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5
    if tiles_down:
        up, down = np.roll(height, 1, axis=0), np.roll(height, -1, axis=0)
    else:
        up = np.vstack([height[:1], height[:-1]])
        down = np.vstack([height[1:], height[-1:]])
    gy = (up - down) * 0.5
    n = np.dstack([-gx * strength, -gy * strength, np.ones_like(height)])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return n


def to_image(rgb):
    return Image.fromarray(np.clip(np.round(rgb * 255), 0, 255).astype(np.uint8))


def encode_normal(n):
    return to_image(n * 0.5 + 0.5)


def tinted(rgb, hex_color, factor=1.0):
    c = np.array([int(hex_color[i:i + 2], 16) / 255.0 for i in (1, 3, 5)]) * factor
    return np.clip(rgb * c, 0, 1)


def make_all():
    os.makedirs(OUT, exist_ok=True)
    made = {}
    for name, p in WOODS.items():
        rng = np.random.default_rng(sum(map(ord, name)) * 7919)
        strips_lum, strips_hgt = [], []
        for kind in ("deck", "top", "hull", "hull"):  # top to bottom in the image
            lum, hgt = plank_strip(rng, p, kind)
            strips_lum.append(shrink(lum))
            strips_hgt.append(shrink(hgt))
        lum = np.vstack(strips_lum)
        rgb = np.clip(lum[:, :, None] * np.array(p["hue"]), 0, 1)
        normals = np.vstack([normal_map(hg, 0.9) for hg in strips_hgt])
        to_image(rgb).save(os.path.join(OUT, f"sb_planks_{name}.png"))
        encode_normal(normals).save(os.path.join(OUT, f"sb_planks_{name}_n.png"))
        t_lum, t_hgt = timber(rng, p)
        t_rgb = np.clip(shrink(t_lum)[:, :, None] * np.array(p["hue"]), 0, 1)
        t_n = normal_map(shrink(t_hgt), 0.9)
        to_image(t_rgb).save(os.path.join(OUT, f"sb_timber_{name}.png"))
        encode_normal(t_n).save(os.path.join(OUT, f"sb_timber_{name}_n.png"))
        made[name] = dict(planks=rgb, planks_n=normals, timber=t_rgb, timber_n=t_n)
    metals = {}
    for name, m in METALS.items():
        rng = np.random.default_rng(sum(map(ord, name)) * 104729)
        rgb, hgt, glow = metal(rng, m)
        rgb, n = shrink(rgb), normal_map(shrink(hgt), 1.2)
        to_image(np.clip(rgb, 0, 1)).save(os.path.join(OUT, f"sb_metal_{name}.png"))
        encode_normal(n).save(os.path.join(OUT, f"sb_metal_{name}_n.png"))
        g = shrink(glow) if glow is not None else None
        if g is not None:
            to_image(np.repeat(g[:, :, None], 3, axis=2)).save(os.path.join(OUT, f"sb_metal_{name}_e.png"))
        metals[name] = dict(rgb=np.clip(rgb, 0, 1), n=n, glow=g)
    lum, hgt = rope(np.random.default_rng(7))
    r_rgb = np.repeat(np.clip(shrink(lum), 0, 1)[:, :, None], 3, axis=2)
    r_n = normal_map(shrink(hgt), 1.0)
    to_image(r_rgb).save(os.path.join(OUT, "sb_rope.png"))
    encode_normal(r_n).save(os.path.join(OUT, "sb_rope_n.png"))
    s_rgb, s_hgt = stone(np.random.default_rng(31))
    s_rgb, s_n = shrink(s_rgb), normal_map(shrink(s_hgt), 1.0, tiles_down=True)
    to_image(s_rgb).save(os.path.join(OUT, "sb_stone.png"))
    encode_normal(s_n).save(os.path.join(OUT, "sb_stone_n.png"))
    return made, metals, (r_rgb, r_n)


LIGHT = np.array([-0.45, 0.55, 0.70])
LIGHT = LIGHT / np.linalg.norm(LIGHT)


def lit(rgb, n):
    shade = 0.42 + 0.68 * np.clip((n * LIGHT).sum(axis=2), 0, 1)
    return np.clip(rgb * shade[:, :, None], 0, 1)


def hull_swatch(planks, normals, hex_color, metres=(4.0, 2.4), plank_m=0.4, px_per_m=128):
    """A patch of hull as the game lays it out: planks stacked up the side, each strip shifted along at random,
    the top one being the gunwale plank."""
    w, h = int(metres[0] * px_per_m), int(metres[1] * px_per_m)
    count = int(round(metres[1] / plank_m))
    ph = h / count
    out = np.zeros((h, w, 3))
    rng = np.random.default_rng(3)
    lit_planks = lit(tinted(planks, hex_color), normals)
    for row in range(h):
        k = int((h - 1 - row) // ph)  # plank index from the bottom
        t = ((h - 1 - row) - k * ph) / ph
        strip = 1 if k == count - 1 else 3 - (k % 2)  # image strips from the top: deck, top, hull, hull
        offset = (k * 0.37) % 1.0
        ty = int(strip * STRIP + (1 - t) * (STRIP - 1))
        tx = ((np.arange(w) / (2.0 * px_per_m) + offset) % 1.0 * PLANK_PX[0]).astype(int)
        out[row] = lit_planks[ty, tx]
    return out


def tile(rgb, n, hex_color, factor, size):
    t = lit(tinted(rgb, hex_color, factor), n)
    reps = (int(math.ceil(size[1] / t.shape[0])), int(math.ceil(size[0] / t.shape[1])), 1)
    return np.tile(t, reps)[: size[1], : size[0]]


def nearest(img, factor):
    return np.repeat(np.repeat(img, factor, axis=0), factor, axis=1)


def sheet(made, metals, rope_maps, ref_dir):
    font = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 22)
    small = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 16)
    row_h, pad = 350, 16
    refs = []
    if ref_dir:
        for name, label, box in [
            ("boat_d_256", "Karve", (0, 0, 256, 128)),
            ("ship_diffuse_512", "Longship", (0, 330, 512, 470)),
            ("ashlandsship_d_1024", "Drakkar", (0, 600, 700, 900)),
            ("Planks5c_low_128", "Wall planks", None),
            ("IronGrill_d_128", "Iron grate", None),
        ]:
            path = os.path.join(ref_dir, name + ".png")
            if os.path.exists(path):
                im = Image.open(path).convert("RGB")
                if box:
                    im = im.crop(box)
                refs.append((label, im))
    width = 1900
    height = 80 + (row_h + pad) * len(TIERS) + (300 if refs else 0) + 60
    img = Image.new("RGB", (width, height), (26, 27, 30))
    d = ImageDraw.Draw(img)
    d.text((pad, 14), "Shipbuilder textures: each tier's wood and metal, tinted with its colour and lit as a test light would", font=font, fill=(235, 235, 235))
    d.text((pad, 44), "Hull: 4 m x 2.4 m of planking at 1 texture pixel to 1 screen pixel.  Deck, timber, metal and the raw texture are beside it (metal and raw texture enlarged).", font=small, fill=(170, 170, 170))
    y = 80
    if refs:
        d.text((pad, y), "The game's own, for comparison", font=font, fill=(235, 235, 235))
        x = pad
        for label, im in refs:
            scale = 200 / im.height
            im = im.resize((max(1, int(im.width * scale)), 200), Image.NEAREST if im.height < 200 else Image.LANCZOS)
            if x + im.width > width - pad:
                break
            img.paste(im, (x, y + 34))
            d.text((x, y + 34 + 202), label, font=small, fill=(170, 170, 170))
            x += im.width + pad
        y += 300
    for label, wood, metal_name, wood_hex, metal_hex in TIERS:
        m = made[wood]
        d.text((pad, y), f"{label}: {wood}, {metal_name}", font=font, fill=(235, 235, 235))
        hy = y + 34
        hull = hull_swatch(m["planks"], m["planks_n"], wood_hex)
        img.paste(to_image(hull), (pad, hy))
        x = pad + hull.shape[1] + pad
        deck = np.zeros((128, 256, 3))
        deck_lit = lit(tinted(m["planks"], wood_hex), m["planks_n"])[0:STRIP]
        for k in range(4):
            r0 = k * 32
            strip = np.array(Image.fromarray((deck_lit * 255).astype(np.uint8)).resize((256, 32)), dtype=float) / 255
            deck[r0:r0 + 32] = np.roll(strip, k * 61, axis=1)
        img.paste(to_image(deck), (x, hy))
        d.text((x, hy + 130), "deck", font=small, fill=(170, 170, 170))
        timber_img = tile(m["timber"], m["timber_n"], wood_hex, DARK, (256, 128))
        img.paste(to_image(timber_img), (x, hy + 160))
        d.text((x, hy + 290), "frames, keel, stems", font=small, fill=(170, 170, 170))
        x += 256 + pad
        mt = metals.get(metal_name)
        if mt is not None:
            mimg = lit(tinted(mt["rgb"], metal_hex), mt["n"])
            if mt["glow"] is not None:
                c = np.array([int(metal_hex[i:i + 2], 16) / 255.0 for i in (1, 3, 5)])
                mimg = np.clip(mimg + mt["glow"][:, :, None] * c * 1.6, 0, 1)
            img.paste(to_image(nearest(mimg, 2)), (x, hy))
            d.text((x, hy + 130), "metal", font=small, fill=(170, 170, 170))
        else:
            r_rgb, r_n = rope_maps
            rimg = lit(np.clip(r_rgb * np.array(ROPE_COLOR), 0, 1), r_n)
            img.paste(to_image(nearest(rimg, 2)), (x, hy))
            d.text((x, hy + 70), "rope", font=small, fill=(170, 170, 170))
        x += 128 + pad
        raw = to_image(m["planks"]).resize((256, 256), Image.NEAREST)
        img.paste(raw, (x, hy))
        d.text((x, hy + 258), "planks texture, untinted", font=small, fill=(170, 170, 170))
        x += 256 + pad
        traw = to_image(m["timber"]).resize((128, 128), Image.NEAREST)
        img.paste(traw, (x, hy))
        y += row_h + pad
    d.text((pad, height - 40), "Light comes from the upper left. In the game the textures are filtered smoothly, not shown as blocks.", font=small, fill=(140, 140, 140))
    os.makedirs(os.path.dirname(SHEET), exist_ok=True)
    img.save(SHEET)


if __name__ == "__main__":
    ref = sys.argv[1] if len(sys.argv) > 1 else None
    made, metals, rope_maps = make_all()
    sheet(made, metals, rope_maps, ref)
    print("textures in", OUT)
    print("sheet at", os.path.abspath(SHEET))
