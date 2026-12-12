using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // What a build adds up to: its size against what its keel allows, its health, weight, how deep it floats
    // and how much sail it carries, plus every reason it cannot be launched yet.
    internal sealed class ShipStats {
        // Weight a cubic metre of hull under water carries, which sets how much a hull can carry before it sinks.
        private const float Density = 500f;
        private const float SampleStep = 0.25f;

        public float Length;
        public float Beam;
        public float LimitLength;
        public float LimitBeam;
        public int Parts;
        public int PartLimit;
        public float MaxHealth;
        public float Health;
        public float Weight;
        public float Capacity;
        public float Draft;
        public float Depth;
        public float SailArea;
        public float SailPower;
        public int MastCount;
        public int MastsAllowed;
        public int TurretCount;
        public int TurretsAllowed;
        public int OarPairs;
        // How many times as fast as without them the ship goes with its oars out.
        public float RowingSpeed = 1f;
        public bool AshlandsReady;
        public int StorageSlots;
        public int Barrels;
        public int Crates;
        public int MaxBarrels;
        public int MaxCrates;
        public int HoldRows;
        public readonly List<string> Problems = new List<string>();

        public bool CanLaunch => Problems.Count == 0;
        public int HoldSlots => HoldRows * HoldWidth;

        internal const int HoldWidth = 8;

        // Rows of the hold for barrels and crates with this many slots between them, no more than `cap` slots allow.
        internal static int Rows(int slots, int cap) {
            if (slots <= 0) {
                return 0;
            }
            return Mathf.Clamp(Mathf.CeilToInt(slots / (float)HoldWidth), 1, Mathf.Max(1, cap / HoldWidth));
        }

        internal static ShipStats Compute(ShipModel m, int partLimit) {
            ShipStats s = new ShipStats { Parts = m.Parts.Count, PartLimit = partLimit };
            TierShape limit = m.LimitShape;
            s.LimitLength = limit.MaxLength;
            s.LimitBeam = limit.MaxBeam;

            if (m.HasKeel == false) {
                s.Problems.Add("$sb_problem_nokeel");
                return s;
            }
            if (m.KeelContinuous == false) {
                s.Problems.Add("$sb_problem_keelgap");
            }
            if (m.Count(PartRole.Bow) != 1 || m.Count(PartRole.Stern) != 1) {
                s.Problems.Add("$sb_problem_ends");
            }
            if (m.Ribs.Count == 0) {
                s.Problems.Add("$sb_problem_noribs");
            }
            if (m.Covered(PartRole.Hull, m.KeelMin, m.KeelMax) == false) {
                s.Problems.Add("$sb_problem_hullgap");
            }
            if (m.Strakes.Count > 0 && m.Covered(PartRole.Strake, m.KeelMin, m.KeelMax) == false) {
                s.Problems.Add("$sb_problem_strakegap");
            }
            if (m.Count(PartRole.Helm) != 1) {
                s.Problems.Add("$sb_problem_helm");
            }

            s.Length = m.BowTip - m.SternTip;
            // Measured at the hull's depth rather than at the gunwale, which the sheer raises towards the ends, so
            // that the widest rib a tier has fits its own limit wherever it stands.
            s.Beam = m.Ribs.Count == 0 ? 0f : m.Ribs.Max(r => r.HalfBeam) * 2f;
            if (s.Length > s.LimitLength + 0.01f) {
                s.Problems.Add($"$sb_problem_toolong ({s.Length:0.#} / {s.LimitLength:0.#} m)");
            }
            if (s.Beam > s.LimitBeam + 0.01f) {
                s.Problems.Add($"$sb_problem_toowide ({s.Beam:0.#} / {s.LimitBeam:0.#} m)");
            }
            s.MastCount = m.Count(PartRole.Mast);
            s.MastsAllowed = Catapults.MastsLeft(m);
            if (s.MastCount > s.MastsAllowed) {
                s.Problems.Add($"$sb_problem_masts ({s.MastCount} / {s.MastsAllowed})");
            }
            if (Masts.Crowded(m)) {
                s.Problems.Add("$sb_problem_mastclose");
            }
            if (m.Count(PartRole.Catapult) > 1 || m.Of(PartRole.Catapult).Any(c => Catapults.Fits(m, c) == false)) {
                s.Problems.Add("$sb_problem_catapult");
            }
            s.TurretCount = m.Count(PartRole.Turret);
            s.TurretsAllowed = Turrets.Allowed(s.Length);
            if (s.TurretCount > s.TurretsAllowed) {
                s.Problems.Add($"$sb_problem_turrets ({s.TurretCount} / {s.TurretsAllowed})");
            }
            s.OarPairs = m.Count(PartRole.Oars);
            s.RowingSpeed = Mathf.Lerp(1f, ValConfig.OarSpeed.Value, Oars.Crew(m));
            if (s.Parts > partLimit) {
                s.Problems.Add($"$sb_problem_toomany ({s.Parts} / {partLimit})");
            }
            List<PartRecord> stored = m.Parts.Where(p => p.Def.Stores).ToList();
            if (m.Parts.Any(p => p.Def.OnDeck && Stowage.Covered(m, p.Def, p.Z) == false)) {
                s.Problems.Add("$sb_problem_barreldeck");
            }
            s.Barrels = m.Count(PartRole.Barrel);
            s.Crates = m.Count(PartRole.Crate);
            s.MaxBarrels = Stowage.Limit(m, PartRole.Barrel);
            s.MaxCrates = Stowage.Limit(m, PartRole.Crate);
            if (s.Barrels > s.MaxBarrels) {
                s.Problems.Add($"$sb_problem_barrels ({s.Barrels} / {s.MaxBarrels})");
            }
            if (s.Crates > s.MaxCrates) {
                s.Problems.Add($"$sb_problem_crates ({s.Crates} / {s.MaxCrates})");
            }
            s.StorageSlots = stored.Sum(p => p.Def.StorageWidth * p.Def.StorageHeight);
            if (m.Parts.Any(p => (p.Def.IsLight && Lights.MountOf(m, p) == null) || (p.Def.Role == PartRole.Shields && Shields.SideOf(m, p) == 0f)
                || (p.Def.Role == PartRole.Ladder && Ladders.SpotOf(m, p) == null) || (p.Def.Role == PartRole.Turret && Turrets.SpotOf(m, p) == null)
                || (p.Def.Role == PartRole.Oars && Oars.Of(m, p).Count == 0) || (p.Def.Role == PartRole.Ramp && Ramps.SpotOf(m, p) == null))) {
                s.Problems.Add("$sb_problem_nomount");
            }
            int ladders = Mathf.Max(Ladders.On(m, 1f).Count, Ladders.On(m, -1f).Count);
            if (ladders > Ladders.PerSide(m)) {
                s.Problems.Add($"$sb_problem_ladders ({ladders} / {Ladders.PerSide(m)})");
            }
            s.HoldRows = Rows(s.StorageSlots, ValConfig.MaxHoldSlots.Value);

            foreach (PartRecord p in m.Parts) {
                float health = ShipHealth(p);
                s.MaxHealth += health;
                s.Health += health * Mathf.Clamp01(p.HealthFraction);
                s.Weight += PartWeight(m, p) * (CeramicHull.On(p) ? CeramicHull.WeightFactor : 1f);
            }
            foreach (PartRecord sail in m.Of(PartRole.Sail)) {
                PartRecord mast = m.MastAt(sail.Z);
                if (mast == null) {
                    continue;
                }
                MastSize size = Masts.Size(m, mast);
                float area = size.SailWidth * size.SailHeight;
                s.SailArea += area;
                s.SailPower += area * sail.Shape.SailPower;
            }
            // Plating all over shields the keel under it too.
            List<PartRecord> planking = m.Parts.Where(p => CeramicHull.Takes(p.Def.Role)).ToList();
            bool plated = planking.Count > 0 && planking.All(CeramicHull.On);
            s.AshlandsReady = planking.All(p => p.Shape.AshlandsReady || CeramicHull.On(p)) && m.Of(PartRole.Keel).All(p => p.Shape.AshlandsReady || plated);

            s.Depth = m.Top(m.Mid);
            float depth = m.DepthAt(m.Mid);
            s.Capacity = Density * Volume(Slices(m), 0.7f * depth);
            if (s.Weight > s.Capacity) {
                s.Problems.Add("$sb_problem_sinks");
            }
            s.Draft = DraftOf(depth);
            return s;
        }

        // How deep a hull floats is set by its depth rather than its weight, as the vanilla boats are: about a
        // third of the hull under water on a Karve, half on a Drakkar. An upper strake counts as depth.
        internal static float DraftOf(float depth) => depth * Mathf.Lerp(0.3f, 0.5f, ShipModel.Tallness(depth));

        private static List<(Vector2[], float)> Slices(ShipModel m) {
            List<(Vector2[], float)> slices = new List<(Vector2[], float)>();
            for (float z = m.SternTip + SampleStep * 0.5f; z < m.BowTip; z += SampleStep) {
                Vector2[] ring = new Vector2[m.OutlinePoints];
                if (z > m.KeelMax) {
                    float length = m.Bow.Shape.BowLength;
                    HullMath.EndSection(m, true, Mathf.Clamp01((z - m.KeelMax) / length), ring);
                } else if (z < m.KeelMin) {
                    float length = m.Stern.Shape.SternLength;
                    HullMath.EndSection(m, false, Mathf.Clamp01((m.KeelMin - z) / length), ring);
                } else {
                    m.Outline(z, ring);
                }
                slices.Add((ring, SampleStep));
            }
            return slices;
        }

        private static float Volume(List<(Vector2[] ring, float dz)> slices, float draft) {
            float volume = 0f;
            foreach ((Vector2[] ring, float dz) in slices) {
                volume += HullMath.AreaBelow(ring, draft) * dz;
            }
            return volume;
        }

        // A piece's share of the launched ship's health. A ship the size of a vanilla one built in that ship's
        // biome comes out near its health.
        internal static float ShipHealth(PartRecord p) {
            float h;
            switch (p.Def.Role) {
                case PartRole.Keel: h = 12f * p.Length; break;
                case PartRole.Hull: h = 30f * p.Length; break;
                case PartRole.Strake: h = 12f * p.Length; break;
                case PartRole.Deck: h = 6f * p.Length; break;
                case PartRole.Rail: h = 3f * p.Length; break;
                case PartRole.Rib: h = 3f; break;
                case PartRole.Bow: h = 25f; break;
                case PartRole.Stern: h = 20f; break;
                case PartRole.Mast: h = 15f; break;
                case PartRole.Helm: h = 10f; break;
                case PartRole.Barrel: h = 5f; break;
                case PartRole.Crate: h = 6f; break;
                case PartRole.Shields: h = 20f; break;
                case PartRole.Ladder: h = 4f; break;
                case PartRole.Turret: h = 12f; break;
                case PartRole.Oars: h = 8f; break;
                case PartRole.Hitch: h = 4f; break;
                case PartRole.Ramp: h = 20f; break;
                case PartRole.Catapult: h = 40f; break;
                default: h = 2f; break;
            }
            return h * p.Shape.HealthFactor * (CeramicHull.On(p) ? CeramicHull.HealthFactor : 1f);
        }

        // Health of the piece itself while it stands on the slipway.
        internal static float PieceHealth(PartDef def) {
            float h;
            switch (def.Role) {
                case PartRole.Bow:
                case PartRole.Stern: h = 300f; break;
                case PartRole.Keel:
                case PartRole.Hull:
                case PartRole.Mast: h = 200f; break;
                case PartRole.Rib:
                case PartRole.Strake:
                case PartRole.Deck:
                case PartRole.Helm:
                case PartRole.Barrel:
                case PartRole.Crate: h = 150f; break;
                case PartRole.Rail: h = 100f; break;
                default: h = 60f; break;
            }
            return h * def.Shape.HealthFactor;
        }

        private static float PartWeight(ShipModel m, PartRecord p) {
            Vector2[] ring = new Vector2[HullMath.SectionPoints];
            switch (p.Def.Role) {
                case PartRole.Keel:
                    return 60f * p.Length;
                case PartRole.Hull:
                    HullMath.Profile(m.SectionAt(p.Z), m.Gunwale(p.Z), ring);
                    return HullMath.Perimeter(ring) * 25f * p.Length;
                case PartRole.Strake:
                    return p.Shape.StrakeHeight * 2f * 25f * p.Length;
                case PartRole.Deck:
                    HullMath.Profile(m.SectionAt(p.Z), m.Gunwale(p.Z), ring);
                    return HullMath.WidthAt(ring, m.DeckAt(p.Z)) * 2f * 20f * p.Length;
                case PartRole.Rail:
                    return 20f * p.Length;
                case PartRole.Rib:
                    HullMath.Profile(m.SectionAt(p.Z), m.Gunwale(p.Z), ring);
                    return HullMath.Perimeter(ring) * 8f;
                case PartRole.Bow:
                case PartRole.Stern:
                    float end = p.Def.Role == PartRole.Bow ? m.KeelMax : m.KeelMin;
                    HullMath.Profile(m.SectionAt(end), m.Gunwale(end), ring);
                    return HullMath.Perimeter(ring) * 25f * (p.Def.Role == PartRole.Bow ? p.Shape.BowLength : p.Shape.SternLength) * 0.5f;
                case PartRole.Mast:
                    return 35f * Masts.Size(m, p).Height;
                case PartRole.Sail:
                    MastSize sail = Masts.Size(m, m.MastAt(p.Z) ?? p);
                    return 2f * sail.SailWidth * sail.SailHeight;
                case PartRole.Barrel:
                    return 30f + 2f * p.Def.StorageWidth * p.Def.StorageHeight;
                case PartRole.Crate:
                    return 40f + 2f * p.Def.StorageWidth * p.Def.StorageHeight;
                case PartRole.Lantern:
                case PartRole.MistLight:
                    return 8f;
                case PartRole.Shields:
                    return 30f;
                case PartRole.Ladder:
                    return 15f;
                case PartRole.Oars:
                    return 50f;
                case PartRole.Hitch:
                    return 15f;
                case PartRole.Ramp:
                    return 60f * Ramps.Width(p.Shape);
                case PartRole.Turret:
                    return 120f;
                case PartRole.Catapult:
                    return 900f;
                default:
                    return 40f;
            }
        }
    }
}
