using UnityEngine;

namespace AllInSect
{
    public sealed class PokerRoom : MonoBehaviour
    {
        public Camera playerCamera;
        public Transform cardLayout;
        [Min(0)] public float holeCardDistance = .39f;
        public Transform[] viewpoints;
        public GameObject[] seatedCharacters;
        public GameObject[] firstPersonCharacters;
    }
}
