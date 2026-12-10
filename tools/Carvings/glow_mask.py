"""Draws a carving's glow map from its painted colour.

Usage: python glow_mask.py <Name_BaseColor.png> --hue <degrees> [--width 25] [--saturation 0.35] [--value 0.25] [--out <Name_Emission.png>]

AssetForge paints no glow, so the parts that should glow are found by colour: pixels within `width` degrees of
`hue`, at least `saturation` saturated and `value` bright. They keep their own colour, brightened to full; the rest
is black. The map is written to `out`, by default beside the colour as <Name>_Emission.png, which Carvings.cs picks up.

Read the paint as AssetForge published it (GameDev Resources/Custom/<Name>/Textures) and write into the carving's
bundle folder: the bundle's own colour map is match_wood.py's grey detail, with too little colour left to pick from.

The carvings that glow:
- Mistlands stern: the eitr inlay, blue on golden wood: --hue 200 --saturation 0.3
- Mistlands prow, painted darker, so its inlay is paler: --hue 195 --width 30 --saturation 0.15 --value 0.12
"""
import argparse

import numpy as np
from PIL import Image


def smoothstep(edge0, edge1, x):
    t = np.clip((x - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("colour")
    parser.add_argument("--hue", type=float, required=True)
    parser.add_argument("--width", type=float, default=25.0)
    parser.add_argument("--saturation", type=float, default=0.35)
    parser.add_argument("--value", type=float, default=0.25)
    parser.add_argument("--out")
    args = parser.parse_args()

    rgb = np.asarray(Image.open(args.colour).convert("RGB")).astype(np.float64) / 255.0
    high = rgb.max(axis=2)
    low = rgb.min(axis=2)
    chroma = high - low
    saturation = chroma / np.maximum(high, 1e-6)

    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    safe = np.maximum(chroma, 1e-6)
    hue = np.where(high == r, ((g - b) / safe) % 6.0, np.where(high == g, (b - r) / safe + 2.0, (r - g) / safe + 4.0)) * 60.0
    off = np.abs((hue - args.hue + 180.0) % 360.0 - 180.0)

    weight = (smoothstep(args.width, args.width * 0.6, off)
              * smoothstep(args.saturation * 0.8, args.saturation, saturation)
              * smoothstep(args.value * 0.8, args.value, high))
    glow = rgb / np.maximum(high, 1e-6)[..., None] * weight[..., None]

    out = args.out or args.colour.replace("_BaseColor.png", "_Emission.png")
    if out == args.colour:
        parser.error("the colour map's name must end in _BaseColor.png")
    Image.fromarray((glow * 255.0 + 0.5).astype(np.uint8)).save(out)
    print(f"{out}: {np.mean(weight > 0.5):.1%} of the map glows")


if __name__ == "__main__":
    main()
