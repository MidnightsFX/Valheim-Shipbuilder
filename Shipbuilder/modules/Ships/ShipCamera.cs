using HarmonyLib;
using System.Collections.Generic;
using System.Reflection.Emit;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // Lets whoever is at the helm or in a seat of a launched ship zoom out far enough to see all of it. The distance is
    // changed where the camera reads it rather than in the camera's own settings, which other mods change too.
    internal static class ShipCamera {
        // A ship this long needs no more than the game's own distance, and one this long takes all of the extra.
        private const float ShortShip = 10f, LongShip = 40f;

        internal static float Factor {
            get {
                Player player = Player.m_localPlayer;
                Ship ship = player == null ? null : player.GetControlledShip();
                if (ship == null && player != null && player.IsAttachedToShip()) {
                    ship = player.GetAttachPoint()?.GetComponentInParent<Ship>();
                }
                BakedShip baked = ship != null ? ship.GetComponent<BakedShip>() : null;
                return baked?.Header == null ? 1f : Mathf.Lerp(1f, ValConfig.ShipZoom.Value, Mathf.InverseLerp(ShortShip, LongShip, baked.Header.Length));
            }
        }

        private static float Further(float distance) => distance * Factor;

        // Further out, each turn of the wheel covers more.
        private static float Faster(float speed, GameCamera camera) => speed * Mathf.Max(1f, camera.m_distance / camera.m_maxDistanceBoat);

        [HarmonyPatch(typeof(GameCamera), nameof(GameCamera.UpdateCamera))]
        private static class UpdateCamera {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
                foreach (CodeInstruction code in instructions) {
                    yield return code;
                    if (code.LoadsField(AccessTools.Field(typeof(GameCamera), nameof(GameCamera.m_maxDistance))) || code.LoadsField(AccessTools.Field(typeof(GameCamera), nameof(GameCamera.m_maxDistanceBoat)))) {
                        yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ShipCamera), nameof(Further)));
                    } else if (code.LoadsField(AccessTools.Field(typeof(GameCamera), nameof(GameCamera.m_zoomSens)))) {
                        yield return new CodeInstruction(OpCodes.Ldarg_0);
                        yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ShipCamera), nameof(Faster)));
                    }
                }
            }
        }
    }
}
