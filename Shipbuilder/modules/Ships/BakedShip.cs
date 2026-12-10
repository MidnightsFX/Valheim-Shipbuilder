using HarmonyLib;
using Shipbuilder.modules.Blueprints;
using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // A launched ship. Its network data holds only the header and the blueprint's hash; the hull, colliders
    // and sails are built here on every machine from the blueprint, so the ship is one network object
    // however many pieces it was built from.
    internal sealed class BakedShip : MonoBehaviour {
        internal static readonly List<BakedShip> Instances = new List<BakedShip>();

        internal ZNetView Nview;
        internal ShipHeader Header;
        internal long BlueprintHash;
        internal bool WaitingForBlueprint;
        internal ShipModel Model;
        internal const string MaskName = "sb_watermask";

        private Ship ship;
        private Rigidbody body;
        private LaunchSlide slide;
        private bool bowSplashed;
        private bool hullSplashed;
        private GameObject roughDeck;
        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly List<Rig> sails = new List<Rig>();
        private readonly List<Brace> braces = new List<Brace>();
        private float sailPosition;

        private sealed class Rig {
            public Transform Pivot;
            public Transform Cloth;
            public float Turn;
        }

        // A unit rope from a point on a yard, in its pivot's frame, to the side, in the ship's.
        private sealed class Brace {
            public Transform Rope;
            public Rig Rig;
            public Vector3 Yard;
            public Vector3 Side;
        }

        private void Awake() {
            Nview = GetComponent<ZNetView>();
            if (Nview == null || Nview.GetZDO() == null) {
                enabled = false;
                return;
            }
            Instances.Add(this);
            ship = GetComponent<Ship>();
            body = GetComponent<Rigidbody>();
            ZDO zdo = Nview.GetZDO();
            Header = ShipHeader.Read(zdo.GetByteArray(ShipHeader.Key));
            BlueprintHash = zdo.GetLong(ShipHeader.BlueprintKey);
            if (Header == null) {
                Logger.LogWarning("A launched ship has no header; it is shown as a plain raft.");
                Header = new ShipHeader { Length = 4f, Beam = 2f, Draft = 0.3f, Depth = 0.8f, Mass = 800f, DeckSize = new Vector3(2f, 0.1f, 4f) };
            }
            Fit();
            slide = LaunchSlide.Read(zdo.GetByteArray(LaunchSlide.Key));
            if (slide != null && slide.Over(ZNet.instance.GetTimeSeconds()) && Nview.IsOwner() == false) {
                slide = null;
            }
            FixedUpdate();
            WaitingForBlueprint = true;
            BlueprintClient.Request(BlueprintHash, OnBlueprint);
        }

        // Still sliding down the slipway into the water: the Karve's water physics leaves it alone until then. It
        // lasts until FixedUpdate lets the body go rather than until the slide's time is up, because the Karve's
        // own update can come first in the frame and would push a body that is still kinematic.
        internal bool Sliding => slide != null;

        // The owner carries the ship along its slide and lets the water have it at the end; anyone else's copy
        // follows the owner's through the synced transform.
        private void FixedUpdate() {
            if (slide == null || Nview.IsValid() == false) {
                return;
            }
            double now = ZNet.instance.GetTimeSeconds();
            if (Nview.IsOwner() == false) {
                body.isKinematic = false;
                if (slide.Over(now)) {
                    slide = null;
                }
                return;
            }
            slide.At(now, out Vector3 position, out Quaternion rotation, out Vector3 velocity);
            if (slide.Over(now) == false) {
                body.isKinematic = true;
                body.MovePosition(position);
                body.MoveRotation(rotation);
                return;
            }
            // Over: a ship first owned here after its slide ended may still stand where it was built.
            if (Vector3.Distance(body.position, position) > 0.5f) {
                body.position = position;
                body.rotation = rotation;
                transform.SetPositionAndRotation(position, rotation);
            }
            body.isKinematic = false;
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.zero;
            Nview.GetZDO().Set(LaunchSlide.Key, new byte[0]);
            slide = null;
        }

        // The Karve's slam into the water, as the bow and then the hull's middle go in.
        private void Update() {
            if (slide == null || (bowSplashed && hullSplashed)) {
                return;
            }
            Vector3 bow = transform.TransformPoint(0f, 0f, Header.Length * 0.45f);
            if (bowSplashed == false && bow.y < Floating.GetLiquidLevel(bow)) {
                bowSplashed = true;
                ship.m_waterImpactEffect.Create(bow, transform.rotation);
            }
            Vector3 middle = transform.position;
            if (hullSplashed == false && middle.y < Floating.GetLiquidLevel(middle)) {
                hullSplashed = true;
                ship.m_waterImpactEffect.Create(middle, transform.rotation);
            }
        }

        [HarmonyPatch(typeof(Ship), nameof(Ship.CustomFixedUpdate))]
        private static class SlidePatch {
            private static bool Prefix(Ship __instance) => __instance.TryGetComponent(out BakedShip baked) == false || baked.Sliding == false;
        }

        private void OnDestroy() {
            Instances.Remove(this);
            foreach (Mesh mesh in meshes) {
                Destroy(mesh);
            }
        }

        // Sizes the Karve's float box, boarding trigger, helm and wake to this ship, and lays a rough deck so
        // nobody falls through before the blueprint has arrived.
        private void Fit() {
            ShipHeader h = Header;
            Rigidbody body = GetComponent<Rigidbody>();
            body.mass = h.Mass;
            body.centerOfMass = new Vector3(0f, h.ComY, 0f);

            // Ship pushes up at the corners of this box by how far each is under the waves, so like the vanilla
            // boats' it sits just under the waterline, where the waves tilt it, rather than down at the keel.
            BoxCollider floats = transform.Find("FloatCollider")?.GetComponent<BoxCollider>();
            if (floats != null) {
                floats.transform.localPosition = new Vector3(0f, Mathf.Max(0f, h.Draft - 0.2f), 0f);
                floats.size = new Vector3(Mathf.Max(1f, h.Beam * 0.9f), 1f, Mathf.Max(2f, h.Length * 0.85f));
            }
            SizeOnboard(h.DeckCenter.y + 2.7f);
            PlaceHelm(h.HelmSeatY, h.HelmZ);
            Transform surface = transform.Find("SurfaceEffects");
            if (surface != null) {
                surface.localPosition = new Vector3(0f, h.Draft - 0.55f, 0f);
            }
            ship.m_mastObject.transform.localPosition = new Vector3(0f, h.MastFloorY, h.MastZ);
            Transform hold = transform.Find(ShipPrefab.HoldPath);
            if (hold != null) {
                hold.localPosition = h.DeckCenter + Vector3.up * 0.5f;
            }

            roughDeck = new GameObject("sb_roughdeck") { layer = LayerMask.NameToLayer("vehicle") };
            roughDeck.transform.SetParent(transform, false);
            BoxCollider deck = roughDeck.AddComponent<BoxCollider>();
            deck.center = h.DeckCenter;
            deck.size = h.DeckSize;
        }

        // The boarding trigger reaches from the keel up to `top`, so it counts the crew wherever they stand.
        private void SizeOnboard(float top) {
            Transform onboard = transform.Find("OnboardTrigger");
            if (onboard != null) {
                float bottom = Header.DeckCenter.y - 0.3f;
                onboard.localPosition = new Vector3(0f, (bottom + top) * 0.5f, 0f);
                onboard.localScale = new Vector3(Header.Beam + 0.6f, top - bottom, Header.Length + 0.6f);
            }
        }

        // Moves the Karve's helm, its seat and its speed display together, so the helmsman sits at `seatY`.
        private void PlaceHelm(float seatY, float z) {
            Transform attach = transform.Find("interactive/control_attach");
            Transform controls = transform.Find("interactive/controlls");
            if (attach == null || controls == null) {
                return;
            }
            Vector3 shift = transform.TransformPoint(new Vector3(0f, seatY, z)) - attach.position;
            attach.position += shift;
            controls.position += shift;
            Transform gui = transform.Find("ControlGui");
            if (gui != null) {
                gui.position += shift;
            }
        }

        // The vanilla holdfast on the longship and Drakkar heads: aim at the bow's neck and carving to take hold
        // and hang on at the top of the bow. A player standing as near as the floor reaches can take hold. A
        // plain bow has nothing to hang on to.
        private void AddHoldFast(ShipModel model) {
            if (model.Bow == null || Ornaments.Of(model, true).Carved == false) {
                return;
            }
            Vector3 attach = Ornaments.HoldFast(model, out Vector3 center, out Vector3 size);
            Vector3 reach = new Vector3(0f, model.FloorAt(model.KeelMax), model.KeelMax);
            List<PartBuilder.Tread> treads = PartBuilder.EndTreads(model, true);
            if (treads.Count > 0) {
                PartBuilder.Tread last = treads[treads.Count - 1];
                reach = new Vector3(0f, last.Y, last.Z1);
            }
            GameObject go = new GameObject("sb_holdfast") { layer = LayerMask.NameToLayer("piece_nonsolid") };
            go.transform.SetParent(transform, false);
            go.transform.localPosition = center;
            go.AddComponent<BoxCollider>().size = size;
            Transform point = new GameObject("attach").transform;
            point.SetParent(go.transform, false);
            point.localPosition = attach - center;
            Chair chair = go.AddComponent<Chair>();
            chair.m_name = "$ship_holdfast";
            chair.m_attachAnimation = "attach_dragon";
            chair.m_attachPoint = point;
            chair.m_inShip = false;
            chair.m_useDistance = Mathf.Clamp((attach - reach).magnitude + 0.6f, 2f, 4.5f);
            chair.m_detachOffset = reach + Vector3.up * 0.1f - attach;
        }

        private void OnBlueprint(Blueprint blueprint) {
            if (this == null) {
                return;
            }
            WaitingForBlueprint = false;
            if (blueprint == null) {
                return;
            }
            Model = blueprint.ToModel();
            Build(Model);
        }

        private void Build(ShipModel model) {
            int vehicle = LayerMask.NameToLayer("vehicle");
            Dictionary<(MatKind, Color32, int), MeshData> combined = new Dictionary<(MatKind, Color32, int), MeshData>();
            List<BoxShape> boxes = new List<BoxShape>();
            List<BoxShape> barrels = new List<BoxShape>();
            foreach (PartRecord part in model.Parts) {
                PartGeometry g = PartBuilder.Build(model, part);
                if (part.Def.Role == PartRole.Sail) {
                    AddSail(model, part, g);
                    continue;
                }
                foreach (KeyValuePair<MatKind, MeshData> pair in g.Meshes.Where(m => m.Value.Empty == false)) {
                    (MatKind, Color32, int) key = (pair.Key, g.Tint(pair.Key), g.Level);
                    if (combined.TryGetValue(key, out MeshData into) == false) {
                        into = new MeshData();
                        combined[key] = into;
                    }
                    into.Append(pair.Value, Vector3.zero);
                }
                if (part.Def.Role == PartRole.Bow || part.Def.Role == PartRole.Stern || part.Def.Role == PartRole.Mast || part.Def.Role == PartRole.Helm) {
                    boxes.AddRange(g.Boxes.Where(b => b.BuildOnly == false));
                } else if (part.Def.Role == PartRole.Barrel) {
                    barrels.AddRange(g.Boxes);
                }
            }
            boxes.AddRange(HullBoxes(model));

            GameObject visual = new GameObject("sb_visual") { layer = vehicle };
            visual.transform.SetParent(transform, false);
            foreach (KeyValuePair<(MatKind kind, Color32 color, int level), MeshData> pair in combined) {
                Show(visual.transform, pair.Value, pair.Key.kind, pair.Key.color, pair.Key.level, $"sb_ship_{pair.Key.kind}");
            }

            AddWaterMask(model);

            GameObject colliders = new GameObject("sb_colliders") { layer = vehicle };
            colliders.transform.SetParent(transform, false);
            PartPrefabs.SetColliders(colliders.transform, boxes, Vector3.zero, false, vehicle);
            Container hold = transform.Find(ShipPrefab.HoldPath)?.GetComponent<Container>();
            foreach (BoxShape box in barrels) {
                GameObject barrel = new GameObject("sb_barrel") { layer = vehicle };
                barrel.transform.SetParent(colliders.transform, false);
                barrel.transform.localPosition = box.Center;
                barrel.transform.localRotation = box.Rotation;
                barrel.AddComponent<BoxCollider>().size = box.Size;
                barrel.AddComponent<HoldProxy>().Hold = hold;
            }
            AddHoldFast(model);
            PartRecord helm = model.Of(PartRole.Helm).FirstOrDefault();
            float seat = helm != null ? PartBuilder.HelmSeat(model, helm.Z) : Header.HelmSeatY;
            if (helm != null) {
                PlaceHelm(seat, helm.Z - model.Center);
            }
            float top = Mathf.Max(model.Top(model.KeelMin), model.Top(model.KeelMax));
            if (model.Bow != null) {
                top = Mathf.Max(top, HullMath.EndTop(model, true));
            }
            if (model.Stern != null) {
                top = Mathf.Max(top, HullMath.EndTop(model, false));
            }
            SizeOnboard(Mathf.Max(top + 0.5f, seat + 2.2f));
            Destroy(roughDeck);
            Logger.LogDebug($"Built a launched ship from {model.Parts.Count} pieces: {combined.Count} meshes, {boxes.Count + barrels.Count} colliders.");
        }

        private GameObject Show(Transform parent, MeshData data, MatKind kind, Color tint, int level, string name, Vector3 offset = default) {
            GameObject go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            Mesh mesh = data.ToMesh(name, offset);
            meshes.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = ShipMaterials.Get(kind, tint, level);
            return go;
        }

        private void AddWaterMask(ShipModel model) {
            if (ShipPrefab.WaterMask == null) {
                return;
            }
            GameObject go = new GameObject(MaskName) { layer = ShipPrefab.WaterMaskLayer };
            go.transform.SetParent(transform, false);
            Mesh mesh = PartBuilder.WaterMask(model).ToMesh(MaskName, Vector3.zero);
            meshes.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = ShipPrefab.WaterMask;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // A sail turns about its mast as the Karve's mast object does, as far as the masts beside it leave room
        // for, and furls up to its yard. Its braces are stretched from the yard's ends to the side every frame.
        private void AddSail(ShipModel model, PartRecord part, PartGeometry g) {
            Transform pivot = new GameObject("sb_sail") { layer = gameObject.layer }.transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = new Vector3(0f, 0f, part.Z);
            Vector3 toPivot = new Vector3(0f, 0f, -part.Z);
            foreach (KeyValuePair<MatKind, MeshData> pair in g.Meshes.Where(m => m.Key != MatKind.Sail && m.Key != MatKind.Rope && m.Value.Empty == false)) {
                Show(pivot, pair.Value, pair.Key, g.Tint(pair.Key), g.Level, $"sb_yard_{pair.Key}", toPivot);
            }
            PartRecord mast = model.MastAt(part.Z);
            Rig rig = new Rig { Pivot = pivot, Turn = mast != null ? Masts.Turn(model, mast) : 90f };
            sails.Add(rig);
            if (g.Meshes.TryGetValue(MatKind.Sail, out MeshData cloth) && cloth.Empty == false) {
                float top = cloth.Vertices.Max(v => v.y);
                rig.Cloth = new GameObject("sb_cloth") { layer = gameObject.layer }.transform;
                rig.Cloth.SetParent(pivot, false);
                rig.Cloth.localPosition = new Vector3(0f, top, 0f);
                Show(rig.Cloth, cloth, MatKind.Sail, g.Sail, g.Level, "sb_sailcloth", toPivot - new Vector3(0f, top, 0f));
            }
            foreach ((Vector3 yard, Vector3 side, float radius) brace in g.Braces) {
                MeshData unit = new MeshData();
                unit.Rod(Vector3.zero, Vector3.forward, brace.radius, 5);
                GameObject rope = Show(transform, unit, MatKind.Rope, g.Tint(MatKind.Rope), g.Level, "sb_brace");
                braces.Add(new Brace { Rope = rope.transform, Rig = rig, Yard = brace.yard + toPivot, Side = brace.side });
            }
        }

        private void LateUpdate() {
            if (sails.Count == 0) {
                return;
            }
            float target;
            switch (ship.GetSpeedSetting()) {
                case Ship.Speed.Full: target = 1f; break;
                case Ship.Speed.Half: target = 0.5f; break;
                default: target = 0f; break;
            }
            sailPosition = Mathf.MoveTowards(sailPosition, target, Time.deltaTime * 0.8f);
            // The Karve turns its mast object about the ship's own up, so in the ship's frame it is a turn about y.
            float turn = Mathf.DeltaAngle(0f, (Quaternion.Inverse(transform.rotation) * ship.m_mastObject.transform.rotation).eulerAngles.y);
            foreach (Rig rig in sails) {
                rig.Pivot.localRotation = Quaternion.Euler(0f, Mathf.Clamp(turn, -rig.Turn, rig.Turn), 0f);
                if (rig.Cloth != null) {
                    rig.Cloth.localScale = new Vector3(1f, Mathf.Lerp(0.04f, 1f, sailPosition), 1f);
                    rig.Cloth.gameObject.SetActive(sailPosition > 0.01f);
                }
            }
            foreach (Brace brace in braces) {
                Vector3 from = brace.Rig.Pivot.localPosition + brace.Rig.Pivot.localRotation * brace.Yard;
                Vector3 along = brace.Side - from;
                brace.Rope.localPosition = from;
                brace.Rope.localRotation = Quaternion.LookRotation(along);
                brace.Rope.localScale = new Vector3(1f, 1f, along.magnitude);
            }
        }

        // Colliders for the hull between the bow and stern, in a few long slices rather than one set per
        // piece, so even a ship of small pieces stays cheap to simulate.
        private static IEnumerable<BoxShape> HullBoxes(ShipModel model) {
            float keel = model.Keels.Max(k => k.Shape.KeelSize);
            float length = model.KeelMax - model.KeelMin;
            yield return new BoxShape { Center = new Vector3(0f, -keel * 0.5f, model.Mid), Size = new Vector3(keel, keel, length), Rotation = Quaternion.identity };

            int slices = Mathf.Clamp(Mathf.CeilToInt(length / 1.5f), 1, 12);
            float step = length / slices;
            int[] splits = { 0, 3, 6, HullMath.SectionPoints - 1 };
            Vector2[] ring = new Vector2[model.OutlinePoints];
            for (int s = 0; s < slices; s++) {
                float z0 = model.KeelMin + s * step;
                float z1 = z0 + step;
                float zc = (z0 + z1) * 0.5f;
                model.Outline(zc, ring);
                PartGeometry g = new PartGeometry();
                foreach (float sx in new[] { 1f, -1f }) {
                    if (Covers(model, PartRole.Hull, zc)) {
                        for (int c = 1; c < splits.Length; c++) {
                            g.SectionBox(new Vector2(ring[splits[c - 1]].x * sx, ring[splits[c - 1]].y), new Vector2(ring[splits[c]].x * sx, ring[splits[c]].y), z0, z1, 0.12f);
                        }
                    }
                    if (Covers(model, PartRole.Strake, zc)) {
                        Vector2 tip = ring[HullMath.SectionPoints - 1];
                        Vector2 top = ring[HullMath.SectionPoints];
                        g.SectionBox(new Vector2(tip.x * sx, tip.y), new Vector2(top.x * sx, top.y), z0, z1, 0.12f);
                    }
                }
                if (Covers(model, PartRole.Deck, zc)) {
                    PartBuilder.FloorBoxes(g, model, z0, z1, false);
                }
                if (Covers(model, PartRole.Rail, zc)) {
                    Vector2 top = ring[ring.Length - 1];
                    foreach (float sx in new[] { 1f, -1f }) {
                        g.Box(new Vector3(sx * top.x, top.y + 0.25f, zc), new Vector3(0.12f, 0.5f, step), Quaternion.identity);
                    }
                }
                foreach (BoxShape box in g.Boxes) {
                    yield return box;
                }
            }
        }

        private static bool Covers(ShipModel model, PartRole role, float z) => model.Of(role).Any(p => z >= p.ZMin - 0.01f && z <= p.ZMax + 0.01f);
    }
}
