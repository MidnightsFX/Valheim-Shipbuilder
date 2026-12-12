using Shipbuilder.modules.Geometry;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // A launched ship's oars. They pull together while the ship is at its slowest speed ahead or backs water, and trail
    // along its sides otherwise, or stand upright where a ramp is down among them. Each oar is a bone of one mesh, so a
    // whole crew's oars are drawn as one object.
    internal sealed class LiveOars {
        // Degrees either way an oar sweeps from straight out, and how far its blade is lifted on the way back.
        private const float Sweep = 27f;
        private const float Lift = 11f;
        // Seconds the crew takes to bring the oars out or let them trail.
        private const float Ready = 1.6f;
        // How an oar out of a ramp's way stands: nearly straight up.
        private const float Upright = -72f;

        private readonly List<(OarSpot spot, Transform bone, float late)> oars = new List<(OarSpot, Transform, float)>();
        private readonly float period;
        private float phase;
        private float rowing;
        private float lowered;

        // 1 with every oar out and pulling, 0 with them all trailing.
        internal float Rowing => rowing;

        internal IEnumerable<Transform> Bones => oars.Select(o => o.bone);

        internal LiveOars(Transform parent, List<OarSpot> spots, Mesh mesh, Material material, Vector3 size) {
            GameObject go = new GameObject("sb_oars") { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            foreach (OarSpot spot in spots) {
                Transform bone = new GameObject("oar") { layer = go.layer }.transform;
                bone.SetParent(go.transform, false);
                bone.localPosition = spot.Pivot;
                oars.Add((spot, bone, Random.Range(-0.025f, 0.025f)));
            }
            SkinnedMeshRenderer renderer = go.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.sharedMaterial = material;
            renderer.bones = oars.Select(o => o.bone).ToArray();
            renderer.rootBone = go.transform;
            renderer.quality = SkinQuality.Bone1;
            renderer.localBounds = new Bounds(Vector3.up * size.y * 0.5f, size);
            // Longer oars are pulled more slowly.
            period = 1.5f + 0.25f * spots.Max(s => s.Outboard);
            Pose(null);
        }

        // One mesh of every oar, each in its own bone's frame.
        internal static Mesh Join(List<OarSpot> spots) {
            MeshData all = new MeshData();
            List<BoneWeight> weights = new List<BoneWeight>();
            for (int i = 0; i < spots.Count; i++) {
                MeshData oar = Oars.Oar(spots[i]);
                all.Append(oar, Vector3.zero);
                weights.AddRange(Enumerable.Repeat(new BoneWeight { boneIndex0 = i, weight0 = 1f }, oar.Vertices.Count));
            }
            Mesh mesh = all.ToMesh("sb_oars");
            mesh.boneWeights = weights.ToArray();
            mesh.bindposes = Enumerable.Repeat(Matrix4x4.identity, spots.Count).ToArray();
            return mesh;
        }

        internal void Update(Ship.Speed speed, IReadOnlyList<ShipRamps.Ramp> ramps, float dt) {
            bool pull = speed == Ship.Speed.Slow || speed == Ship.Speed.Back;
            float down = ramps.Sum(r => r.Open);
            if (pull == false && rowing == 0f && down == lowered) {
                return;
            }
            lowered = down;
            rowing = Mathf.MoveTowards(rowing, pull ? 1f : 0f, dt / Ready);
            phase = Mathf.Repeat(phase + dt / period * (speed == Ship.Speed.Back ? -1f : 1f), 1f);
            Pose(ramps);
        }

        // How far an oar must be out of the way of the ramps that are down: one trails aft along the side from its place.
        private static float Aside(OarSpot spot, IReadOnlyList<ShipRamps.Ramp> ramps) => ramps == null ? 0f : ramps
            .Where(r => r.Spot.Side == spot.Side && spot.Pivot.z > r.Spot.Hinge.z - r.Spot.Width && spot.Pivot.z - spot.Outboard < r.Spot.Hinge.z + r.Spot.Width * 0.5f + 0.3f)
            .Select(r => Mathf.Clamp01(r.Open * 3f)).DefaultIfEmpty(0f).Max();

        private void Pose(IReadOnlyList<ShipRamps.Ramp> ramps) {
            float share = Mathf.SmoothStep(0f, 1f, rowing);
            foreach ((OarSpot spot, Transform bone, float late) in oars) {
                float angle = (phase + late) * 2f * Mathf.PI;
                float pull = Mathf.Sin(angle);
                // Through the water on the way aft, and clear of it on the way forward.
                float aft = -Sweep * Mathf.Cos(angle);
                float down = spot.Dipped + (pull > 0f ? 2f : Lift) * pull;
                bone.localRotation = spot.Turn(Mathf.Lerp(spot.Trail, aft, share), Mathf.Lerp(Mathf.Lerp(spot.Clear, down, share), Upright, Aside(spot, ramps)));
            }
        }
    }
}
