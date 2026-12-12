using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // The few numbers a launched ship needs before its blueprint arrives: where it floats, how heavy it is,
    // where the helm and mast stand, and a rough deck to stand on. It lives in the ship's network data, which
    // is sent again every time the moving ship changes, so it must stay small.
    internal sealed class ShipHeader {
        internal const string Key = "sb_hdr";
        internal const string BlueprintKey = "sb_bph";
        private const byte Version = 1;

        public float Length;
        public float Beam;
        public float Draft;
        public float Depth;
        public float ComY;
        public float Mass;
        public float HelmZ;
        // Where the seated helmsman's feet are: on the floor, or up on the helm's platform.
        public float HelmSeatY;
        public float MastZ;
        public float MastFloorY;
        public bool HasMast;
        public Vector3 DeckCenter;
        public Vector3 DeckSize;

        internal static ShipHeader From(ShipModel model, ShipStats stats) {
            float center = model.Center;
            PartRecord helm = model.Of(PartRole.Helm).FirstOrDefault();
            PartRecord mast = model.MainMast;
            float keelLength = model.KeelMax - model.KeelMin;
            Vector2[] ring = new Vector2[HullMath.SectionPoints];
            HullMath.Profile(model.SectionAt(model.Mid), model.Gunwale(model.Mid), ring);
            float deckY = model.DeckAt(model.Mid);
            return new ShipHeader {
                Length = stats.Length,
                Beam = stats.Beam,
                Draft = stats.Draft,
                Depth = stats.Depth,
                ComY = Mathf.Min(stats.Draft, 0.25f * stats.Depth),
                Mass = Mathf.Clamp(stats.Weight, 300f, 6000f),
                HelmZ = (helm?.Z ?? model.KeelMin) - center,
                HelmSeatY = helm != null ? Helms.Seat(model, helm.Z) : model.FloorAt(model.KeelMin),
                HasMast = mast != null,
                MastZ = (mast?.Z ?? model.Mid) - center,
                MastFloorY = model.FloorAt(mast?.Z ?? model.Mid),
                DeckCenter = new Vector3(0f, deckY - 0.05f, model.Mid - center),
                DeckSize = new Vector3(Mathf.Max(0.4f, HullMath.WidthAt(ring, deckY) * 1.6f), 0.1f, keelLength * 0.9f),
            };
        }

        internal byte[] ToBytes() {
            ZPackage pkg = new ZPackage();
            pkg.Write(Version);
            pkg.Write(Length);
            pkg.Write(Beam);
            pkg.Write(Draft);
            pkg.Write(Depth);
            pkg.Write(ComY);
            pkg.Write(Mass);
            pkg.Write(HelmZ);
            pkg.Write(HelmSeatY);
            pkg.Write(HasMast);
            pkg.Write(MastZ);
            pkg.Write(MastFloorY);
            pkg.Write(DeckCenter);
            pkg.Write(DeckSize);
            return pkg.GetArray();
        }

        internal static ShipHeader Read(byte[] bytes) {
            if (bytes == null || bytes.Length == 0) {
                return null;
            }
            ZPackage pkg = new ZPackage(bytes);
            if (pkg.ReadByte() != Version) {
                return null;
            }
            return new ShipHeader {
                Length = pkg.ReadSingle(),
                Beam = pkg.ReadSingle(),
                Draft = pkg.ReadSingle(),
                Depth = pkg.ReadSingle(),
                ComY = pkg.ReadSingle(),
                Mass = pkg.ReadSingle(),
                HelmZ = pkg.ReadSingle(),
                HelmSeatY = pkg.ReadSingle(),
                HasMast = pkg.ReadBool(),
                MastZ = pkg.ReadSingle(),
                MastFloorY = pkg.ReadSingle(),
                DeckCenter = pkg.ReadVector3(),
                DeckSize = pkg.ReadVector3(),
            };
        }

        // Values for the vanilla Ship and WearNTear fields, written into the ship's network data so that
        // ZNetView loads them into the components before they run. Every client that becomes the ship's owner
        // then simulates the same ship.
        internal static Dictionary<string, float> ShipFields(ShipHeader h, ShipStats stats) {
            const float force = 1f;
            const float forceDistance = 2f;
            const float disableLevel = -0.5f;
            // Ship only pushes up once its centre of mass is at least -m_disableLevel below the water line it
            // aims for, and then holds it where the push balances gravity: whichever is deeper.
            float sink = Mathf.Max(-disableLevel, Mathf.Abs(Physics.gravity.y) * forceDistance / (50f * force));
            float size = Mathf.InverseLerp(6f, 20f, h.Length);
            float sail = 0.03f * Mathf.Sqrt(stats.SailPower / 45f) * Mathf.Clamp(Mathf.Sqrt(1200f / Mathf.Max(1f, stats.Weight)), 0.75f, 1.25f);
            return new Dictionary<string, float> {
                { "m_force", force },
                { "m_forceDistance", forceDistance },
                { "m_disableLevel", disableLevel },
                { "m_waterLevelOffset", h.ComY - h.Draft + sink },
                { "m_damping", 0.05f },
                { "m_dampingSideway", Mathf.Clamp(0.05f * h.Length / Mathf.Max(0.5f, h.Beam), 0.08f, 0.2f) },
                { "m_dampingForward", Mathf.Clamp(0.006f * h.Beam / Mathf.Max(1f, h.Length), 0.0008f, 0.004f) },
                { "m_angularDamping", Mathf.Lerp(0.05f, 0.3f, size) },
                { "m_sailForceOffset", 1f },
                { "m_sailForceFactor", stats.SailPower > 0f ? Mathf.Clamp(sail, 0.01f, 0.08f) : 0f },
                { "m_stearForceOffset", -Mathf.Max(1f, h.Length * 0.5f - 0.5f) },
                { "m_stearForce", Mathf.Lerp(0.2f, 1f, size) },
                { "m_stearVelForceFactor", Mathf.Lerp(0.15f, 0.8f, size) },
                // The water holds a ship back by the square of its speed.
                { "m_backwardForce", 0.2f * stats.RowingSpeed * stats.RowingSpeed },
            };
        }
    }
}
