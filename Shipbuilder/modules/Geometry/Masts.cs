using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    internal enum MastRole : byte { Main, Fore, Mizzen }

    internal struct MastSize {
        public MastRole Role;
        public float Floor;
        public float Height;
        public float Radius;
        public float SailWidth;
        public float SailHeight;

        public float Top => Radius * Masts.Taper;
        public float Head => Floor + Height;
        public float Yard => Floor + Height * Masts.YardShare;
    }

    // Masts, their sails and the rigging that holds them. A mast is as tall as the vanilla boats' masts are for
    // the length of the ship it stands on, up to what its own tier allows. Each needs a stretch of the ship's
    // length, and the one nearest the middle is the main mast: a foremast ahead of it and a mizzen behind it
    // stand shorter, with sails of their own shape.
    internal static class Masts {
        internal const int Most = 3;
        internal const float YardShare = 0.92f;
        internal const float Taper = 0.62f;
        // How far the yard reaches past the sail on each side.
        internal const float YardOverhang = 0.25f;
        // How far the middle of a sail bellies forward, as a share of its width.
        internal const float Belly = 0.12f;
        // The foot of a sail clears the floor by a player's height.
        private const float Headroom = 1.9f;
        private const int RopeSides = 5;
        private static readonly float[] Sides = { 1f, -1f };

        private struct Proportion {
            public float Height, Width, Sail, Girth;
        }

        // By MastRole. The main mast's yard is nine tenths as wide as the mast is tall; a foremast's sail is
        // squatter and a mizzen's narrower and taller.
        private static readonly Proportion[] Proportions = {
            new Proportion { Height = 1f, Width = 0.9f, Sail = 0.62f, Girth = 1f },
            new Proportion { Height = 0.85f, Width = 0.95f, Sail = 0.56f, Girth = 0.92f },
            new Proportion { Height = 0.75f, Width = 0.8f, Sail = 0.68f, Girth = 0.88f },
        };

        // Measured against the vanilla boats: their masts stand about 8 m above the floor of the 10 m Karve, 10 m
        // on the 21 m Longship and 16 m on the 35 m Drakkar, each with a yard about nine tenths as wide as that.
        internal static float HeightFor(float shipLength) => 5f + 0.31f * shipLength;

        internal static float LengthPerMast => Mathf.Max(1f, ValConfig.LengthPerMast.Value);

        // How close two masts may stand.
        internal static float Spacing => LengthPerMast * 0.5f;

        internal static int Allowed(float shipLength) => Mathf.Clamp(Mathf.FloorToInt(shipLength / LengthPerMast + 0.001f), 1, Most);

        internal static bool Crowded(ShipModel model) {
            List<float> zs = model.Of(PartRole.Mast).Select(m => m.Z).OrderBy(z => z).ToList();
            for (int i = 1; i < zs.Count; i++) {
                if (zs[i] - zs[i - 1] < Spacing - 0.01f) {
                    return true;
                }
            }
            return false;
        }

        // The sail on a tier's tallest main mast, which sets what the tier's sail costs.
        internal static float FullSailArea(TierShape shape) {
            float height = shape.MastHeight;
            return Proportions[0].Width * height * SailHeight(Proportions[0], height);
        }

        private static float SailHeight(Proportion p, float height) => Mathf.Max(0.5f, Mathf.Min(p.Sail * height, YardShare * height - Headroom));

        internal static MastRole RoleOf(ShipModel model, PartRecord mast) {
            PartRecord main = model.MainMast;
            return main == null || main == mast ? MastRole.Main : mast.Z > main.Z ? MastRole.Fore : MastRole.Mizzen;
        }

        // A mast's size on this ship. A sail with no mast under it gets the main mast its own tier would have.
        internal static MastSize Size(ShipModel model, PartRecord mast) {
            float length = model.HasKeel ? model.BowTip - model.SternTip : mast.Shape.MaxLength;
            PartRecord main = model.MainMast ?? mast;
            float mainHeight = Mathf.Min(main.Shape.MastHeight, HeightFor(length));
            MastRole role = mast.Def.Role == PartRole.Mast ? RoleOf(model, mast) : MastRole.Main;
            Proportion p = Proportions[(int)role];
            float height = role == MastRole.Main ? mainHeight : Mathf.Min(mast.Shape.MastHeight, mainHeight * p.Height);
            return new MastSize {
                Role = role,
                Floor = model.HasKeel ? model.FloorAt(mast.Z) : 0f,
                Height = height,
                Radius = (0.05f + 0.0095f * height) * p.Girth,
                SailWidth = p.Width * height,
                SailHeight = SailHeight(p, height),
            };
        }

        internal static bool HasSail(ShipModel model, PartRecord mast) => model.Of(PartRole.Sail).Any(s => Mathf.Abs(s.Z - mast.Z) < 0.05f);

        // How far, in degrees either way, a launched ship turns this mast's sail with the wind. Every sail turns
        // alike, so neighbouring sails stay parallel and draw together as they turn: each stops while there is
        // still room between them for the belly of the one behind.
        internal static float Turn(ShipModel model, PartRecord mast) {
            MastSize own = Size(model, mast);
            float turn = 90f;
            foreach (PartRecord other in model.Of(PartRole.Mast).Where(o => o != mast)) {
                float width = Mathf.Max(own.SailWidth, HasSail(model, other) ? Size(model, other).SailWidth : 0f);
                float gap = Mathf.Max(0.01f, Mathf.Abs(other.Z - mast.Z));
                turn = Mathf.Min(turn, Mathf.Acos(Mathf.Clamp01((Belly * width + 0.6f) / gap)) * Mathf.Rad2Deg);
            }
            return turn;
        }

        private static float RopeRadius(float mastHeight) => 0.018f + 0.0015f * mastHeight;

        private static float YardSize(float mastHeight) => 0.05f + 0.008f * mastHeight;

        // The pole, its tier's bands and head, and its standing rigging: shrouds down to both sides behind it,
        // and stays fore and aft, to the stem from the foremost and the aftmost mast and from mast head to mast
        // head between them.
        internal static void Mast(PartGeometry g, ShipModel model, PartRecord p) {
            MastSize m = Size(model, p);
            bool main = m.Role == MastRole.Main;
            Vector3 foot = new Vector3(0f, m.Floor, p.Z);
            Vector3[] facing = { Vector3.forward, Vector3.forward, Vector3.forward };
            g.Mesh(MatKind.Dark).Timber(new[] { foot - Vector3.up * 0.3f, foot + Vector3.up * m.Height * 0.5f, foot + Vector3.up * m.Height },
                facing, new[] { m.Radius * 2f, Mathf.Lerp(m.Radius, m.Top, 0.4f) * 2f, m.Top * 2f });
            Fittings.Mast(g, p.Shape, main, foot, m.Height, m.Radius, m.Top);
            g.Box(new Vector3(0f, m.Floor + m.Height * 0.5f, p.Z), new Vector3(m.Radius * 2f, m.Height, m.Radius * 2f), Quaternion.identity);
            if (model.HasKeel == false) {
                return;
            }

            MeshData rope = g.Mesh(MatKind.Rope);
            float thick = RopeRadius(m.Height);
            bool crosstrees = Fittings.Crosstrees(p.Shape, main);
            float reach = 0.09f * m.Height;
            float crossY = m.Floor + m.Height * 0.96f;
            if (crosstrees) {
                Fittings.Crosstrees(g, new Vector3(0f, crossY, p.Z), reach, m.Top * 1.3f);
            }
            int shrouds = Fittings.Shrouds(p.Shape, main);
            float spacing = 0.35f + 0.035f * m.Height;
            foreach (float side in Sides) {
                Vector3 from = crosstrees ? new Vector3(side * reach, crossY, p.Z) : new Vector3(side * m.Top, m.Floor + m.Height * 0.95f, p.Z - m.Top * 0.5f);
                if (crosstrees) {
                    rope.Rod(new Vector3(side * m.Top, m.Floor + m.Height * 0.99f, p.Z), from, thick, RopeSides);
                }
                for (int i = 0; i < shrouds; i++) {
                    Vector3 to = OnSide(model, p.Z - 0.3f - i * spacing, side);
                    rope.Rod(from, to, thick, RopeSides);
                    Fittings.ShroudFoot(g, p.Shape, to, side);
                }
            }

            List<PartRecord> masts = model.Of(PartRole.Mast).OrderBy(o => o.Z).ToList();
            int index = masts.IndexOf(p);
            Vector3 head = new Vector3(0f, m.Head - 0.1f, p.Z);
            if (index == masts.Count - 1) {
                rope.Rod(head, StemHead(model, true), thick, RopeSides);
            } else {
                PartRecord ahead = masts[index + 1];
                rope.Rod(head, new Vector3(0f, Size(model, ahead).Head - 0.1f, ahead.Z), thick, RopeSides);
            }
            if (index == 0) {
                rope.Rod(head, StemHead(model, false), thick, RopeSides);
            }
        }

        // The yard and the sail hanging from it, just ahead of the mast, and a brace from each end of the yard
        // down to the side behind it. A launched ship turns the yard and sail about the mast's axis, furls the
        // sail up to the yard and stretches the braces after it.
        internal static void Sail(PartGeometry g, ShipModel model, PartRecord p) {
            PartRecord mast = model.MastAt(p.Z);
            MastSize m = Size(model, mast ?? p);
            float top = m.Yard;
            float front = p.Z + Mathf.Lerp(m.Radius, m.Top, YardShare) + 0.1f;
            float width = m.SailWidth;
            float height = m.SailHeight;
            float yard = YardSize(m.Height);
            Vector3 middle = new Vector3(0f, top, front);
            foreach (float side in Sides) {
                g.Mesh(MatKind.Dark).Rod(middle, middle + Vector3.right * side * (width * 0.5f + YardOverhang), yard * 0.5f, 8, 0.5f, yard * 0.3f);
            }
            Fittings.YardCaps(g, p.Shape, middle - Vector3.right * (width * 0.5f + YardOverhang), middle + Vector3.right * (width * 0.5f + YardOverhang), yard * 0.6f);

            MeshData cloth = g.Mesh(MatKind.Sail);
            const int nu = 7, nv = 6;
            foreach (float side in Sides) {
                int[,] v = new int[nu + 1, nv + 1];
                for (int i = 0; i <= nu; i++) {
                    for (int j = 0; j <= nv; j++) {
                        float u = i / (float)nu;
                        float w = j / (float)nv;
                        float belly = Belly * width * Mathf.Sin(Mathf.PI * u) * Mathf.Sin(Mathf.PI * (0.15f + 0.85f * w));
                        Vector3 point = new Vector3(Mathf.Lerp(-width * 0.5f, width * 0.5f, u), top - yard * 0.5f - w * height, front + 0.06f + belly + side * 0.004f);
                        v[i, j] = cloth.Add(point, new Vector2(u, 1f - w));
                    }
                }
                for (int i = 0; i < nu; i++) {
                    for (int j = 0; j < nv; j++) {
                        cloth.Quad(v[i, j], v[i + 1, j], v[i + 1, j + 1], v[i, j + 1], new Vector3(0, 0, side));
                    }
                }
            }

            if (model.HasKeel == false) {
                return;
            }
            // Led aft along the side, short of the next mast's own braces.
            float aft = model.Of(PartRole.Mast).Where(o => o.Z < p.Z - 0.05f).Select(o => p.Z - o.Z).DefaultIfEmpty(p.Z - model.KeelMin).Min();
            float z = p.Z - Mathf.Min(width * 0.5f, aft * 0.7f);
            foreach (float side in Sides) {
                Vector3 end = new Vector3(side * (width * 0.5f + YardOverhang * 0.5f), top, front);
                Vector3 to = OnSide(model, z, side);
                g.Mesh(MatKind.Rope).Rod(end, to, RopeRadius(m.Height), RopeSides);
                g.Braces.Add((end, to, RopeRadius(m.Height)));
            }
        }

        // Just outside the top of the side at z, kept within the keel.
        private static Vector3 OnSide(ShipModel model, float z, float side) {
            z = Mathf.Clamp(z, model.KeelMin + 0.2f, model.KeelMax - 0.2f);
            Vector2[] outline = model.Outline(z);
            Vector2 top = outline[outline.Length - 1];
            return new Vector3(side * (top.x + 0.08f), top.y - 0.05f, z);
        }

        // Where a stay meets the bow or the stern: on the stem's inner face, just under its carving.
        private static Vector3 StemHead(ShipModel model, bool bow) {
            if ((bow ? model.Bow : model.Stern) == null) {
                float end = bow ? model.KeelMax : model.KeelMin;
                return new Vector3(0f, model.Top(end), end);
            }
            Ornaments.Post post = Ornaments.Of(model, bow);
            return post.Foot - new Vector3(0f, 0.08f, (bow ? 1f : -1f) * post.Stem * 0.5f);
        }
    }
}
