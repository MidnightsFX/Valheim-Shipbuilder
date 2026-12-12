using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using Shipbuilder.modules.Tiers;
using Shipbuilder.modules.Transactions;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Shipbuilder.modules.Slipways {

    // Ships are built on a slipway as ordinary pieces inside its build box, along its centre line; the box's
    // +z end is the water end the ship is launched from. The slipway also acts as the drydock a ship is hauled
    // back onto, and as the crafting station every ship piece needs.
    internal sealed class Slipway : MonoBehaviour, Hoverable, Interactable {
        internal const string PrefabName = "SB_Slipway";
        internal const string GreatPrefabName = "SB_SlipwayGreat";
        internal const float LaunchHold = 1.2f;

        internal static readonly List<Slipway> Instances = new List<Slipway>();

        public float Length = 14f;
        public float Width = 8f;
        public float Height = 10f;
        public float KeelTop = 1.2f;

        private ZNetView nview;
        private string nameToken = "$sb_slipway";
        private readonly List<ShipPart> parts = new List<ShipPart>();
        private bool dirty = true;
        private float holdStart = -1f;
        private bool launchSent;

        internal ShipModel Model { get; private set; }
        internal ShipStats Stats { get; private set; }
        internal int Version { get; private set; }
        internal IReadOnlyList<ShipPart> Parts => parts;
        internal ZDOID Id => nview != null && nview.IsValid() ? nview.GetZDO().m_uid : ZDOID.None;

        internal ShipModel Current {
            get {
                if (dirty || Model == null) {
                    Rebuild();
                }
                return Model;
            }
        }

        static Slipway() {
            TierRegistry.Changed += () => {
                foreach (Slipway slipway in Instances) {
                    slipway.dirty = true;
                }
            };
        }

        private void Awake() {
            nview = GetComponent<ZNetView>();
            if (nview == null || nview.GetZDO() == null) {
                enabled = false;
                return;
            }
            Instances.Add(this);
            nameToken = GetComponent<Piece>()?.m_name ?? nameToken;
        }

        private void Start() {
            if (enabled == false) {
                return;
            }
            foreach (ShipPart part in ShipPart.Instances) {
                if (part.Slipway == null && Contains(part.transform.position, 0.05f)) {
                    Add(part);
                }
            }
        }

        private void OnDestroy() {
            Instances.Remove(this);
            foreach (ShipPart part in parts) {
                if (part != null) {
                    part.Slipway = null;
                }
            }
            parts.Clear();
        }

        internal static Slipway At(Vector3 world) => Instances.FirstOrDefault(s => s.Contains(world, 0.05f));

        internal void Add(ShipPart part) {
            if (parts.Contains(part) == false) {
                parts.Add(part);
                part.Slipway = this;
                dirty = true;
            }
        }

        internal void Remove(ShipPart part) {
            parts.Remove(part);
            dirty = true;
        }

        internal void MarkChanged() => dirty = true;

        internal bool Contains(Vector3 world, float margin = 0f) {
            Vector3 local = transform.InverseTransformPoint(world);
            return Mathf.Abs(local.x) <= Width * 0.5f + margin && local.y >= -margin && local.y <= Height + margin
                && Mathf.Abs(local.z) <= Length * 0.5f + margin;
        }

        internal float LocalZ(Vector3 world) => transform.InverseTransformPoint(world).z;

        internal float LocalX(Vector3 world) => transform.InverseTransformPoint(world).x;

        internal Vector3 Anchor(float z, float x = 0f) => transform.TransformPoint(x, KeelTop, z);

        private void LateUpdate() {
            if (dirty) {
                Rebuild();
            }
        }

        internal void Rebuild() {
            dirty = false;
            Version++;
            parts.RemoveAll(p => p == null);
            Model = new ShipModel(parts.Select(Record));
            Stats = ShipStats.Compute(Model, ValConfig.MaxPartsPerShip.Value);
            foreach (PartRecord record in Model.Parts) {
                ((ShipPart)record.Owner).Show(PartBuilder.Build(Model, record), new Vector3(record.X, 0f, record.Z), colliders: true);
            }
        }

        private PartRecord Record(ShipPart part) {
            return new PartRecord {
                Def = part.Def,
                Shape = part.Def.Shape,
                X = part.Def.FreeX ? LocalX(part.transform.position) : 0f,
                Z = LocalZ(part.transform.position),
                Owner = part,
                HealthFraction = part.HealthFraction,
                Creator = part.Creator,
                CreatorIndex = part.CreatorIndex,
                Look = part.Look,
            };
        }

        // The ship's pieces as the model sees them, plus one more that is not built yet.
        internal ShipModel ModelWith(PartDef def, float x, float z, out PartRecord added) {
            added = new PartRecord { Def = def, Shape = def.Shape, X = x, Z = z };
            return new ShipModel(Current.Parts.Concat(new[] { added }));
        }

        public string GetHoverName() => Localization.instance.Localize(nameToken);

        public float GetHoverOffset() => 0f;

        public string GetHoverText() => HoverText(true);

        // A piece that uses the keys itself, as a shield row does, shows the stats without the slipway's keys.
        internal string HoverText(bool keys) {
            ShipModel model = Current;
            StringBuilder text = new StringBuilder(nameToken);
            if (model.Parts.Count == 0) {
                text.Append("\n$sb_hover_empty");
            } else {
                ShipStats s = Stats;
                text.Append($"\n$sb_stat_length {s.Length:0.0} / {s.LimitLength:0.#} m   $sb_stat_beam {s.Beam:0.0} / {s.LimitBeam:0.#} m");
                text.Append($"\n$sb_stat_pieces {s.Parts} / {s.PartLimit}   $sb_stat_health {s.MaxHealth:0}");
                if (s.Capacity > 0f) {
                    text.Append($"\n$sb_stat_load {Mathf.RoundToInt(100f * s.Weight / s.Capacity)}%   $sb_stat_draft {s.Draft:0.00} m");
                }
                if (s.MastCount > 0 || s.SailArea > 0f) {
                    text.Append($"\n$sb_stat_masts {s.MastCount} / {s.MastsAllowed}   $sb_stat_sail {s.SailArea:0.#} m²");
                }
                if (s.HoldRows > 0) {
                    text.Append($"\n$sb_stat_hold {s.HoldSlots} $sb_stat_slots   $sb_stat_barrels {s.Barrels} / {s.MaxBarrels}   $sb_stat_crates {s.Crates} / {s.MaxCrates}");
                }
                if (s.TurretsAllowed > 0) {
                    text.Append($"\n$sb_stat_turrets {s.TurretCount} / {s.TurretsAllowed}");
                }
                if (s.OarPairs > 0) {
                    text.Append($"\n$sb_stat_oars {s.OarPairs}   $sb_stat_rowing x{s.RowingSpeed:0.0}");
                }
                if (s.AshlandsReady) {
                    text.Append("\n$sb_stat_ashlands");
                }
                text.Append(CeramicHull.HoverText(model));
                foreach (string problem in s.Problems.Take(3)) {
                    text.Append($"\n<color=#E8A33C>{problem}</color>");
                }
                if (s.CanLaunch && keys) {
                    text.Append("\n[<color=yellow><b>$sb_key_hold $KEY_Use</b></color>] $sb_launch");
                }
            }
            if (keys) {
                text.Append("\n[<color=yellow><b>$KEY_AltPlace + $KEY_Use</b></color>] $sb_haulout");
            }
            return Localization.instance.Localize(text.ToString());
        }

        public bool Interact(Humanoid user, bool hold, bool alt) {
            if (user != Player.m_localPlayer) {
                return false;
            }
            if (alt) {
                if (hold == false) {
                    ShipTransactions.RequestHaulOut(this);
                }
                return false;
            }
            if (hold == false) {
                holdStart = Time.time;
                launchSent = false;
                if (Stats != null && Stats.CanLaunch) {
                    user.Message(MessageHud.MessageType.Center, "$sb_msg_holdtolaunch");
                } else if (Stats != null && Stats.Problems.Count > 0) {
                    user.Message(MessageHud.MessageType.Center, Stats.Problems[0]);
                }
                return false;
            }
            if (launchSent == false && holdStart > 0f && Time.time - holdStart >= LaunchHold) {
                launchSent = true;
                ShipTransactions.RequestLaunch(this);
            }
            return false;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => CeramicHull.IsPlate(item) && CeramicHull.Plate(this, user);
    }
}
