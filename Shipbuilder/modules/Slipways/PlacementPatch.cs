using HarmonyLib;
using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using Shipbuilder.modules.Ships;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Slipways {

    // Ship pieces only go on a slipway's centre line, at the joints and ends the ship already has, and the
    // preview shows each piece in the shape it will take there. Barrels and crates go anywhere on the deck, and
    // off the slipways are ordinary chests; lanterns and mist lights hang from the mast, bow, helm or side
    // aimed at, and shield racks along the side. Anything else is kept out of a slipway's build box.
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
            if (part.Def.Hung) {
                UpdateHungGhost(__instance, ghost, part, flashGuardStone);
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

        // The game's own placement has already put a barrel's or crate's preview where the player aims, on the
        // deck when that is what they look at.
        private static void UpdateDeckGhost(Player player, GameObject ghost, ShipPart part, bool flashGuardStone) {
            Slipway slipway = ghost.activeSelf ? Slipway.At(ghost.transform.position) : null;
            if (slipway == null) {
                if (shown.ghost != ghost || shown.slipway != null) {
                    shown = (ghost, null, 0f, 0f, 0);
                    PartRecord alone = new PartRecord { Def = part.Def, Shape = part.Def.Shape };
                    part.Show(PartBuilder.Build(new ShipModel(new[] { alone }), alone), Vector3.zero, colliders: false);
                }
                if (part.Def.Stores == false) {
                    Refuse(player, "$sb_msg_needslipway");
                }
                return;
            }
            Vector3 local = slipway.transform.InverseTransformPoint(ghost.transform.position);
            Vector2? snapped = SnapOnDeck(slipway.Current, part.Def, local.x, local.z, out string why);
            Vector2 at = snapped ?? new Vector2(local.x, local.z);
            Preview(player, ghost, part, slipway, at.x, at.y);
            if (snapped == null) {
                Refuse(player, why);
                return;
            }
            SetStatus(player, ghost.transform.position, flashGuardStone);
        }

        // A light's, shield row's or ladder's preview moves to the free place nearest where the player aims. The
        // game has pushed the preview off that point by the preview's own colliders, which are where it hung last
        // frame, so the place is found from the aim itself or it can flip between two.
        private static void UpdateHungGhost(Player player, GameObject ghost, ShipPart part, bool flashGuardStone) {
            Vector3 point = player.PieceRayTest(out Vector3 hit, out _, out _, out _, out _, false) ? hit : ghost.transform.position;
            Slipway slipway = ghost.activeSelf ? Slipway.At(point) ?? Slipway.At(ghost.transform.position) : null;
            if (slipway == null) {
                Refuse(player, "$sb_msg_needslipway");
                return;
            }
            Vector3 aim = slipway.transform.InverseTransformPoint(point) - Vector3.up * slipway.KeelTop;
            string why;
            Vector2? snapped = part.Def.IsLight ? Lights.Snap(slipway.Current, aim, out why)?.Anchor
                : part.Def.Role == PartRole.Ladder ? Ladders.Snap(slipway.Current, aim, out why)
                : part.Def.Role == PartRole.Ramp ? Ramps.Snap(slipway.Current, part.Def, aim, out why)
                : part.Def.Role == PartRole.Turret ? Turrets.Snap(slipway.Current, part.Def, aim, out why)
                : Shields.Snap(slipway.Current, part.Def, aim, out why);
            Vector2 at = snapped ?? new Vector2(aim.x, aim.z);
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
                    if (KeelFull(m, def, out why)) {
                        return null;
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
                    bool bow = def.Role == PartRole.Bow;
                    TierShape limit = m.LimitShape;
                    float ship = m.KeelMax - m.KeelMin + (bow ? def.Shape.BowLength + (m.Stern?.Shape.SternLength ?? limit.SternLength)
                        : def.Shape.SternLength + (m.Bow?.Shape.BowLength ?? limit.BowLength));
                    if (ship > limit.MaxLength + 0.01f) {
                        why = $"$sb_problem_toolong ({ship:0.#} / {limit.MaxLength:0.#} m)";
                        return null;
                    }
                    return bow ? m.KeelMax : m.KeelMin;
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
                    if (m.Count(PartRole.Mast) >= Catapults.MastsLeft(m)) {
                        why = $"$sb_msg_mastroom ({Masts.LengthPerMast:0.#} m)";
                        return null;
                    }
                    float mast = Mathf.Clamp(Mathf.Round(raw / Grid) * Grid, m.KeelMin + Grid, m.KeelMax - Grid);
                    if (m.Of(PartRole.Mast).Any(p => Mathf.Abs(p.Z - mast) < Masts.Spacing - 0.01f)) {
                        why = $"$sb_msg_mastclose ({Masts.Spacing:0.#} m)";
                        return null;
                    }
                    if (m.Of(PartRole.Catapult).Any(c => mast > c.Z - Masts.Spacing + 0.01f)) {
                        why = "$sb_msg_mastcatapult";
                        return null;
                    }
                    if (Ramps.Fouls(m, def, mast)) {
                        why = "$sb_msg_rampfouled";
                        return null;
                    }
                    return mast;
                case PartRole.Catapult:
                    return Catapults.Snap(m, def, raw, out why);
                case PartRole.Oars:
                    return Oars.Snap(m, raw, out why);
                case PartRole.Helm:
                    if (m.Count(PartRole.Helm) > 0) {
                        why = "$sb_msg_onlyone";
                        return null;
                    }
                    float at = Mathf.Clamp(Mathf.Round(raw / Grid) * Grid, m.KeelMin, m.KeelMax);
                    (float zMin, float zMax, float halfWidth) = Helms.Footprint(m, new PartRecord { Def = def, Shape = def.Shape, Z = at });
                    if (Ramps.Lands(m, halfWidth, (zMin + zMax) * 0.5f, (zMax - zMin) * 0.5f) || Ramps.Lands(m, -halfWidth, (zMin + zMax) * 0.5f, (zMax - zMin) * 0.5f)) {
                        why = "$sb_msg_noroom";
                        return null;
                    }
                    return at;
                case PartRole.Sail:
                    candidates.AddRange(m.Of(PartRole.Mast).Select(p => p.Z).Where(z => m.Of(PartRole.Sail).Any(s => Mathf.Abs(s.Z - z) < 0.05f) == false));
                    why = "$sb_msg_needmast";
                    if (candidates.Count > 0) {
                        candidates.RemoveAll(c => Ramps.Fouls(m, def, c));
                        why = "$sb_msg_rampfouled";
                    }
                    break;
            }
            if (candidates.Count == 0) {
                return null;
            }
            why = null;
            return candidates.OrderBy(c => Mathf.Abs(c - raw)).First();
        }

        // A keel grows only as long as a ship can launch with, a bow and stern included: as many of a tier's pieces
        // as the length its lowest tier allows leaves room for, after the pieces of other tiers. The ends not yet
        // built are counted at that lowest tier's length.
        internal static bool KeelFull(ShipModel m, PartDef def, out string why) {
            why = null;
            TierShape limit = m.Keels.Select(k => k.Shape).Append(def.Shape).OrderBy(s => s.MaxLength).First();
            float ends = (m.Bow?.Shape.BowLength ?? limit.BowLength) + (m.Stern?.Shape.SternLength ?? limit.SternLength);
            float others = m.Keels.Where(k => k.Def.TierLevel != def.TierLevel).Sum(k => k.Length);
            int own = m.Keels.Count(k => k.Def.TierLevel == def.TierLevel);
            int most = Mathf.Max(0, Mathf.FloorToInt((limit.MaxLength - ends - others) / def.Shape.SegmentLength + 0.001f));
            if (own < most) {
                return false;
            }
            why = $"$sb_msg_keelcap ({own} / {most})";
            return true;
        }

        // Where on the deck a barrel, crate or hitching post aimed at (x, z) may stand, or null with the reason it
        // cannot: on the deck, inside the hull, and clear of everything else that stands there.
        internal static Vector2? SnapOnDeck(ShipModel m, PartDef def, float x, float z, out string why) {
            why = null;
            if (m.Parts.Count >= ValConfig.MaxPartsPerShip.Value) {
                why = "$sb_msg_partcap";
                return null;
            }
            int most = m.HasKeel ? Stowage.Limit(m, def.Role) : 0;
            if (m.HasKeel && m.Count(def.Role) >= most) {
                why = $"{(def.Stores ? "$sb_msg_storecap" : "$sb_msg_hitchcap")} ({m.Count(def.Role)} / {most})";
                return null;
            }
            z = Mathf.Round(z / Grid) * Grid;
            if (m.HasKeel == false || Stowage.Covered(m, def, z) == false) {
                why = "$sb_msg_needdeck";
                return null;
            }
            float r = Stowage.Reach(def);
            float room = Stowage.HalfWidth(m, def, z) - r - 0.05f;
            if (room < 0f) {
                why = "$sb_msg_noroom";
                return null;
            }
            x = Mathf.Clamp(Mathf.Round(x / Grid) * Grid, -room, room);
            Vector2 at = new Vector2(x, z);
            bool ClearOfHelm(PartRecord helm) {
                (float zMin, float zMax, float halfWidth) = Helms.Footprint(m, helm);
                return Mathf.Abs(x) >= halfWidth + r - 0.01f || z <= zMin - r + 0.01f || z >= zMax + r - 0.01f;
            }
            if (m.Parts.Where(p => p.Def.OnDeck).All(p => Stowage.Clear(def, at, p.Def, new Vector2(p.X, p.Z))) == false
                || m.Of(PartRole.Mast).All(p => Stowage.Gap(def, at, new Vector2(p.X, p.Z)) >= 0.3f - 0.01f) == false
                || m.Of(PartRole.Catapult).All(c => Stowage.Gap(def, at, new Vector2(0f, c.Z)) >= Catapults.Radius(c.Shape) - 0.01f) == false
                || m.Of(PartRole.Oars).Any(o => Oars.Over(m, o, x, z, r)) || Ramps.Lands(m, x, z, r) || m.Of(PartRole.Helm).All(ClearOfHelm) == false) {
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
