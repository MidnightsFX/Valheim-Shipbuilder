using Jotunn.Entities;
using Jotunn.Managers;
using Shipbuilder.modules.Geometry;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // Every launched ship is this one prefab: the Karve's water physics, wake, sounds and helm, stripped of
    // its hull, mast, chest and seats, plus a hold. BakedShip builds the rest from the ship's blueprint.
    internal static class ShipPrefab {
        internal const string PrefabName = "SB_Ship";
        internal const string HoldPath = "sb_hold";

        internal static Material WaterMask;
        internal static int WaterMaskLayer;

        private static readonly string[] Removed = {
            "ship", "piece_chest",
            "interactive/ladder", "interactive/ladder_TargetPoint", "interactive/mast",
            "interactive/sit_box_back", "interactive/sit_box_fr", "interactive/sit_box_fl",
            "interactive/sitboard_front", "interactive/sitboard_back",
            "interactive/controlls/rudder",
        };

        internal static void Register() {
            PrefabManager.OnVanillaPrefabsAvailable += Create;
        }

        private static void Create() {
            PrefabManager.OnVanillaPrefabsAvailable -= Create;
            GameObject go = PrefabManager.Instance.CreateClonedPrefab(PrefabName, "Karve");
            if (go == null) {
                Logger.LogError("The Karve was not found, so ships cannot be launched.");
                return;
            }
            AddHold(go);
            // The Karve's water mask is part of its hull, which goes; each ship gets a mask of its own shape.
            MeshRenderer mask = go.transform.Find("ship")?.GetComponentsInChildren<MeshRenderer>(true)
                .FirstOrDefault(r => r.sharedMaterial != null && r.sharedMaterial.shader.name == "Custom/WaterMask");
            if (mask != null) {
                WaterMask = mask.sharedMaterial;
                WaterMaskLayer = mask.gameObject.layer;
            } else {
                Logger.LogWarning("The Karve's water mask was not found; the sea will show inside launched ships.");
            }
            foreach (string path in Removed) {
                Transform child = go.transform.Find(path);
                if (child != null) {
                    Object.DestroyImmediate(child.gameObject);
                } else {
                    Logger.LogWarning($"The Karve has no '{path}' any more; the launched ship may show part of a Karve.");
                }
            }
            foreach (Component unused in new Component[] { go.GetComponent<LODGroup>(), go.GetComponent<MeshRenderer>(), go.GetComponent<MeshFilter>() }) {
                if (unused != null) {
                    Object.DestroyImmediate(unused);
                }
            }

            Ship ship = go.GetComponent<Ship>();
            GameObject mast = new GameObject("sb_mast");
            mast.transform.SetParent(go.transform, false);
            ship.m_mastObject = mast;
            ship.m_rudderObject = null;
            ship.m_sailObject = null;
            ship.m_hasSail = false;
            ship.m_sailCloth = null;

            WearNTear wear = go.GetComponent<WearNTear>();
            wear.m_new = null;
            wear.m_worn = null;
            wear.m_broken = null;
            // The Karve breaks into Karve-shaped planks and a mast; keep only its sound, with a wood piece's sawdust.
            List<EffectList.EffectData> effects = wear.m_destroyedEffect.m_effectPrefabs
                .Where(e => e.m_prefab != null && e.m_prefab.GetComponentInChildren<Gibber>(true) == null)
                .ToList();
            GameObject sawdust = PrefabManager.Instance.GetPrefab("vfx_SawDust");
            if (sawdust != null) {
                effects.Add(new EffectList.EffectData { m_prefab = sawdust });
            }
            wear.m_destroyedEffect = new EffectList { m_effectPrefabs = effects.ToArray() };

            Piece piece = go.GetComponent<Piece>();
            piece.m_name = "$sb_ship";
            piece.m_description = "$sb_ship_desc";
            piece.m_resources = new Piece.Requirement[0];
            if (piece.m_destroyedLootPrefab == null) {
                piece.m_destroyedLootPrefab = PrefabManager.Instance.GetPrefab("CargoCrate");
            }

            go.AddComponent<BakedShip>();
            go.AddComponent<ShipGuns>();
            go.AddComponent<ShipRamps>();
            go.AddComponent<ShipHitches>();
            go.AddComponent<ShipLamps>();
            PrefabManager.Instance.AddPrefab(new CustomPrefab(go, false));
        }

        // Its size is written into each ship's network data at launch. Like the Karve's chest it keeps its items
        // in the ship's own data, and a wrecked ship drops them in floating crates.
        private static void AddHold(GameObject go) {
            Container chest = go.transform.Find("piece_chest")?.GetComponent<Container>();
            GameObject child = new GameObject(HoldPath);
            child.transform.SetParent(go.transform, false);
            Container hold = child.AddComponent<Container>();
            hold.m_rootObjectOverride = go.GetComponent<ZNetView>();
            hold.m_name = ShipCargo.HoldName;
            hold.m_width = ShipStats.HoldWidth;
            hold.m_height = 1;
            hold.m_destroyedLootPrefab = PrefabManager.Instance.GetPrefab(ShipCargo.CratePrefab);
            if (chest != null) {
                hold.m_bkg = chest.m_bkg;
                hold.m_openEffects = chest.m_openEffects;
                hold.m_closeEffects = chest.m_closeEffects;
                hold.m_checkGuardStone = chest.m_checkGuardStone;
            }
        }
    }
}
