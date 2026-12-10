"""Turns a carving's painted colour into carved detail in its tier's wood.

Usage: python match_wood.py <painted _BaseColor.png> <sb_timber_<wood>.png> <out _BaseColor.png> [--keep 0.35]

The game tints a carving with its ship's wood colour, as it does the hull and the stem the carving grows out of, so
the colour map has to be what the timber texture is under that tint: near grey, and as bright. The paint's own
wood, its median colour, becomes the timber's colour; lighter and darker carving keeps its shading; and parts
painted another colour than the wood (bronze bands, horns, eyes, inlay) keep `keep` of how far they differ from it.

Run it on the painted map as AssetForge published it (GameDev Resources/Custom/<Name>/Textures), never on the
bundle's copy, which it replaces; glow_mask.py also reads the painted map.

The tier woods: Meadows wood, Black Forest finewood, Swamp elderbark, Mountain roundlog, Plains finewood,
Mistlands yggdrasil, Ashlands blackwood, Deep North frostwood.
"""
import argparse

import numpy as np
from PIL import Image

LUMA = np.array([0.2126, 0.7152, 0.0722])


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("painted")
    parser.add_argument("timber")
    parser.add_argument("out")
    parser.add_argument("--keep", type=float, default=0.35)
    args = parser.parse_args()

    rgb = np.asarray(Image.open(args.painted).convert("RGB")).astype(np.float64) / 255.0
    timber = np.asarray(Image.open(args.timber).convert("RGB")).astype(np.float64).reshape(-1, 3).mean(axis=0) / 255.0

    wood = np.maximum(np.median(rgb.reshape(-1, 3), axis=0), 1e-3)
    relative = rgb / wood
    light = np.maximum(relative @ LUMA, 1e-4)
    hue = relative / light[..., None]
    out = timber * light[..., None] * (1.0 + (hue - 1.0) * args.keep)

    Image.fromarray((np.clip(out, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)).save(args.out)
    print(f"{args.out}: wood {np.round(wood, 2)} -> {np.round(timber, 2)}")


if __name__ == "__main__":
    main()
