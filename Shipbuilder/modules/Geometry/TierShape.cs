using Shipbuilder.modules.Tiers;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // The numbers a tier's pieces are shaped and rated by. A blueprint stores one per tier it uses, so a
    // launched ship keeps its shape and stats when the server's ShipTiers.yaml changes later.
    internal sealed class TierShape {
        public int Level;
        public float SegmentLength;
        public float MaxLength;
        public float MaxBeam;
        public float HealthFactor;
        public float SailPower;
        public bool AshlandsReady;
        public float Depth;
        public float Deadrise;
        public float Bilge;
        public float Flare;
        public float SheerRise;
        public float StrakeHeight;
        public Color Wood;
        public Color Sail;
        public Color Metal;

        private static TierShape[] current;

        static TierShape() {
            TierRegistry.Changed += () => current = null;
        }

        internal static TierShape Current(int level) {
            if (current == null) {
                current = new TierShape[TierRegistry.All.Count];
                for (int i = 0; i < current.Length; i++) {
                    current[i] = From(TierRegistry.Get(i));
                }
            }
            return current[Mathf.Clamp(level, 0, current.Length - 1)];
        }

        private static TierShape From(ShipTier tier) {
            HullProfile p = tier.Profile;
            return new TierShape {
                Level = tier.Level,
                SegmentLength = tier.SegmentLength,
                MaxLength = tier.MaxLength,
                MaxBeam = tier.MaxBeam,
                HealthFactor = tier.HealthFactor,
                SailPower = tier.SailPower,
                AshlandsReady = tier.AshlandsReady,
                Depth = p.Depth,
                Deadrise = p.Deadrise,
                Bilge = p.Bilge,
                Flare = p.Flare,
                SheerRise = p.SheerRise,
                StrakeHeight = p.StrakeHeight,
                Wood = TierRegistry.ParseColor(tier.WoodColor, new Color(0.69f, 0.53f, 0.31f)),
                Sail = TierRegistry.ParseColor(tier.SailColor, new Color(0.9f, 0.86f, 0.76f)),
                Metal = TierRegistry.ParseColor(tier.MetalColor, new Color(0.42f, 0.43f, 0.44f)),
            };
        }

        // Ends, bow and stern overhang the keel by a length that grows with how wide the tier may build.
        public float BowLength => Mathf.Max(1f, MaxBeam * 0.45f);
        public float SternLength => BowLength * 0.75f;
        public float KeelSize => 0.16f + 0.02f * Level;
        // The most keel pieces of the tier a ship of its own bow and stern can launch with.
        public int MaxKeels => Mathf.Max(1, Mathf.FloorToInt((MaxLength - BowLength - SternLength) / SegmentLength + 0.001f));
        // The tallest mast of the tier: as tall as the main mast of its longest ship.
        public float MastHeight => Masts.HeightFor(MaxLength);

        internal void Write(ZPackage pkg) {
            pkg.Write((byte)Level);
            pkg.Write(SegmentLength);
            pkg.Write(MaxLength);
            pkg.Write(MaxBeam);
            pkg.Write(HealthFactor);
            pkg.Write(SailPower);
            pkg.Write(AshlandsReady);
            pkg.Write(Depth);
            pkg.Write(Deadrise);
            pkg.Write(Bilge);
            pkg.Write(Flare);
            pkg.Write(SheerRise);
            WriteColor(pkg, Wood);
            WriteColor(pkg, Sail);
            pkg.Write(StrakeHeight);
            WriteColor(pkg, Metal);
        }

        internal static TierShape Read(ZPackage pkg, int version) {
            TierShape shape = new TierShape {
                Level = pkg.ReadByte(),
                SegmentLength = pkg.ReadSingle(),
                MaxLength = pkg.ReadSingle(),
                MaxBeam = pkg.ReadSingle(),
                HealthFactor = pkg.ReadSingle(),
                SailPower = pkg.ReadSingle(),
                AshlandsReady = pkg.ReadBool(),
                Depth = pkg.ReadSingle(),
                Deadrise = pkg.ReadSingle(),
                Bilge = pkg.ReadSingle(),
                Flare = pkg.ReadSingle(),
                SheerRise = pkg.ReadSingle(),
                Wood = ReadColor(pkg),
                Sail = ReadColor(pkg),
            };
            // Blueprints before version 3 come from before upper strakes, so the height is never used.
            shape.StrakeHeight = version >= 3 ? pkg.ReadSingle() : Current(shape.Level).StrakeHeight;
            shape.Metal = version >= 4 ? ReadColor(pkg) : Current(shape.Level).Metal;
            return shape;
        }

        private static void WriteColor(ZPackage pkg, Color c) {
            Color32 c32 = c;
            pkg.Write(c32.r);
            pkg.Write(c32.g);
            pkg.Write(c32.b);
        }

        private static Color ReadColor(ZPackage pkg) {
            return new Color32(pkg.ReadByte(), pkg.ReadByte(), pkg.ReadByte(), 255);
        }
    }
}
