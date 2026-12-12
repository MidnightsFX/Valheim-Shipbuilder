using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Tiers;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Parts {

    // The ship sb-test-build lays down and the tests check: the longest keel the tier allows that still fits the
    // slipway, upper strakes its whole length, a rib about every two metres, as many masts as its length takes,
    // one of every other fitting, a barrel on each side of the deck aft and a crate forward of the masts, and a
    // lantern on every mast, at the bow and by the helm, with a lantern to port and a mist light to starboard, and
    // a row of shields along each side.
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
            List<float> masts = shares.Select(share => Mathf.Round(keel * share / 0.25f) * 0.25f).ToList();
            foreach (float z in masts) {
                Add($"SB_Mast_{tier}", z);
                Add($"SB_Sail_{tier}", z);
            }
            float mast = Mathf.Round(keel * shares[0] / 0.25f) * 0.25f;
            float foremast = Mathf.Round(keel * shares[shares.Length - 1] / 0.25f) * 0.25f;
            Add($"SB_Helm_{tier}", min + 0.5f);

            // Halfway between the helm and the aftmost mast, as far out as the deck allows.
            ShipModel hull = new ShipModel(plan.Select(p => new PartRecord { Def = p.def, Shape = p.def.Shape, X = p.x, Z = p.z }));
            float barrelZ = Mathf.Round((min + 0.5f + mast) * 0.5f / 0.25f) * 0.25f;
            float r = Stowage.BarrelRadius(level);
            float x = Mathf.Floor((hull.FloorHalfWidth(barrelZ) - r - 0.05f) / 0.25f) * 0.25f;
            if (x >= r) {
                Add($"SB_Barrel_{tier}", barrelZ, x);
                Add($"SB_Barrel_{tier}", barrelZ, -x);
            } else {
                Add($"SB_Barrel_{tier}", barrelZ);
            }

            // Halfway between the foremost mast and the end of the deck, against the port side.
            PartDef crate = PartCatalog.Get($"SB_Crate_{tier}");
            float crateZ = Mathf.Round((foremast + max) * 0.5f / 0.25f) * 0.25f;
            float room = Stowage.HalfWidth(hull, crate, crateZ) - Stowage.CrateHalf(level) - 0.05f;
            Add(crate.PrefabName, crateZ, -Mathf.Max(0f, Mathf.Floor(room / 0.25f) * 0.25f));

            foreach (float z in masts.Append(max).Append(min + 0.5f)) {
                Add($"SB_Lantern_{tier}", z);
            }
            // On the sides between the helm and the aftmost mast, wherever the shrouds and braces leave room.
            foreach ((string piece, float side) in new[] { ($"SB_Lantern_{tier}", -1f), ($"SB_MistLight_{tier}", 1f) }) {
                ShipModel rigged = new ShipModel(plan.Select(p => new PartRecord { Def = p.def, Shape = p.def.Shape, X = p.x, Z = p.z }));
                float z = Mathf.Round((min + 0.5f + mast) * 0.5f / 0.25f) * 0.25f;
                Vector2[] outline = rigged.Outline(z);
                Vector2 top = outline[outline.Length - 1];
                Mount? spot = Lights.Snap(rigged, new Vector3(side * top.x, top.y, z), out _);
                if (spot != null) {
                    Add(piece, spot.Value.Anchor.y, spot.Value.Anchor.x);
                }
            }
            // As many ladders on each side as the ship's length takes, spread along the keel where the rigging and
            // lights leave room.
            foreach (float side in new[] { -1f, 1f }) {
                ShipModel rigged = new ShipModel(plan.Select(p => new PartRecord { Def = p.def, Shape = p.def.Shape, X = p.x, Z = p.z }));
                int count = Ladders.PerSide(rigged);
                for (int i = 0; i < count; i++) {
                    rigged = new ShipModel(plan.Select(p => new PartRecord { Def = p.def, Shape = p.def.Shape, X = p.x, Z = p.z }));
                    float z = Mathf.Round(Mathf.Lerp(min, max, (i + 0.5f) / count) / 0.25f) * 0.25f;
                    Vector2 top = PartBuilder.SideTop(rigged, z).top;
                    Vector2? ladder = Ladders.Snap(rigged, new Vector3(side * top.x, top.y, z), out _);
                    if (ladder != null) {
                        Add($"SB_Ladder_{tier}", ladder.Value.y, ladder.Value.x);
                    }
                }
            }
            // As many turrets as the ship's length takes, taking turns between the sides and spread along the keel.
            PartDef turret = PartCatalog.Get($"SB_Turret_{tier}");
            ShipModel armed = new ShipModel(plan.Select(p => new PartRecord { Def = p.def, Shape = p.def.Shape, X = p.x, Z = p.z }));
            int guns = turret == null ? 0 : Turrets.Allowed(armed.BowTip - armed.SternTip);
            for (int i = 0; i < guns; i++) {
                float side = i % 2 == 0 ? 1f : -1f;
                int onSide = (guns + (side > 0f ? 1 : 0)) / 2;
                armed = new ShipModel(plan.Select(p => new PartRecord { Def = p.def, Shape = p.def.Shape, X = p.x, Z = p.z }));
                float z = Mathf.Round(Mathf.Lerp(min, max, (i / 2 + 0.5f) / onSide) / 0.25f) * 0.25f;
                Vector2 top = PartBuilder.SideTop(armed, z).top;
                Vector2? at = Turrets.Snap(armed, turret, new Vector3(side * (top.x + 0.4f), top.y + 0.6f, z), out _);
                if (at != null) {
                    Add(turret.PrefabName, at.Value.y, at.Value.x);
                }
            }
            PartDef shields = PartCatalog.Get($"SB_Shields_{tier}");
            foreach (float side in new[] { -1f, 1f }) {
                ShipModel rigged = new ShipModel(plan.Select(p => new PartRecord { Def = p.def, Shape = p.def.Shape, X = p.x, Z = p.z }));
                Vector2 top = PartBuilder.SideTop(rigged, crateZ).top;
                Vector2? row = Shields.Snap(rigged, shields, new Vector3(side * top.x, top.y, crateZ), out _);
                if (row != null) {
                    Add(shields.PrefabName, row.Value.y, row.Value.x);
                }
            }
            return plan;
        }
    }
}
