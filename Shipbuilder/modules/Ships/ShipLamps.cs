using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // How each of a launched ship's lanterns is set. The blueprint holds how they were set on the slipway; a change
    // afloat goes in the ship's network data, which only its owner writes, and back onto the pieces at haul-out.
    internal sealed class ShipLamps : MonoBehaviour {
        private const string SwitchRpc = "SB_Lamp";
        private static readonly List<int> keys = new List<int>();

        private readonly List<LampMode> built = new List<LampMode>();
        private ZNetView nview;

        // The data key of lamp i: unset while it is as the blueprint has it.
        internal static int Key(int i) {
            while (keys.Count <= i) {
                keys.Add($"sb_lamp{keys.Count}".GetStableHashCode());
            }
            return keys[i];
        }

        // Lamp i's setting in a ship's data, or null where it is as the blueprint has it.
        internal static LampMode? Set(ZDO zdo, int i) {
            int mode = zdo.GetInt(Key(i), -1);
            return mode < 0 ? (LampMode?)null : Lamps.Of(mode);
        }

        private void Awake() {
            nview = GetComponent<ZNetView>();
            if (nview == null || nview.GetZDO() == null) {
                enabled = false;
                return;
            }
            nview.Register<int>(SwitchRpc, RPC_Switch);
        }

        internal int Add(int look) {
            built.Add(Lamps.Of(look));
            return built.Count - 1;
        }

        internal LampMode Mode(int i) => nview != null && nview.IsValid() ? Set(nview.GetZDO(), i) ?? built[i] : built[i];

        internal void Switch(int i) => nview.InvokeRPC(SwitchRpc, i);

        private void RPC_Switch(long sender, int i) {
            if (nview.IsOwner() == false || i < 0 || i >= built.Count) {
                return;
            }
            nview.GetZDO().Set(Key(i), Lamps.Next((int)Mode(i)));
        }
    }

    // What a player aims at to switch one of a launched ship's lanterns.
    internal sealed class LampSwitch : MonoBehaviour, Hoverable, Interactable {
        internal ShipLamps Ship;
        internal int Index;
        internal string Name;

        public string GetHoverText() => Localization.instance.Localize(Name + Lamps.HoverText(Ship.Mode(Index)));

        public string GetHoverName() => Localization.instance.Localize(Name);

        public float GetHoverOffset() => 0f;

        public bool Interact(Humanoid user, bool hold, bool alt) {
            if (hold || alt) {
                return false;
            }
            Ship.Switch(Index);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
