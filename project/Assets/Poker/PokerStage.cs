using System.Collections.Generic;
using UnityEngine;

namespace AllInSect
{
    internal sealed class PokerStage
    {
        private readonly PokerRoom room;
        private readonly Camera camera;
        private readonly CardVisual[] board = new CardVisual[5];
        private readonly CardVisual[,] hands = new CardVisual[2, 2];
        private readonly Dictionary<string, Texture2D> cardTextures = new();
        private int seat;
        private float yaw, pitch;

        public PokerStage(Transform root, PokerRoom room)
        {
            this.room = room;
            camera = room.playerCamera;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var layout = new GameObject("Playing cards").transform;
            layout.SetParent(root, false);
            layout.SetPositionAndRotation(room.cardLayout.position, room.cardLayout.rotation);

            var cardFace = new Material(shader) { color = new Color(.95f, .935f, .86f) };
            var cardBack = new Material(shader) { color = new Color(.095f, .17f, .39f) };
            foreach (var texture in Resources.LoadAll<Texture2D>("PokerCards"))
                cardTextures[texture.name.ToUpperInvariant()] = texture;
            for (int i = 0; i < board.Length; i++)
                board[i] = new CardVisual(layout, cardFace, cardBack, new Vector3((i - 2) * .079f, 0, 0));
            for (int player = 0; player < 2; player++)
            {
                Vector3 towardSeat = layout.InverseTransformPoint(room.viewpoints[player].position);
                towardSeat.y = 0;
                towardSeat.Normalize();
                Vector3 right = Vector3.Cross(towardSeat, Vector3.up);
                for (int card = 0; card < 2; card++)
                    hands[player, card] = new CardVisual(layout, cardFace, cardBack,
                        towardSeat * room.holeCardDistance + right * ((card - .5f) * .078f));
            }

            UseSeat(0);
        }

        public void UseSeat(int index)
        {
            seat = index;
            for (int i = 0; i < room.seatedCharacters.Length; i++)
            {
                room.seatedCharacters[i].SetActive(seat != i);
                if (room.firstPersonCharacters != null && i < room.firstPersonCharacters.Length &&
                    room.firstPersonCharacters[i] != null)
                    room.firstPersonCharacters[i].SetActive(seat == i);
            }
            yaw = 0;
            pitch = 0;
            camera.transform.position = room.viewpoints[seat].position;
            ApplyLook();
        }

        public void Look(float horizontal, float vertical)
        {
            yaw = Mathf.Clamp(yaw + horizontal, -55f, 55f);
            pitch = Mathf.Clamp(pitch - vertical, -34f, 41f);
            ApplyLook();
        }

        private void ApplyLook() => camera.transform.rotation =
            Quaternion.AngleAxis(yaw, Vector3.up) * room.viewpoints[seat].rotation * Quaternion.Euler(pitch, 0, 0);

        public void ShowCards(string[] shared, string[] own, string[] opponent)
        {
            for (int i = 0; i < board.Length; i++)
                ShowCard(board[seat == 0 ? i : board.Length - 1 - i], i < shared.Length ? shared[i] : null);
            for (int i = 0; i < 2; i++)
            {
                ShowCard(hands[seat, i], i < own.Length ? own[i] : null);
                ShowCard(hands[1 - seat, i], i < opponent.Length ? opponent[i] : null, own.Length > i);
            }
        }

        private void ShowCard(CardVisual visual, string card, bool hidden = false)
        {
            cardTextures.TryGetValue(card?.ToUpperInvariant() ?? "BACK", out var texture);
            visual.Show(card, hidden, seat * 180f, texture);
        }

        private sealed class CardVisual
        {
            private readonly GameObject root;
            private readonly MeshRenderer surface;
            private readonly TextMesh label;
            private readonly Material face, back;
            private readonly MaterialPropertyBlock properties = new();
            private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
            private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

            public CardVisual(Transform parent, Material face, Material back, Vector3 position)
            {
                this.face = face;
                this.back = back;
                root = new GameObject("Playing card");
                root.transform.SetParent(parent, false);
                root.transform.localPosition = position;
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.Destroy(quad.GetComponent<Collider>());
                quad.transform.SetParent(root.transform, false);
                quad.transform.localRotation = Quaternion.Euler(90, 0, 0);
                quad.transform.localScale = new Vector3(.0635f, .0889f, 1);
                surface = quad.GetComponent<MeshRenderer>();

                label = new GameObject("Rank and suit").AddComponent<TextMesh>();
                label.transform.SetParent(root.transform, false);
                label.transform.localPosition = new Vector3(0, .001f, 0);
                label.transform.localRotation = quad.transform.localRotation;
                label.fontSize = 64;
                label.characterSize = .011f;
                label.anchor = TextAnchor.MiddleCenter;
                root.SetActive(false);
            }

            public void Show(string card, bool hidden, float facing, Texture2D texture)
            {
                root.SetActive(card != null || hidden);
                root.transform.localRotation = Quaternion.Euler(0, facing, 0);
                surface.sharedMaterial = card == null ? back : face;
                properties.Clear();
                if (texture != null)
                {
                    properties.SetTexture(BaseMap, texture);
                    properties.SetColor(BaseColor, Color.white);
                }
                surface.SetPropertyBlock(properties);
                label.text = texture == null ? card?.ToUpperInvariant() ?? "" : "";
                label.color = card != null && (card[1] == 'd' || card[1] == 'h') ? new Color(.66f, .07f, .06f) : Color.black;
            }
        }
    }
}
