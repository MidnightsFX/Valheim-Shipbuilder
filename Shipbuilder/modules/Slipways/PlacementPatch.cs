using HarmonyLib;
using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using Shipbuilder.modules.Ships;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Slipways {

    // Ship pieces only go on a slipway's centre line, at the joints and ends the ship already has, and the
    // preview shows each piece in the shape it will take there. Barrels go anywhere on the deck, and off the
    // slipways are ordinary chests. Anything else is kept out of a slipway's build box.
    [HarmonyPatch]
    internal static class PlacementPatch {
        private const float Grid = 0.25f;
        private const float AimRange = 14f;

        // Why the piece being placed cannot go where it is aimed, when that is our rule.
        private static string reason;
        private static (GameObject ghost, Slipway slipway, float x, float z, int version) shown;

        [HarmonyPatch(typeof(Player), nameof(Player.UpdatePlacementGhost)), HarmonyPostfix]
        private static void UpdateGhost(Player __instance, bool flashGuardStone) {
            reason = null;
            GameObject ghost = __instance.m_placementGhost;
            if (ghost == null) {
                return;
            }
            ShipPart part = ghost.GetComponent<ShipPart>();
            if (part == null || part.Def == null) {
                if (ghost.activeSelf && ghost.GetComponent<Slipway>() == null && Slipway.At(ghost.transform.position) != null) {
                    Refuse(__instance, "$sb_msg_keepclear");
                }
                return;
            }
            if (part.Def.OnDeck) {
                UpdateDeckGhost(__instance, ghost, part, flashGuardStone);
                return;
            }

            Slipway slipway = Aim(__instance, out float raw);
            if (slipway == null) {
                Refuse(__instance, "$sb_msg_needslipway");
                return;
            }
            float? snapped = Snap(slipway, part.Def, raw, out string why);
            float z = snapped ?? Mathf.Clamp(raw, -slipway.Length * 0.5f, slipway.Length * 0.5f);
            ghost.SetActive(true);
            Preview(__instance, ghost, part, slipway, 0f, z);
            if (snapped == null) {
                Refuse(__instance, why);
                return;
            }
            SetStatus(__instance, ghost.transform.position, flashGuardStone);
        }

        // The game's own placement has already put a barrel's preview where the player aims, on the deck when
        // that is what they look at.
        private static void UpdateDeckGhost(Player player, GameObject ghost, ShipPart part, bool flashGuardStone) {
            Slipway slipway = ghost.activeSelf ? Slipway.At(ghost.transform.position) : null;
            if (slipway == null) {
                if (shown.ghost != ghost || shown.slipway != null) {
                    shown = (ghost, null, 0f, 0f, 0);
                    PartRecord alone = new PartRecord { Def = part.Def, Shape = part.Def.Shape };
                    part.Show(PartBuilder.Build(new ShipModel(new[] { alone }), alone), Vector3.zero, colliders: false);
                }
                return;
            }
            Vector3 local = slipway.transform.InverseTransformPoint(ghost.transform.position);
            Vector2? snapped = SnapOnDeck(slipway, part.Def, local.x, local.z, out string why);
            Vector2 at = snapped ?? new Vector2(local.x, local.z);
            Preview(player, ghost, part, slipway, at.x, at.y);
            if (snapped == null) {
                Refuse(player, why);
                return;
            }
            SetStatus(player, ghost.transform.position, flashGuardStone);
        }

        private static void Preview(Player player, GameObject ghost, ShipPart part, Slipway slipway, float x, float z) {
            ghost.transform.position = slipway.Anchor(z, x);
            ghost.transform.rotation = slipway.transform.rotation;
            player.m_placementMarkerInstance?.SetActive(false);
            if (shown.ghost != ghost || shown.slipway != slipway || Mathf.Abs(shown.x - x) > 0.001f || Mathf.Abs(shown.z - z) > 0.001f || shown.version != slipway.Version) {
                shown = (ghost, slipway, x, z, slipway.Version);
                ShipModel model = slipway.ModelWith(part.Def, x, z, out PartRecord added);
                part.Show(PartBuilder.Build(model, added), new Vector3(x, 0f, z), colliders: false);
            }
        }

        private static void SetStatus(Player player, Vector3 at, bool flashGuardStone) {
            if (Location.IsInsideNoBuildLocation(at)) {
                player.m_placementStatus = Player.PlacementStatus.NoBuildZone;
            } else if (PrivateArea.CheckAccess(at, 0f, flashGuardStone) == false) {
                player.m_placementStatus = Player.PlacementStatus.PrivateZone;
            } else if (player.CheckPlacementGhostVSPlayers()) {
                player.m_placementStatus = Player.PlacementStatus.BlockedbyPlayer;
            } else {
                player.m_placementStatus = Player.PlacementStatus.Valid;
            }
            player.SetPlacementGhostValid(player.m_placementStatus == Player.PlacementStatus.Valid);
        }

        [HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece)), HarmonyPrefix]
        private static bool TryPlace(Player __instance, ref bool __result) {
            __instance.UpdatePlacementGhost(true);
            if (reason == null) {
                return true;
            }
            __instance.Message(MessageHud.MessageType.Center, reason);
            __result = false;
            return false;
        }

        [HarmonyPatch(typeof(Piece), nameof(Piece.CanBeRemoved)), HarmonyPostfix]
        private static void KeepInUse(Piece __instance, ref bool __result) {
            if (__result == false) {
                return;
            }
            if (__instance.TryGetComponent(out Slipway slipway) && slipway.Parts.Count > 0) {
                __result = false;
            }
            // The game asks a piece with a Container only whether the container may go, so for a ship with a hold
            // it no longer asks the ship whether anyone is aboard.
            if (__instance.GetComponent<BakedShip>() != null && __instance.GetComponent<Ship>().CanBeRemoved() == false) {
                __result = false;
            }
        }

        private static void Refuse(Player player, string why) {
            reason = why;
            player.m_placementStatus = Player.PlacementStatus.Invalid;
            if (player.m_placementGhost.activeSelf) {
                player.SetPlacementGhostValid(false);
            }
        }

        // The slipway whose centre line passes closest to where the camera looks, and the point on that line
        // in the slipway's own z.
        private static Slipway Aim(Player player, out float z) {
            z = 0f;
            Transform cam = GameCamera.instance.transform;
            Vector3 o = cam.position;
            Vector3 r = cam.forward;
            Slipway best = null;
            float bestDistance = float.MaxValue;
            foreach (Slipway slipway in Slipway.Instances) {
                if (Vector3.Distance(slipway.transform.position, player.transform.position) > slipway.Length + AimRange) {
                    continue;
                }
                Vector3 a = slipway.Anchor(0f);
                Vector3 d = slipway.transform.forward;
                Vector3 w = o - a;
                float b = Vector3.Dot(r, d);
                float dr = Vector3.Dot(r, w);
                float e = Vector3.Dot(d, w);
                float denom = 1f - b * b;
                float t = denom < 1e-4f ? 0f : (b * e - dr) / denom;
                float s = denom < 1e-4f ? e : (e - b * dr) / denom;
                if (t < 0f || t > AimRange + 6f) {
                    continue;
                }
                s = Mathf.Clamp(s, -slipway.Length * 0.5f, slipway.Length * 0.5f);
                float distance = Vector3.Distance(o + r * t, a + d * s);
                if (distance < slipway.Width * 0.75f && distance < bestDistance) {
                    best = slipway;
                    bestDistance = distance;
                    z = s;
                }
            }
            return best;
        }

        // Where on the keel line this piece may go, nearest to `raw`, or null with the reason it cannot.
        internal static float? Snap(Slipway slipway, PartDef def, float raw, out string why) => Snap(slipway.Current, slipway.Length, def, raw, out why);

        internal static float? Snap(ShipModel m, float slipwayLength, PartDef def, float raw, out string why) {
            why = null;
            float half = slipwayLength * 0.5f;
            float length = def.IsSpan ? def.Shape.SegmentLength : 0f;
            if (m.Parts.Count >= ValConfig.MaxPartsPerShip.Value) {
                why = "$sb_msg_partcap";
                return null;
            }
            if (def.Role != PartRole.Keel && m.HasKeel == false) {
                why = "$sb_msg_needkeel";
                return null;
            }
            List<float> candidates = new List<float>();
            switch (def.Role) {
                case PartRole.Keel:
                    if (m.HasKeel == false) {
                        return Mathf.Clamp(Mathf.Round(raw / Grid) * Grid, -half + length * 0.5f, half - length * 0.5f);
                    }
                    candidates.Add(m.KeelMax + length * 0.5f);
                    candidates.Add(m.KeelMin - length * 0.5f);
                    candidates.RemoveAll(c => Mathf.Abs(c) + length * 0.5f > half + 0.01f);
                    why = "$sb_msg_slipwayfull";
                    break;
                case PartRole.Bow:
                case PartRole.Stern:
                    if (m.Count(def.Role) > 0) {
                        why = "$sb_msg_onlyone";
                        return null;
                    }
                    return def.Role == PartRole.Bow ? m.KeelMax : m.KeelMin;
                case PartRole.Rib:
                    candidates.AddRange(Joints(m).Where(j => m.Ribs.Any(r => Mathf.Abs(r.Z - j) < 0.01f) == false));
                    why = "$sb_msg_noroom";
                    break;
                case PartRole.Hull:
                case PartRole.Strake:
                case PartRole.Deck:
                case PartRole.Rail:
                    List<PartRecord> same = m.Of(def.Role).ToList();
                    IEnumerable<PartRecord> ends = def.Role == PartRole.Strake ? same.Concat(m.Of(PartRole.Hull)) : same;
                    foreach (float j in Joints(m).Concat(ends.SelectMany(p => new[] { p.ZMin, p.ZMax }))) {
                        candidates.Add(j + length * 0.5f);
                        candidates.Add(j - length * 0.5f);
                    }
                    candidates.RemoveAll(c => c - length * 0.5f < m.KeelMin - 0.01f || c + length * 0.5f > m.KeelMax + 0.01f
                        || same.Any(p => Mathf.Abs(p.Z - c) < (p.Length + length) * 0.5f - 0.01f));
                    why = "$sb_msg_noroom";
                    if (def.Role == PartRole.Strake && candidates.Count > 0) {
                        candidates.RemoveAll(c => m.Covered(PartRole.Hull, c - length * 0.5f, c + length * 0.5f) == false);
                        why = "$sb_msg_needhull";
                    }
                    break;
                case PartRole.Mast:
                    if (m.Count(PartRole.Mast) >= Masts.Allowed(m.BowTip - m.SternTip)) {
                        why = $"$sb_msg_mastroom ({Masts.LengthPerMast:0.#} m)";
                        return null;
                    }
                    float mast = Mathf.Clamp(Mathf.Round(raw / Grid) * Grid, m.KeelMin + Grid, m.KeelMax - Grid);
                    if (m.Of(PartRole.Mast).Any(p => Mathf.Abs(p.Z - mast) < Masts.Spacing - 0.01f)) {
                        why = $"$sb_msg_mastclose ({Masts.Spacing:0.#} m)";
                        return null;
                    }
                    return mast;
                case PartRole.Helm:
                    if (m.Count(PartRole.Helm) > 0) {
                        why = "$sb_msg_onlyone";
                        return null;
                    }
                    return Mathf.Clamp(Mathf.Round(raw / Grid) * Grid, m.KeelMin, m.KeelMax);
                case PartRole.Sail:
                    candidates.AddRange(m.Of(PartRole.Mast).Select(p => p.Z).Where(z => m.Of(PartRole.Sail).Any(s => Mathf.Abs(s.Z - z) < 0.05f) == false));
                    why = "$sb_msg_needmast";
                    break;
            }
            if (candidates.Count == 0) {
                return null;
            }
            why = null;
            return candidates.OrderBy(c => Mathf.Abs(c - raw)).First();
        }

        // Where on the deck a barrel aimed at (x, z) may stand, or null with the reason it cannot: on a deck piece,
        // inside the hull, and clear of other barrels, the masts and the helm.
        internal static Vector2? SnapOnDeck(Slipway slipway, PartDef def, float x, float z, out string why) {
            why = null;
            ShipModel m = slipway.Current;
            if (m.Parts.Count >= ValConfig.MaxPartsPerShip.Value) {
                why = "$sb_msg_partcap";
                return null;
            }
            z = Mathf.Round(z / Grid) * Grid;
            if (m.HasKeel == false || m.DeckCovers(z) == false) {
                why = "$sb_msg_needdeck";
                return null;
            }
            float r = PartBuilder.BarrelRadius(def.TierLevel);
            float room = m.FloorHalfWidth(z) - r - 0.05f;
            if (room < 0f) {
                why = "$sb_msg_noroom";
                return null;
            }
            x = Mathf.Clamp(Mathf.Round(x / Grid) * Grid, -room, room);
            bool Clear(PartRecord p, float radius) => new Vector2(p.X - x, p.Z - z).magnitude >= r + radius - 0.01f;
            bool ClearOfHelm(PartRecord helm) {
                (float zMin, float zMax, float halfWidth) = PartBuilder.HelmFootprint(m, helm);
                return Mathf.Abs(x) >= halfWidth + r - 0.01f || z <= zMin - r + 0.01f || z >= zMax + r - 0.01f;
            }
            if (m.Of(PartRole.Barrel).All(b => Clear(b, PartBuilder.BarrelRadius(b.Def.TierLevel))) == false
                || m.Of(PartRole.Mast).All(p => Clear(p, 0.3f)) == false || m.Of(PartRole.Helm).All(ClearOfHelm) == false) {
                why = "$sb_msg_noroom";
                return null;
            }
            return new Vector2(x, z);
        }

        private static IEnumerable<float> Joints(ShipModel m) {
            return m.Keels.SelectMany(k => new[] { k.ZMin, k.ZMax })
                .Select(j => Mathf.Round(j * 1000f) / 1000f)
                .Distinct();
        }
    }
}
