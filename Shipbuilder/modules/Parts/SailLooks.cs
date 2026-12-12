using System.Collections.Generic;
using UnityEngine;

namespace Shipbuilder.modules.Parts {

    // A sail's look: a pattern laid out in the sail's own mesh, so its edges stay sharp on a sail of any size, in a
    // pair of colours from the game's banners. Look 0 is the plain sail in its tier's own colour.
    internal static class SailLooks {
        private enum Pattern { Plain, Stripes, Checks, Centre, Border }

        private static readonly string[] PatternNames = { "$sb_sail_plain", "$sb_sail_stripes", "$sb_sail_checks", "$sb_sail_centre", "$sb_sail_border" };
        private const int Patterns = 5;
        private const int ColourBits = 16;
        private const int Stripes = 7;
        private const int CheckRows = 5;

        // Tints for the sail textures, which are a little darker than white, so these come out as the banners'
        // own colours.
        private static readonly Color White = new Color(1f, 0.98f, 0.94f);
        private static readonly Color Red = new Color(0.82f, 0.19f, 0.13f);
        private static readonly Color Blue = new Color(0.16f, 0.42f, 0.80f);
        private static readonly Color Gold = new Color(0.91f, 0.69f, 0.19f);
        private static readonly Color Black = new Color(0.29f, 0.28f, 0.27f);
        private static readonly Color Green = new Color(0.25f, 0.60f, 0.17f);
        private static readonly Color Orange = new Color(1f, 0.55f, 0.10f);
        private static readonly Color Purple = new Color(0.64f, 0.30f, 0.88f);
        private static readonly Color Yellow = new Color(1f, 0.84f, 0.25f);

        // The field, then the pattern on it; a null field is the tier's own sail colour.
        private static readonly (Color? field, string fieldName, Color pattern, string patternName)[] Colourways = {
            (null, "$sb_colour_natural", White, "$sb_colour_white"),
            (White, "$sb_colour_white", Red, "$sb_colour_red"),
            (Red, "$sb_colour_red", White, "$sb_colour_white"),
            (Blue, "$sb_colour_blue", Gold, "$sb_colour_gold"),
            (Black, "$sb_colour_black", White, "$sb_colour_white"),
            (Green, "$sb_colour_green", Gold, "$sb_colour_gold"),
            (Orange, "$sb_colour_orange", Black, "$sb_colour_black"),
            (Purple, "$sb_colour_purple", White, "$sb_colour_white"),
            (Yellow, "$sb_colour_yellow", Black, "$sb_colour_black"),
        };

        private static (Pattern pattern, int colours) Resolve(int look) {
            int p = (look - 1) / ColourBits;
            int c = (look - 1) % ColourBits;
            return look <= 0 || p >= Patterns || c >= Colourways.Length ? (Pattern.Plain, 0) : ((Pattern)p, c);
        }

        private static int Encode(Pattern pattern, int colours) => pattern == Pattern.Plain && colours == 0 ? 0 : 1 + (int)pattern * ColourBits + colours;

        // The look after `look`: its next pattern in the same colours, or with `colour` its next colours.
        internal static int Next(int look, bool colour) {
            (Pattern pattern, int colours) = Resolve(look);
            return colour ? Encode(pattern, (colours + 1) % Colourways.Length) : Encode((Pattern)(((int)pattern + 1) % Patterns), colours);
        }

        internal static string Describe(int look) {
            (Pattern pattern, int colours) = Resolve(look);
            var c = Colourways[colours];
            return pattern == Pattern.Plain ? $"{PatternNames[0]}, {c.fieldName}" : $"{PatternNames[(int)pattern]}, {c.fieldName} $sb_colour_and {c.patternName}";
        }

        internal static (int pattern, int colours) Chosen(int look) {
            (Pattern pattern, int colours) = Resolve(look);
            return ((int)pattern, colours);
        }

        internal static (Color field, Color pattern) Colours(int look, Color own) {
            var c = Colourways[Resolve(look).colours];
            return (c.field ?? own, c.pattern);
        }

        // Where the pattern's edges cross the sail, as fractions across it (u) and down it from the yard (w).
        internal static (List<float> us, List<float> ws) Lines(int look, float width, float height) {
            List<float> us = new List<float>();
            List<float> ws = new List<float>();
            switch (Resolve(look).pattern) {
                case Pattern.Stripes:
                    for (int i = 1; i < Stripes; i++) {
                        us.Add(i / (float)Stripes);
                    }
                    break;
                case Pattern.Checks:
                    int columns = CheckColumns(width, height);
                    for (int i = 1; i < columns; i++) {
                        us.Add(i / (float)columns);
                    }
                    for (int j = 1; j < CheckRows; j++) {
                        ws.Add(j / (float)CheckRows);
                    }
                    break;
                case Pattern.Centre:
                    us.Add(0.37f);
                    us.Add(0.63f);
                    break;
                case Pattern.Border:
                    float band = BorderBand(width, height);
                    us.Add(band / width);
                    us.Add(1f - band / width);
                    ws.Add(band / height);
                    ws.Add(1f - band / height);
                    break;
            }
            return (us, ws);
        }

        // Whether the point u across and w down the sail is in the pattern's colour rather than the field's.
        internal static bool InPattern(int look, float u, float w, float width, float height) {
            switch (Resolve(look).pattern) {
                case Pattern.Stripes:
                    return Mathf.FloorToInt(u * Stripes) % 2 == 1;
                case Pattern.Checks:
                    return (Mathf.FloorToInt(u * CheckColumns(width, height)) + Mathf.FloorToInt(w * CheckRows)) % 2 == 1;
                case Pattern.Centre:
                    return u > 0.37f && u < 0.63f;
                case Pattern.Border:
                    float band = BorderBand(width, height);
                    return u * width < band || (1f - u) * width < band || w * height < band || (1f - w) * height < band;
                default:
                    return false;
            }
        }

        // Square checks, five down the sail.
        private static int CheckColumns(float width, float height) => Mathf.Max(2, Mathf.RoundToInt(width / (height / CheckRows)));

        private static float BorderBand(float width, float height) => 0.09f * Mathf.Min(width, height);
    }
}
