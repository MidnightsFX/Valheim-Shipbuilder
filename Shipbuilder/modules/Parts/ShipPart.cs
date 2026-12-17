using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Slipways;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Parts {

    // On every ship piece. A piece's shape depends on its neighbours (a hull plank follows the ribs on either
    // side of it), so the slipway it stands on rebuilds its meshes and colliders whenever the ship changes.
    // Looking at any piece of a ship on a slipway shows the slipway's stats and launches from there; a barrel
    // or crate opens as the chest it is, on a slipway or on land, a shield row changes its shields' look, a sail or
    // the mast it hangs on changes the sail's, a lantern when it is lit, and a ladder climbs aboard.
    internal sealed class ShipPart : MonoBehaviour, Hoverable, Interactable {
        internal static readonly List<ShipPart> Instances = new List<ShipPart>();
        internal const string LookKey = "sb_look";

        internal PartDef Def;
        internal Slipway Slipway;

        private ZNetView nview;
        private WearNTear wear;
        private Container container;
        private bool live;
        private readonly Dictionary<MatKind, MeshFilter> filters = new Dictionary<MatKind, MeshFilter>();
        private readonly List<Mesh> owned = new List<Mesh>();
        private Transform colliderRoot;
        private Transform lightPivot;
        private Transform demister;
        private Transform shields;
        private Transform siege;
        private Transform oars;
        private int shownLook;
        // A ladder's climb, in the piece's own frame.
        private ClimbSpot? climb;
        private List<BoxShape> shownBoxes;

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

        internal int Look => live && nview.IsValid() ? nview.GetZDO().GetInt(LookKey) : 0;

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
            lightPivot = transform.Find(LightSources.LightName);
            demister = transform.Find(LightSources.DemisterName);
            shields = transform.Find(PartPrefabs.ShieldRoot);
            siege = transform.Find(SiegeLooks.RootName);
            oars = transform.Find(PartPrefabs.OarRoot);
            live = Def != null && nview != null && nview.GetZDO() != null;
            if (live) {
                Instances.Add(this);
                shownLook = Look;
                ShowPlates();
            }
        }

        private bool Styled => shields != null || Def.Role == PartRole.Sail;

        // The sail this piece is or, for a mast, carries: a big ship's sail hangs well out of reach of the deck.
        private ShipPart Sail {
            get {
                if (Def.Role != PartRole.Mast) {
                    return Def.Role == PartRole.Sail ? this : null;
                }
                return Instances.FirstOrDefault(p => p.Def.Role == PartRole.Sail && p.Slipway == Slipway && Utils.DistanceXZ(p.transform.position, transform.position) < 0.1f);
            }
        }

        // A player, this one or another, may change a shield row's or a sail's look or plate the planking; the
        // slipway then shows the new one.
        private void Update() {
            if (live && (Styled || CeramicHull.Takes(Def.Role)) && Look != shownLook) {
                shownLook = Look;
                ShowPlates();
                Slipway?.MarkChanged();
            }
        }

        // A plated piece taken down with the hammer gives its plates back too.
        private void ShowPlates() {
            if (CeramicHull.On(Def, Look) && TryGetComponent(out Piece piece)) {
                piece.m_resources = PartPrefabs.Requirements(PartPrefabs.Recipe(Def, Look));
            }
        }

        internal void SetLook(int look) {
            nview.ClaimOwnership();
            nview.GetZDO().Set(LookKey, look);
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
        // a barrel or crate that point moved across to where it stands.
        internal void Show(PartGeometry geometry, Vector3 origin, bool colliders) {
            foreach (Mesh mesh in owned) {
                Destroy(mesh);
            }
            owned.Clear();
            geometry.Close();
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
            if (shields != null) {
                ShieldLooks.Show(shields, geometry.Shields, geometry.Look, Def.TierLevel, offset, gameObject.layer);
            }
            if (oars != null) {
                ShowOars(oars, geometry, offset);
            }
            climb = geometry.Climb?.Moved(offset);
            if (siege != null && geometry.Turret is TurretSpot turret) {
                SiegeLooks.Place(siege, turret.Moved(offset));
            } else if (siege != null && geometry.Catapult is CatapultSpot catapult) {
                SiegeLooks.Place(siege, catapult.Moved(offset));
            }
            if (geometry.Lights.Count > 0) {
                if (lightPivot != null) {
                    lightPivot.localPosition = geometry.Lights[0].At + offset;
                }
                if (demister != null) {
                    demister.localPosition = geometry.Lights[0].At + offset;
                }
            }
            if (colliders && colliderRoot != null && SameBoxes(geometry.Boxes) == false) {
                PartPrefabs.SetColliders(colliderRoot, geometry.Boxes, offset, includeBuildOnly: true, LayerMask.NameToLayer("piece"));
                shownBoxes = new List<BoxShape>(geometry.Boxes);
            }
        }

        // A pair of oars as they trail at rest, each an object of its own under `root`.
        internal static void ShowOars(Transform root, PartGeometry geometry, Vector3 offset) {
            for (int i = root.childCount; i < geometry.Oars.Count; i++) {
                Transform oar = new GameObject("oar", typeof(MeshFilter), typeof(MeshRenderer)) { layer = root.gameObject.layer }.transform;
                oar.SetParent(root, false);
            }
            for (int i = 0; i < root.childCount; i++) {
                Transform oar = root.GetChild(i);
                oar.gameObject.SetActive(i < geometry.Oars.Count);
                if (i < geometry.Oars.Count) {
                    OarSpot spot = geometry.Oars[i];
                    oar.localPosition = spot.Pivot + offset;
                    oar.localRotation = spot.Turn(spot.Trail, spot.Clear);
                    oar.GetComponent<MeshFilter>().sharedMesh = Oars.Shared(spot);
                    oar.GetComponent<MeshRenderer>().sharedMaterial = ShipMaterials.Get(MatKind.Dark, geometry);
                }
            }
        }

        public string GetHoverText() {
            if (live && container != null) {
                return container.GetHoverText();
            }
            if (live && Slipway != null && shields != null) {
                return Slipway.HoverText(false) + Localization.instance.Localize($"\n{ShieldLooks.Describe(Look, Def.TierLevel)}"
                    + "\n[<color=yellow><b>$KEY_Use</b></color>] $sb_shield_next   [<color=yellow><b>$KEY_AltPlace + $KEY_Use</b></color>] $sb_shield_recolour");
            }
            if (live && Slipway != null && Sail is ShipPart sail) {
                return Slipway.HoverText(false) + Localization.instance.Localize($"\n{SailLooks.Describe(sail.Look)}"
                    + "\n[<color=yellow><b>$KEY_Use</b></color>] $sb_sail_next   [<color=yellow><b>$KEY_AltPlace + $KEY_Use</b></color>] $sb_sail_recolour");
            }
            if (live && Slipway != null && climb != null) {
                return Slipway.HoverText(false) + Localization.instance.Localize(Ladders.HoverText(InReach(Player.m_localPlayer)));
            }
            if (live && Slipway != null && Def.Role == PartRole.Lantern) {
                return Slipway.HoverText(false) + Localization.instance.Localize(Lamps.HoverText(Lamps.Of(Look)));
            }
            return live && Slipway != null ? Slipway.GetHoverText() : "";
        }

        private bool InReach(Humanoid user) =>
            user != null && climb is ClimbSpot c && Ladders.InReach(user.transform.position, c.Path.Select(transform.TransformPoint).ToList());

        public string GetHoverName() => Def != null ? Localization.instance.Localize(Def.NameToken) : "";

        public float GetHoverOffset() => 0f;

        public bool Interact(Humanoid user, bool hold, bool alt) {
            if (live && container != null) {
                return container.Interact(user, hold, alt);
            }
            if (live && Slipway != null && (shields != null ? this : Sail) is ShipPart styled) {
                return hold == false && styled.Restyle(alt);
            }
            if (live && Slipway != null && climb is ClimbSpot c) {
                if (hold || alt || InReach(user) == false) {
                    return false;
                }
                Ladders.Climb(user, transform.TransformPoint(c.Deck), transform.TransformDirection(c.Facing));
                return true;
            }
            if (live && Slipway != null && Def.Role == PartRole.Lantern) {
                if (hold || alt || PrivateArea.CheckAccess(transform.position) == false) {
                    return false;
                }
                SetLook(Lamps.Next(Look));
                return true;
            }
            return live && Slipway != null && Slipway.Interact(user, hold, alt);
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => live && Slipway != null && CeramicHull.IsPlate(item) && CeramicHull.Plate(Slipway, user);

        private bool Restyle(bool colour) {
            if (PrivateArea.CheckAccess(transform.position) == false || (shields != null && ShieldLooks.Ready == false)) {
                return false;
            }
            SetLook(shields != null ? ShieldLooks.Next(Look, Def.TierLevel, colour) : SailLooks.Next(Look, colour));
            return true;
        }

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
