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
        // The meshes of this ship alone; the rest belong to its shape.
        private readonly List<Mesh> meshes = new List<Mesh>();
        private ShipShape shape;
        internal readonly List<LiveSail> Sails = new List<LiveSail>();
        internal readonly List<LiveOars> Oars = new List<LiveOars>();
        private ShipRamps docking;
        private readonly List<Brace> braces = new List<Brace>();
        private float sailPosition;

        internal ShipRamps Docking => docking ??= GetComponent<ShipRamps>();

        // A unit rope from a point on a yard, in its pivot's frame, to the side, in the ship's.
        private sealed class Brace {
            public Transform Rope;
            public LiveSail Sail;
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
            private static bool Prefix(Ship __instance) => __instance.TryGetComponent(out BakedShip baked) == false || (baked.Sliding == false && baked.Docking.Moored == false);
        }

        private void OnDestroy() {
            Instances.Remove(this);
            foreach (Mesh mesh in meshes) {
                Destroy(mesh);
            }
            shape?.Release();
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
            shape = ShipShape.Take(BlueprintHash, model);
            foreach ((PartRecord part, PartGeometry geometry) in shape.Sails) {
                AddSail(model, part, geometry);
            }

            GameObject visual = new GameObject("sb_visual") { layer = vehicle };
            visual.transform.SetParent(transform, false);
            Transform lanterns = new GameObject("sb_lanterns") { layer = vehicle }.transform;
            lanterns.SetParent(transform, false);
            foreach (ShipShape.Part part in shape.Parts) {
                GameObject shown = Show(visual.transform, part.Mesh, part.Kind, part.Color, part.Level, $"sb_ship_{part.Kind}");
                if (part.Light) {
                    shown.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            foreach (LightPoint light in shape.Lights) {
                LightSources.AddLight(visual.transform, light.Wisp, light.At);
                if (light.Wisp) {
                    LightSources.AddDemister(visual.transform, light.At);
                }
            }
            AddLamps(lanterns, shape);
            foreach ((Mesh mesh, Material[] materials) in shape.Shields) {
                GameObject rows = new GameObject("sb_shields") { layer = vehicle };
                rows.transform.SetParent(visual.transform, false);
                rows.AddComponent<MeshFilter>().sharedMesh = mesh;
                rows.AddComponent<MeshRenderer>().sharedMaterials = materials;
            }
            foreach ((List<ShieldSpot> spots, int look, int level) in shape.LooseShields) {
                Transform row = new GameObject("sb_shields") { layer = vehicle }.transform;
                row.SetParent(visual.transform, false);
                ShieldLooks.Show(row, spots, look, level, Vector3.zero, vehicle);
            }

            AddWaterMask(model);

            GameObject colliders = new GameObject("sb_colliders") { layer = vehicle };
            colliders.transform.SetParent(transform, false);
            PartPrefabs.SetColliders(colliders.transform, shape.Boxes, Vector3.zero, false, vehicle);
            Container hold = transform.Find(ShipPrefab.HoldPath)?.GetComponent<Container>();
            foreach (BoxShape box in shape.Stores) {
                GameObject store = new GameObject("sb_store") { layer = vehicle };
                store.transform.SetParent(colliders.transform, false);
                store.transform.localPosition = box.Center;
                store.transform.localRotation = box.Rotation;
                store.AddComponent<BoxCollider>().size = box.Size;
                store.AddComponent<HoldProxy>().Hold = hold;
            }
            foreach (ClimbSpot climb in shape.Climbs) {
                GameObject ladder = new GameObject("sb_ladder") { layer = vehicle };
                ladder.transform.SetParent(colliders.transform, false);
                (Vector3 center, Vector3 size, Quaternion rotation) = Ladders.Bounds(climb.Path);
                ladder.transform.localPosition = center;
                ladder.transform.localRotation = rotation;
                ladder.AddComponent<BoxCollider>().size = size;
                ladder.AddComponent<ShipLadder>().Climb = climb;
            }
            foreach ((int level, Color color, List<OarSpot> spots, Mesh mesh) in shape.Oars) {
                Oars.Add(new LiveOars(visual.transform, spots, mesh, ShipMaterials.Get(MatKind.Dark, color, level), new Vector3(Header.Beam + 13f, Header.Depth + 8f, Header.Length)));
            }
            foreach ((OarSpot spot, BoxShape box) in shape.Benches) {
                AddBench(colliders.transform, spot, box);
            }
            foreach ((RampSpot spot, List<ShipShape.Part>[] leaves) in shape.Ramps) {
                AddRamp(visual.transform, spot, leaves);
            }
            ShipHitches hitches = GetComponent<ShipHitches>();
            foreach ((Vector3 head, BoxShape box) in shape.Hitches) {
                GameObject post = new GameObject("sb_hitch") { layer = vehicle };
                post.transform.SetParent(colliders.transform, false);
                post.transform.localPosition = box.Center;
                post.AddComponent<BoxCollider>().size = box.Size;
                HitchPost hitch = post.AddComponent<HitchPost>();
                hitch.Owner = hitches;
                hitch.Index = hitches.Add(head);
            }
            ShipGuns guns = GetComponent<ShipGuns>();
            foreach (TurretSpot turret in shape.Turrets) {
                guns.AddTurret(visual.transform, turret, colliders.transform);
            }
            if (shape.Catapult is CatapultSpot sling) {
                guns.AddCatapult(visual.transform, sling, colliders.transform);
            }
            AddHoldFast(model);
            PartRecord helm = model.Of(PartRole.Helm).FirstOrDefault();
            float seat = helm != null ? Helms.Seat(model, helm.Z) : Header.HelmSeatY;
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
            Logger.LogDebug($"Built a launched ship from {model.Parts.Count} pieces: {shape.Parts.Count} meshes, {shape.Boxes.Count + shape.Stores.Count} colliders.");
        }

        // Each leaf hangs from the last at its joint and is solid to walk on. The first is the ship's side while it is
        // up, so it is as thick as the side.
        private void AddRamp(Transform parent, RampSpot spot, List<ShipShape.Part>[] leaves) {
            const float side = 0.12f;
            Transform[] pivots = new Transform[leaves.Length];
            GameObject[] solid = new GameObject[leaves.Length];
            for (int k = 0; k < leaves.Length; k++) {
                pivots[k] = new GameObject("sb_ramp") { layer = parent.gameObject.layer }.transform;
                pivots[k].SetParent(k == 0 ? parent : pivots[k - 1], false);
                pivots[k].localPosition = spot.Joint(k) - (k == 0 ? Vector3.zero : spot.Joint(k - 1));
                foreach (ShipShape.Part part in leaves[k]) {
                    Show(pivots[k], part.Mesh, part.Kind, part.Color, part.Level, part.Mesh.name);
                }
                (float tread, float under) = Ramps.Depths(k);
                solid[k] = new GameObject("sb_ramp_leaf") { layer = parent.gameObject.layer };
                solid[k].transform.SetParent(pivots[k], false);
                solid[k].transform.localPosition = spot.At(0f, spot.Leaf * 0.5f, k == 0 ? -side * 0.5f : (tread + under) * 0.5f) - spot.Joint(k);
                solid[k].transform.localRotation = Ramps.LeafTurn(spot);
                solid[k].AddComponent<BoxCollider>().size = Ramps.LeafSize(spot, k == 0 ? side : Ramps.Thickness);
            }
            Vector3 corner = spot.At(0f, spot.Leaf - 0.06f, 0.02f) - spot.Hinge;
            ShipRamps ramps = Docking;
            ramps.Add(spot, pivots, new[] { -1f, 1f }.Select(s => (ShipHitchRope.Make(parent), spot.At(s * (spot.Width * 0.5f + 0.02f), spot.Leaf - 0.06f, 0.06f), corner + spot.Along * (s * (spot.Width * 0.5f - 0.04f)))).ToArray());
            foreach (GameObject leaf in solid) {
                leaf.AddComponent<RampControl>().Init(ramps, ramps.Ramps[ramps.Ramps.Count - 1]);
            }
        }

        // Each lantern's flame and light, lit as it is set, and a box to switch it by. The box is on a layer the crew
        // walks through, as the holdfast's is, since lanterns hang where people walk.
        private void AddLamps(Transform lanterns, ShipShape shape) {
            if (shape.Lamps.Count == 0) {
                return;
            }
            ShipLamps lamps = GetComponent<ShipLamps>();
            NightLight lighting = lanterns.gameObject.AddComponent<NightLight>();
            lighting.Mode = lamps.Mode;
            int layer = LayerMask.NameToLayer("piece_nonsolid");
            foreach ((LightPoint light, ShipShape.Part flame, int look, string name) in shape.Lamps) {
                Transform lamp = new GameObject("sb_lamp") { layer = lanterns.gameObject.layer }.transform;
                lamp.SetParent(lanterns, false);
                Show(lamp, flame.Mesh, flame.Kind, flame.Color, flame.Level, "sb_ship_Flame").GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                LightSources.AddLight(lamp, false, light.At);
                lighting.Add(lamp);
                GameObject box = new GameObject("sb_lamp_switch") { layer = layer };
                box.transform.SetParent(lamp, false);
                box.transform.localPosition = light.At;
                box.AddComponent<BoxCollider>().size = light.Size;
                LampSwitch control = box.AddComponent<LampSwitch>();
                control.Ship = lamps;
                control.Name = name;
                control.Index = lamps.Add(look);
            }
        }

        // A rower's bench, which the crew sits on as on the game's own boats.
        private static void AddBench(Transform parent, OarSpot spot, BoxShape box) {
            GameObject go = new GameObject("sb_bench") { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = box.Center;
            go.AddComponent<BoxCollider>().size = box.Size;
            Transform point = new GameObject("attach").transform;
            point.SetParent(go.transform, false);
            // Seated, a player's feet are this far below what they sit on.
            point.localPosition = spot.Seat - Vector3.up * 0.53f - box.Center;
            point.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Chair chair = go.AddComponent<Chair>();
            chair.m_name = "$sb_oarbench";
            chair.m_attachAnimation = "attach_sitship";
            chair.m_attachPoint = point;
            chair.m_inShip = true;
            chair.m_useDistance = 2.6f;
            chair.m_detachOffset = new Vector3(0f, 0.7f, 0f);
        }

        private Mesh Own(MeshData data, string name, Vector3 offset = default) {
            Mesh mesh = data.ToMesh(name, offset);
            meshes.Add(mesh);
            return mesh;
        }

        private static GameObject Show(Transform parent, Mesh mesh, MatKind kind, Color tint, int level, string name) {
            GameObject go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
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
            go.AddComponent<MeshFilter>().sharedMesh = Own(PartBuilder.WaterMask(model), MaskName);
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = ShipPrefab.WaterMask;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // A sail turns with its yard, whose braces are stretched from its ends to the side every frame.
        private void AddSail(ShipModel model, PartRecord part, PartGeometry g) {
            Transform pivot = new GameObject("sb_sail") { layer = gameObject.layer }.transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = new Vector3(0f, 0f, part.Z);
            Vector3 toPivot = new Vector3(0f, 0f, -part.Z);
            PartRecord mast = model.MastAt(part.Z);
            LiveSail sail = new LiveSail(pivot, mast != null ? Masts.Turn(model, mast) : 90f, g.Cloth);
            Sails.Add(sail);
            foreach (KeyValuePair<MatKind, MeshData> pair in g.Meshes.Where(m => m.Key != MatKind.Rope && m.Value.Empty == false)) {
                string name = $"sb_sail_{pair.Key}";
                Mesh mesh = Own(pair.Value, name, toPivot);
                GameObject shown = Show(pivot, mesh, pair.Key, g.Tint(pair.Key), g.Level, name);
                int cloth = System.Array.IndexOf(SailCloth.Kinds, pair.Key);
                if (cloth >= 0) {
                    sail.Add(cloth, mesh, shown.GetComponent<Renderer>());
                }
            }
            sail.Show();
            foreach ((Vector3 yard, Vector3 side, float radius) brace in g.Braces) {
                MeshData unit = new MeshData();
                unit.Rod(Vector3.zero, Vector3.forward, brace.radius, 5);
                GameObject rope = Show(transform, Own(unit, "sb_brace"), MatKind.Rope, g.Tint(MatKind.Rope), g.Level, "sb_brace");
                braces.Add(new Brace { Rope = rope.transform, Sail = sail, Yard = brace.yard + toPivot, Side = brace.side });
            }
        }

        private void LateUpdate() {
            foreach (LiveOars oars in Oars) {
                oars.Update(ship.GetSpeedSetting(), Docking.Ramps, Time.deltaTime);
            }
            if (Sails.Count == 0) {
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
            Vector3 wind = EnvMan.instance.GetWindDir();
            float strength = EnvMan.instance.GetWindIntensity();
            float drive = ship.GetWindAngleFactor();
            foreach (LiveSail sail in Sails) {
                sail.Update(turn, sailPosition, drive, wind, strength, Time.deltaTime);
            }
            foreach (Brace brace in braces) {
                Vector3 from = brace.Sail.Pivot.localPosition + brace.Sail.Pivot.localRotation * brace.Yard;
                Vector3 along = brace.Side - from;
                brace.Rope.localPosition = from;
                brace.Rope.localRotation = Quaternion.LookRotation(along);
                brace.Rope.localScale = new Vector3(1f, 1f, along.magnitude);
            }
        }
    }
}
