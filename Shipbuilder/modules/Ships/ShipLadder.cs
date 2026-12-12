using Shipbuilder.modules.Geometry;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // A launched ship's ladder, which climbs whoever is near enough onto its deck. Each player climbs their own
    // character, so nothing goes over the network.
    internal sealed class ShipLadder : MonoBehaviour, Hoverable, Interactable {
        // In the frame of the ship's colliders, which is the ship's own.
        internal ClimbSpot Climb;

        private Vector3 Point(Vector3 local) => transform.parent.TransformPoint(local);

        internal bool InReach(Humanoid user) => user != null && Ladders.InReach(user.transform.position, Climb.Path.Select(Point).ToList());

        public string GetHoverText() => Localization.instance.Localize("$sb_piece_ladder" + Ladders.HoverText(InReach(Player.m_localPlayer)));

        public string GetHoverName() => Localization.instance.Localize("$sb_piece_ladder");

        public float GetHoverOffset() => 0f;

        public bool Interact(Humanoid user, bool hold, bool alt) {
            if (hold || alt || InReach(user) == false) {
                return false;
            }
            Ladders.Climb(user, Point(Climb.Deck), transform.parent.TransformDirection(Climb.Facing));
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
