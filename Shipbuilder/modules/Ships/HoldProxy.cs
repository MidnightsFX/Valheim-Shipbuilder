using UnityEngine;

namespace Shipbuilder.modules.Ships {

    internal sealed class HoldProxy : MonoBehaviour, Hoverable, Interactable {
        internal Container Hold;

        public string GetHoverText() => Hold != null ? Hold.GetHoverText() : "";

        public string GetHoverName() => Hold != null ? Hold.GetHoverName() : "";

        public float GetHoverOffset() => 0f;

        public bool Interact(Humanoid user, bool hold, bool alt) {
            if (Hold == null) {
                return false;
            }
            // The inventory window closes once its container is a few metres from the player, and a long ship has
            // barrels and crates far from where the hold would otherwise sit.
            Hold.transform.position = transform.position;
            return Hold.Interact(user, hold, alt);
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
