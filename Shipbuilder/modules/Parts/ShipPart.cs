using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Slipways;
using System.Collections.Generic;
using UnityEngine;

namespace Shipbuilder.modules.Parts {

    // On every ship piece. A piece's shape depends on its neighbours (a hull plank follows the ribs on either
    // side of it), so the slipway it stands on rebuilds its meshes and colliders whenever the ship changes.
    // Looking at any piece of a ship on a slipway shows the slipway's stats and launches from there; a barrel
    // opens as the chest it is, on a slipway or on land.
    internal sealed class ShipPart : MonoBehaviour, Hoverable, Interactable {
        internal static readonly List<ShipPart> Instances = new List<ShipPart>();

        internal PartDef Def;
        internal Slipway Slipway;

        private ZNetView nview;
        private WearNTear wear;
        private Container container;
        private bool live;
        private readonly Dictionary<MatKind, MeshFilter> filters = new Dictionary<MatKind, MeshFilter>();
        private readonly List<Mesh> owned = new List<Mesh>();
        private Transform colliderRoot;
        private List<BoxShape> shownBoxes;

        internal bool IsGhost => live == false;

        internal float HealthFraction {
            get {
                if (live == false || wear == null || nview.IsValid() == false) {
                    return 1f;
                }
                return Mathf.Clamp01(nview.GetZDO().GetFloat(ZDOVars.s_health, wear.m_health) / wear.m_health);
            }
        }

        internal long Creator => live && nview.IsValid() ? nview.GetZDO().GetLong(ZDOVars.s_creator) : 0L;
        internal int CreatorIndex => live && nview.IsValid() ? nview.GetZDO().GetInt(ZDOVars.s_creatorIndex, -1) : -1;

        private void Awake() {
            Def = PartCatalog.Get(Utils.GetPrefabName(gameObject));
            nview = GetComponent<ZNetView>();
            wear = GetComponent<WearNTear>();
            container = GetComponent<Container>();
            foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>(true)) {
                if (filter.name.StartsWith(PartPrefabs.MeshPrefix) && System.Enum.TryParse(filter.name.Substring(PartPrefabs.MeshPrefix.Length), out MatKind kind)) {
                    filters[kind] = filter;
                }
            }
            colliderRoot = transform.Find(PartPrefabs.ColliderRoot);
            live = Def != null && nview != null && nview.GetZDO() != null;
            if (live) {
                Instances.Add(this);
            }
        }

        private void Start() {
            if (live) {
                Slipway.At(transform.position)?.Add(this);
            }
        }

        private void OnDestroy() {
            if (live) {
                Instances.Remove(this);
                Slipway?.Remove(this);
            }
            foreach (Mesh mesh in owned) {
                Destroy(mesh);
            }
        }

        // `origin` is where the piece's own origin sits in the geometry's frame: its point on the keel line, or for
        // a barrel that point moved across to where the barrel stands.
        internal void Show(PartGeometry geometry, Vector3 origin, bool colliders) {
            foreach (Mesh mesh in owned) {
                Destroy(mesh);
            }
            owned.Clear();
            Vector3 offset = -origin;
            foreach (KeyValuePair<MatKind, MeshFilter> pair in filters) {
                Mesh mesh = geometry.Meshes.TryGetValue(pair.Key, out MeshData data) && data.Empty == false
                    ? data.ToMesh($"{Def.PrefabName}_{pair.Key}", offset)
                    : new Mesh();
                owned.Add(mesh);
                pair.Value.sharedMesh = mesh;
                if (live) {
                    pair.Value.GetComponent<MeshRenderer>().sharedMaterial = ShipMaterials.Get(pair.Key, geometry);
                }
            }
            if (colliders && colliderRoot != null && SameBoxes(geometry.Boxes) == false) {
                PartPrefabs.SetColliders(colliderRoot, geometry.Boxes, offset, includeBuildOnly: true, LayerMask.NameToLayer("piece"));
                shownBoxes = new List<BoxShape>(geometry.Boxes);
            }
        }

        public string GetHoverText() {
            if (live && container != null) {
                return container.GetHoverText();
            }
            return live && Slipway != null ? Slipway.GetHoverText() : "";
        }

        public string GetHoverName() => Def != null ? Localization.instance.Localize(Def.NameToken) : "";

        public float GetHoverOffset() => 0f;

        public bool Interact(Humanoid user, bool hold, bool alt) {
            if (live && container != null) {
                return container.Interact(user, hold, alt);
            }
            return live && Slipway != null && Slipway.Interact(user, hold, alt);
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;

        private bool SameBoxes(List<BoxShape> boxes) {
            if (shownBoxes == null || shownBoxes.Count != boxes.Count) {
                return false;
            }
            for (int i = 0; i < boxes.Count; i++) {
                if ((boxes[i].Center - shownBoxes[i].Center).sqrMagnitude > 1e-6f || (boxes[i].Size - shownBoxes[i].Size).sqrMagnitude > 1e-6f
                    || Quaternion.Angle(boxes[i].Rotation, shownBoxes[i].Rotation) > 0.1f) {
                    return false;
                }
            }
            return true;
        }
    }
}
