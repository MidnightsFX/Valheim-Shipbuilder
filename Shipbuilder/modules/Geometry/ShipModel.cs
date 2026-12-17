using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // One piece of a ship. Z is where the piece sits along the keel line: the middle of a keel, hull, deck or
    // rail segment, the joint a rib stands on, the keel end a bow or stern closes, or a mast, sail or helm.
    // X is how far across the deck a barrel or crate stands, or out to the side a light hangs; every other piece
    // is on the centre line.
    internal sealed class PartRecord {
        public PartDef Def;
        public TierShape Shape;
        public float X;
        public float Z;
        public long Creator;
        public int CreatorIndex = -1;
        public float HealthFraction = 1f;
        // How the player has chosen the piece to look, as a shield row's style and colour; 0 for its own look.
        public int Look;
        public object Owner;

        public float Length => Def.IsSpan ? Shape.SegmentLength : 0f;
        public float ZMin => Z - Length * 0.5f;
        public float ZMax => Z + Length * 0.5f;
        public float HalfBeam => Def.Role == PartRole.Rib ? Shape.MaxBeam * Def.WidthShare * 0.5f : 0f;
    }

    // The cross-section of the hull at one point along the keel: half the beam at the hull's depth, and the
    // shape of the tier it comes from.
    internal struct HullSection {
        public float B;
        public float D;
        public float Deadrise;
        public float Bilge;
        public float Flare;
        public float Sheer;

        internal static HullSection Lerp(HullSection a, HullSection b, float t) {
            return new HullSection {
                B = Mathf.Lerp(a.B, b.B, t),
                D = Mathf.Lerp(a.D, b.D, t),
                Deadrise = Mathf.Lerp(a.Deadrise, b.Deadrise, t),
                Bilge = Mathf.Lerp(a.Bilge, b.Bilge, t),
                Flare = Mathf.Lerp(a.Flare, b.Flare, t),
                Sheer = Mathf.Lerp(a.Sheer, b.Sheer, t),
            };
        }
    }

    // A ship as a list of pieces, in the frame every geometry function works in: x across, y up from the top
    // of the keel, z along the keel towards the bow. On a slipway z is the slipway's own axis; in a launched
    // ship and its blueprint, z = 0 is halfway between stern and bow tips.
    internal sealed class ShipModel {
        public readonly List<PartRecord> Parts;
        public readonly List<PartRecord> Keels;
        public readonly List<PartRecord> Ribs;
        public readonly List<PartRecord> Strakes;
        public readonly PartRecord Bow;
        public readonly PartRecord Stern;

        public readonly bool HasKeel;
        public readonly float KeelMin;
        public readonly float KeelMax;

        // Where docking ramps open the sides from the floor up: which side, and from where to where along the keel.
        public readonly List<(float side, float z0, float z1)> Openings = new List<(float, float, float)>();

        private readonly TierShape fallback;

        public ShipModel(IEnumerable<PartRecord> parts) {
            Parts = parts.ToList();
            Keels = Of(PartRole.Keel).OrderBy(p => p.Z).ToList();
            Ribs = Of(PartRole.Rib).OrderBy(p => p.Z).ToList();
            Strakes = Of(PartRole.Strake).OrderBy(p => p.Z).ToList();
            Bow = Of(PartRole.Bow).FirstOrDefault();
            Stern = Of(PartRole.Stern).FirstOrDefault();
            HasKeel = Keels.Count > 0;
            if (HasKeel) {
                KeelMin = Keels.Min(k => k.ZMin);
                KeelMax = Keels.Max(k => k.ZMax);
                foreach (PartRecord ramp in Of(PartRole.Ramp).Where(r => Ladders.SideOf(r) != 0f)) {
                    float half = Ramps.Width(ramp.Shape) * 0.5f;
                    Openings.Add((Ladders.SideOf(ramp), ramp.Z - half, ramp.Z + half));
                }
            } else if (Parts.Count > 0) {
                KeelMin = Parts.Min(p => p.Z) - 0.5f;
                KeelMax = Parts.Max(p => p.Z) + 0.5f;
            }
            fallback = (Keels.Count > 0 ? Keels : Parts).OrderBy(p => p.Shape.Level).Select(p => p.Shape).FirstOrDefault()
                ?? TierShape.Current(0);
        }

        public IEnumerable<PartRecord> Of(PartRole role) => Parts.Where(p => p.Def.Role == role);

        public int Count(PartRole role) => Parts.Count(p => p.Def.Role == role);

        public float Mid => (KeelMin + KeelMax) * 0.5f;
        public float HalfLength => Mathf.Max((KeelMax - KeelMin) * 0.5f, 0.25f);
        public float BowTip => KeelMax + (Bow?.Shape.BowLength ?? 0f);
        public float SternTip => KeelMin - (Stern?.Shape.SternLength ?? 0f);
        public float Center => (BowTip + SternTip) * 0.5f;

        // Keel segments must touch end to end: a gap or an overlap would make two keels.
        public bool KeelContinuous {
            get {
                for (int i = 1; i < Keels.Count; i++) {
                    if (Mathf.Abs(Keels[i].ZMin - Keels[i - 1].ZMax) > 0.02f) {
                        return false;
                    }
                }
                return true;
            }
        }

        // Whether pieces of this role run unbroken from zMin to zMax.
        public bool Covered(PartRole role, float zMin, float zMax) {
            float reached = zMin;
            foreach (PartRecord p in Of(role).OrderBy(p => p.ZMin)) {
                if (reached >= zMax - 0.02f) {
                    break;
                }
                if (p.ZMax <= reached) {
                    continue;
                }
                if (p.ZMin > reached + 0.02f) {
                    return false;
                }
                reached = p.ZMax;
            }
            return reached >= zMax - 0.02f;
        }

        // Whether a ramp opens this side within `clear` of z.
        public bool Open(float side, float z, float clear = 0f) => Openings.Any(o => o.side == side && z > o.z0 - clear && z < o.z1 + clear);

        // How high the side still stands at z where a ramp opens it: level with the ramp's hinge.
        public float SillAt(float side, float z) {
            foreach ((float at, float z0, float z1) in Openings) {
                if (at == side && z > z0 - 0.001f && z < z1 + 0.001f) {
                    return Ramps.Sill(this, z0, z1);
                }
            }
            return FloorAt(z);
        }

        // `zs`, in order, with the ends of the openings between them added.
        public List<float> Cut(List<float> zs, float side = 0f) {
            List<float> cut = new List<float>(zs);
            foreach ((float at, float z0, float z1) in Openings.Where(o => side == 0f || o.side == side)) {
                foreach (float z in new[] { z0, z1 }) {
                    int i = cut.FindIndex(c => c > z - 0.001f);
                    if (i > 0 && cut[i] > z + 0.001f) {
                        cut.Insert(i, z);
                    }
                }
            }
            return cut;
        }

        public TierShape LimitShape => Keels.Count > 0 ? Keels.OrderBy(k => k.Shape.MaxLength).First().Shape : fallback;

        // Between ribs the hull blends from one rib's width and tier shape to the next; past the last rib it
        // keeps that rib's. Without ribs it takes a narrow section of the keel's tier, so a hull can be seen
        // before its ribs are up.
        public HullSection SectionAt(float z) {
            if (Ribs.Count == 0) {
                return SectionOf(fallback, fallback.MaxBeam * 0.3f);
            }
            if (z <= Ribs[0].Z) {
                return SectionOf(Ribs[0]);
            }
            for (int i = 1; i < Ribs.Count; i++) {
                if (z <= Ribs[i].Z) {
                    float span = Ribs[i].Z - Ribs[i - 1].Z;
                    float t = span < 0.001f ? 1f : (z - Ribs[i - 1].Z) / span;
                    return HullSection.Lerp(SectionOf(Ribs[i - 1]), SectionOf(Ribs[i]), t);
                }
            }
            return SectionOf(Ribs[Ribs.Count - 1]);
        }

        private static HullSection SectionOf(PartRecord rib) => SectionOf(rib.Shape, rib.HalfBeam);

        private static HullSection SectionOf(TierShape shape, float halfBeam) {
            return new HullSection {
                B = halfBeam,
                D = shape.Depth,
                Deadrise = shape.Deadrise,
                Bilge = shape.Bilge,
                Flare = shape.Flare,
                Sheer = shape.SheerRise,
            };
        }

        // Share of a tier's sheer rise reached at the ends of the keel; the bow and stern rise the rest of the way.
        internal const float KeelSheer = 0.4f;

        // Height of the hull's top edge: the sheer line rises from midships towards both ends of the keel and
        // keeps rising through the bow and stern.
        public float Gunwale(float z) {
            HullSection s = SectionAt(z);
            float u = Mathf.Clamp01(Mathf.Abs(z - Mid) / HalfLength);
            return s.D + s.Sheer * KeelSheer * u * u;
        }

        // How far the upper strakes raise the top edge at z: a strake's own height, blending from one strake's to
        // the next between their middles so that mixed tiers make no step. Nothing where no strake stands.
        public float StrakeAt(float z) {
            if (Strakes.Any(s => z >= s.ZMin - 0.01f && z <= s.ZMax + 0.01f) == false) {
                return 0f;
            }
            if (z <= Strakes[0].Z) {
                return Strakes[0].Shape.StrakeHeight;
            }
            for (int i = 1; i < Strakes.Count; i++) {
                if (z <= Strakes[i].Z) {
                    float span = Strakes[i].Z - Strakes[i - 1].Z;
                    float t = span < 0.001f ? 1f : (z - Strakes[i - 1].Z) / span;
                    return Mathf.Lerp(Strakes[i - 1].Shape.StrakeHeight, Strakes[i].Shape.StrakeHeight, t);
                }
            }
            return Strakes[Strakes.Count - 1].Shape.StrakeHeight;
        }

        // Top of the side, upper strake included.
        public float Top(float z) => Gunwale(z) + StrakeAt(z);

        // Keel to the top of the side, leaving out the sheer: the depth the deck and the waterline go by.
        public float DepthAt(float z) => SectionAt(z).D + StrakeAt(z);

        // 0 for a hull as deep as the Karve's, 1 for one as deep as the Drakkar's.
        internal static float Tallness(float depth) => Mathf.InverseLerp(1f, 4.6f, depth);

        // The vanilla boats' floors: half the hull's depth above the keel on the Karve, two thirds on the Drakkar.
        public static float DeckHeight(float depth) => depth * Mathf.Lerp(0.5f, 0.68f, Tallness(depth));

        // A tall strake on a shallow hull would lift the deck above the planking it rests on.
        public float DeckAt(float z) {
            float hull = SectionAt(z).D;
            return Mathf.Min(DeckHeight(hull + StrakeAt(z)), hull * 0.85f);
        }

        // The tier of the keel amidships. The planking and the trim follow it the whole length of the ship, so
        // their lines run on unbroken from piece to piece.
        public int MainLevel => (Keels.OrderBy(k => Mathf.Abs(k.Z - Mid)).FirstOrDefault()?.Shape ?? fallback).Level;

        // Planks a side: more and narrower the higher the tier.
        public int HullPlanks => 4 + Mathf.RoundToInt(MainLevel * 6f / 7f);

        public int StrakePlanks => Strakes.Count == 0 ? 0 : Mathf.Clamp(Mathf.RoundToInt(Strakes.Max(s => s.Shape.StrakeHeight) / 0.4f), 1, 3);

        // Points in a cross-section from the keel to the top of the side: the hull's, and one more at the top of
        // the upper strakes once the ship has any.
        public int OutlinePoints => HullMath.SectionPoints + (Strakes.Count > 0 ? 1 : 0);

        // The side at z from the keel up, upper strake included; `points` holds OutlinePoints points.
        public void Outline(float z, Vector2[] points) {
            HullSection s = SectionAt(z);
            HullMath.Profile(s, Gunwale(z), points);
            if (points.Length > HullMath.SectionPoints) {
                points[HullMath.SectionPoints] = HullMath.Above(s, points[HullMath.SectionPoints - 1], StrakeAt(z));
            }
        }

        public Vector2[] Outline(float z) {
            Vector2[] points = new Vector2[OutlinePoints];
            Outline(z, points);
            return points;
        }

        // A hull as shallow as the Karve's keeps a flat floor; one as deep as the Drakkar's raises its floor with
        // the whole sheer, so the side stands as high above the floor at the ends of the keel as amidships.
        public float FloorRise(float z) => Tallness(DepthAt(z)) * (Gunwale(z) - SectionAt(z).D);

        // Where the crew stands at z.
        public float FloorAt(float z) => DeckAt(z) + FloorRise(z);

        // Where the side is too tall to shoot over from the floor, a ledge runs along it this far under the top
        // edge, as on the Drakkar.
        internal const float LedgeBelowTop = 1.05f;

        // The ledge's height above the floor at z, or 0 where there is none.
        public float LedgeAt(float z) {
            float height = Top(z) - LedgeBelowTop - FloorAt(z);
            return height >= 0.25f ? height : 0f;
        }

        public float LedgeWidth(float z) => Mathf.Clamp(0.2f * SectionAt(z).B, 0.6f, 1.1f);

        // How far out from the centre line the ledge's front edge stands.
        public float LedgeFront(float z) => HullMath.WidthAt(Outline(z), Top(z) - LedgeBelowTop) - 0.06f - LedgeWidth(z);

        // A ledge too high to step up onto in one stride has a bench along its front at half its height.
        public bool HasBench(float z) => LedgeAt(z) > 0.42f;

        internal const float BenchDepth = 0.35f;

        public bool DeckCovers(float z) => Of(PartRole.Deck).Any(d => z >= d.ZMin - 0.01f && z <= d.ZMax + 0.01f);

        // The side rail at z, if one runs there: past the keel's ends a rail at that end runs on round the bow or stern.
        public PartRecord RailAt(float z) {
            float at = z > KeelMax && Bow != null ? KeelMax : z < KeelMin && Stern != null ? KeelMin : z;
            return Of(PartRole.Rail).FirstOrDefault(r => at >= r.ZMin - 0.01f && at <= r.ZMax + 0.01f);
        }

        // Half the width of the open floor, between the ledges and their benches where there are any.
        public float FloorHalfWidth(float z) {
            Vector2[] ring = new Vector2[HullMath.SectionPoints];
            HullMath.Profile(SectionAt(z), Gunwale(z), ring);
            float floor = HullMath.WidthAt(ring, FloorAt(z));
            return LedgeAt(z) > 0f ? Mathf.Min(floor, LedgeFront(z) - (HasBench(z) ? BenchDepth : 0f)) : floor;
        }

        // The mast nearest the middle of the keel, or the aft one of two as near.
        public PartRecord MainMast => Of(PartRole.Mast).OrderBy(m => Mathf.Round(Mathf.Abs(m.Z - Mid) * 100f)).ThenBy(m => m.Z).FirstOrDefault();

        public PartRecord MastAt(float z) {
            return Of(PartRole.Mast).OrderBy(m => Mathf.Abs(m.Z - z)).FirstOrDefault(m => Mathf.Abs(m.Z - z) < 0.05f);
        }
    }
}
