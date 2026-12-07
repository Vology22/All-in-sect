using UnityEngine;

namespace AllInSect
{
    public sealed class PokerRoom : MonoBehaviour
    {
        public Camera playerCamera;
        public Transform cardLayout;
        [Min(0)] public float holeCardDistance = .39f;
        public Transform deckAnchor, muckAnchor;
        public Transform[] viewpoints;
        public Transform[] seatLocations;
        public GameObject[] seatedCharacters;
    }
}
