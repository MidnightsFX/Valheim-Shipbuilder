using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Tiers;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Parts {

    // The ship sb-test-build lays down and the tests check: the longest keel the tier allows that still fits the
    // slipway, upper strakes its whole length, a rib about every two metres, as many masts as its length takes,
    // one of every other fitting, and a barrel on each side of the deck.
    internal static class ReferenceShip {
        internal static List<(PartDef def, float x, float z)> Plan(int level, float slipwayLength) {
            string tier = TierRegistry.Keys[level];
            TierShape s = TierShape.Current(level);
            float l = s.SegmentLength;
            int n = Mathf.FloorToInt((s.MaxLength - s.BowLength - s.SternLength) / l + 0.001f);
            n = Mathf.Max(1, Mathf.Min(n, Mathf.FloorToInt(slipwayLength / l + 0.001f)));
            float min = -n * l * 0.5f;
            float max = -min;

            List<(PartDef def, float x, float z)> plan = new List<(PartDef, float, float)>();
            void Add(string prefab, float z, float x = 0f) => plan.Add((PartCatalog.Get(prefab), x, z));
            for (int i = 0; i < n; i++) {
                float z = min + l * (i + 0.5f);
                Add($"SB_Keel_{tier}", z);
                Add($"SB_Hull_{tier}", z);
                Add($"SB_Strake_{tier}", z);
                Add($"SB_Deck_{tier}", z);
                Add($"SB_Rail_{tier}", z);
            }
            int step = Mathf.Max(1, Mathf.CeilToInt(2f / l - 0.001f));
            Add($"SB_Rib_{tier}_Medium", min);
            for (int j = step; j < n; j += step) {
                Add($"SB_Rib_{tier}_Wide", min + j * l);
            }
            Add($"SB_Rib_{tier}_Medium", max);
            Add($"SB_Bow_{tier}", max);
            Add($"SB_Stern_{tier}", min);
            float keel = n * l;
            float[] shares;
            switch (Masts.Allowed(keel + s.BowLength + s.SternLength)) {
                case 1: shares = new[] { 0.1f }; break;
                case 2: shares = new[] { -0.08f, 0.3f }; break;
                default: shares = new[] { -0.3f, 0.02f, 0.33f }; break;
            }
            foreach (float share in shares) {
                float z = Mathf.Round(keel * share / 0.25f) * 0.25f;
                Add($"SB_Mast_{tier}", z);
                Add($"SB_Sail_{tier}", z);
            }
            float mast = Mathf.Round(keel * shares[0] / 0.25f) * 0.25f;
            Add($"SB_Helm_{tier}", min + 0.5f);

            // Halfway between the helm and the aftmost mast, as far out as the deck allows.
            ShipModel hull = new ShipModel(plan.Select(p => new PartRecord { Def = p.def, Shape = p.def.Shape, X = p.x, Z = p.z }));
            float barrelZ = Mathf.Round((min + 0.5f + mast) * 0.5f / 0.25f) * 0.25f;
            float r = PartBuilder.BarrelRadius(level);
            float x = Mathf.Floor((hull.FloorHalfWidth(barrelZ) - r - 0.05f) / 0.25f) * 0.25f;
            if (x >= r) {
                Add($"SB_Barrel_{tier}", barrelZ, x);
                Add($"SB_Barrel_{tier}", barrelZ, -x);
            } else {
                Add($"SB_Barrel_{tier}", barrelZ);
            }
            return plan;
        }
    }
}
