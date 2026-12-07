using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using static AllInSect.PokerTableClient;
using Object = UnityEngine.Object;

namespace AllInSect
{
    internal sealed class PokerStage : IDisposable
    {
        private readonly PokerRoom room;
        private readonly Transform root;
        private readonly Camera camera;
        private readonly Material cardMaterial, labelMaterial;
        private readonly Dictionary<string, Texture2D> textures = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Material> skins = new();
        private readonly Card[] board = new Card[5], own = new Card[2];
        private readonly Texture2D[] ownFaces = new Texture2D[2];
        private readonly PlayerView[] players;
        private readonly Quaternion flat = Quaternion.Euler(90, 0, 0);
        private readonly Vector3 deck, muck;
        private readonly float baseFov;
        private int ownSeat = -1, hand = -1, boardCount;
        private bool ownCardsVisible;
        private float yaw, pitch, targetYaw, targetPitch, yawVelocity, pitchVelocity, targetFov, fovVelocity;
        private float peek, peekVelocity;

        public float HeadYaw => yaw;
        public float HeadPitch => pitch;

        public PokerStage(Transform host, PokerRoom room)
        {
            this.room = room;
            camera = room.playerCamera;
            baseFov = targetFov = camera.fieldOfView;
            root = new GameObject("Poker visuals").transform;
            root.SetParent(host, false);

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            cardMaterial = new Material(shader);
            cardMaterial.SetFloat("_Cull", (float)CullMode.Off);
            labelMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? shader) { color = PokerUiKit.Surface };
            foreach (var texture in Resources.LoadAll<Texture2D>("PokerCards")) textures[texture.name] = texture;

            deck = room.deckAnchor.position;
            muck = room.muckAnchor.position;
            for (int i = 0; i < 4; i++)
            {
                var stacked = new Card(root, cardMaterial);
                stacked.Face(textures["BACK"]);
                stacked.Rest(deck + Vector3.up * (.0015f * i), flat);
            }
            for (int i = 0; i < board.Length; i++) board[i] = new Card(root, cardMaterial, .09f);
            for (int i = 0; i < own.Length; i++) own[i] = new Card(root, cardMaterial, .09f);
            players = new PlayerView[room.seatLocations.Length];
            for (int i = 0; i < players.Length; i++)
                players[i] = new PlayerView(root, room.seatLocations[i], cardMaterial, labelMaterial);
            foreach (var old in room.seatedCharacters)
                if (old != null) old.SetActive(false);
            UseSeat(0);
        }

        private void UseSeat(int index)
        {
            ownSeat = index;
            targetYaw = yaw = yawVelocity = 0;
            targetPitch = pitch = pitchVelocity = 0;
            camera.transform.SetPositionAndRotation(room.viewpoints[index].position, room.viewpoints[index].rotation);
        }

        public void Show(TableState state)
        {
            if (state.seat != ownSeat) UseSeat(state.seat);
            bool newHand = hand != state.hand;
            float now = Time.unscaledTime;
            if (newHand || state.street == "Waiting" && state.board.Length == 0)
            {
                hand = state.hand;
                boardCount = 0;
                foreach (var card in board) card.Hide();
            }

            int firstNewCard = boardCount;
            while (boardCount < state.board.Length && boardCount < board.Length)
            {
                int i = boardCount++;
                var card = board[i];
                card.Face(Texture(state.board[i]));
                card.Target(room.cardLayout.position + room.cardLayout.right * ((i - 2) * .115f) + Vector3.up * .008f, flat);
                card.Deal(deck, flat, now, .09f * (i - firstNewCard));
            }

            var seated = state.players;
            for (int i = 0; i < players.Length; i++)
            {
                var entry = Array.Find(seated, item => item.index == i);
                var view = players[i];
                bool local = i == state.seat;
                SetCharacter(view, entry?.character, local);
                if (entry != null && !local)
                    view.SetNameplate($"{entry.name}\n{entry.stack:N0} chips" + (!string.IsNullOrEmpty(entry.combination)
                        ? $"\n{entry.combination}" : (state.actor == i ? "  •  ACTING" : "")), entry.won > 0);
                else view.Nameplate.gameObject.SetActive(false);
                view.LookYaw = entry?.yaw ?? 0;
                view.LookPitch = entry?.pitch ?? 0;
                view.Looking = !local && entry is { looking: true };
                view.Revealed = !local && entry?.shownCards is { Length: 2 };

                bool active = !local && entry is { hasCards: true } && (state.street != "Result" || !string.IsNullOrEmpty(entry.combination));
                if (newHand)
                {
                    foreach (var card in view.Cards) card.Hide();
                    view.HasCards = false;
                    view.Lift = view.LiftVelocity = 0;
                }
                if (active && !view.HasCards)
                {
                    int order = (i - state.dealer - 1 + players.Length) % players.Length;
                    for (int j = 0; j < view.Cards.Length; j++)
                        view.Cards[j].Deal(deck, flat, now, (order + j * players.Length) * .065f);
                }
                else if (view.HasCards && !active)
                {
                    for (int j = 0; j < view.Cards.Length; j++)
                    {
                        var card = view.Cards[j];
                        if (view.Lift < .15f) card.Rest(TableCardPosition(view, j), flat);
                        card.Face(Texture("BACK"));
                        card.Discard(muck, flat, now);
                    }
                }
                view.HasCards = active;
                if (active)
                    for (int j = 0; j < view.Cards.Length; j++)
                        view.Cards[j].Face(Texture(view.Revealed ? entry.shownCards[j] : "BACK"));
            }

            bool ownsCards = state.cards.Length == 2;
            if (newHand)
            {
                foreach (var card in own) card.Hide();
                ownCardsVisible = false;
            }
            if (ownsCards && !ownCardsVisible)
            {
                int order = (ownSeat - state.dealer - 1 + players.Length) % players.Length;
                for (int j = 0; j < own.Length; j++)
                {
                    ownFaces[j] = Texture(state.cards[j]);
                    own[j].Face(Texture("BACK"));
                    own[j].Deal(deck, flat, now, (order + j * players.Length) * .065f);
                }
            }
            else if (!ownsCards && ownCardsVisible)
            {
                for (int j = 0; j < own.Length; j++)
                {
                    if (peek < .15f)
                        own[j].Rest(TableCardPosition(players[ownSeat], j), flat);
                    own[j].Face(Texture("BACK"));
                    own[j].Discard(muck, flat, now);
                }
            }
            ownCardsVisible = ownsCards;
        }

        public void Look(float horizontal, float vertical, float wheel)
        {
            targetYaw = Mathf.Clamp(targetYaw + horizontal * 1.65f, -112, 112);
            targetPitch = Mathf.Clamp(targetPitch - vertical * 1.5f, -44, 49);
            targetFov = Mathf.Clamp(targetFov - wheel * 9f, 29f, baseFov);
        }

        public void Tick(bool peekHeld)
        {
            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            var view = room.viewpoints[ownSeat];
            yaw = Mathf.SmoothDamp(yaw, targetYaw, ref yawVelocity, .075f, Mathf.Infinity, dt);
            pitch = Mathf.SmoothDamp(pitch, targetPitch, ref pitchVelocity, .075f, Mathf.Infinity, dt);
            camera.transform.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * view.rotation * Quaternion.Euler(pitch, 0, 0);
            camera.fieldOfView = Mathf.SmoothDamp(camera.fieldOfView, targetFov, ref fovVelocity, .13f, Mathf.Infinity, dt);

            // Anchor the hand to the seat viewpoint, so turning the head does not drag the cards along.
            peek = Mathf.SmoothDamp(peek, peekHeld && ownCardsVisible ? 1f : 0f, ref peekVelocity, .11f, Mathf.Infinity, dt);
            var localRig = players[ownSeat].Rig;
            localRig?.Pose(yaw, pitch, peek);
            for (int j = 0; j < own.Length; j++)
            {
                if (ownCardsVisible && localRig != null)
                {
                    own[j].Face(peek > .12f ? ownFaces[j] : Texture("BACK"));
                    own[j].TargetInHand(localRig.CardPosition(j), localRig.CardRotation(j), j);
                }
                own[j].Tick(now, dt);
                own[j].SetVisible(peek > .04f);
            }

            foreach (var card in board) card.Tick(now, dt);
            foreach (var player in players)
            {
                if (player == players[ownSeat]) continue;
                player.Lift = Mathf.SmoothDamp(player.Lift, player.Looking && player.HasCards ? 1f : 0f,
                    ref player.LiftVelocity, .14f, Mathf.Infinity, dt);
                player.Yaw = Mathf.Lerp(player.Yaw, player.LookYaw, 1 - Mathf.Exp(-13f * dt));
                player.Pitch = Mathf.Lerp(player.Pitch, player.LookPitch, 1 - Mathf.Exp(-13f * dt));
                player.Rig?.Pose(player.Yaw, player.Pitch, player.Lift);
                for (int j = 0; j < player.Cards.Length; j++)
                {
                    var card = player.Cards[j];
                    if (player.HasCards && player.Revealed)
                        card.Target(TableCardPosition(player, j), Quaternion.Euler(90, player.Seat.eulerAngles.y, 0));
                    else if (player.HasCards && player.Rig != null)
                        card.TargetInHand(player.Rig.CardPosition(j), player.Rig.CardRotation(j), j);
                    card.Tick(now, dt);
                    card.SetVisible(player.Revealed || player.Lift > .10f);
                }

                if (player.Nameplate.gameObject.activeSelf && player.Rig != null) PositionNameplate(player);
            }
        }

        private void PositionNameplate(PlayerView player)
        {
            var position = player.Rig.LabelPosition;
            var head = camera.WorldToViewportPoint(player.Rig.HeadPosition);
            var viewport = camera.WorldToViewportPoint(position);
            if (head.z > 0 && head.x is > 0 and < 1 && head.y is > 0 and < 1)
            {
                viewport.x = Mathf.Clamp(viewport.x, .08f, .92f);
                viewport.y = Mathf.Clamp(viewport.y, .06f, .93f);
                position = camera.ViewportToWorldPoint(viewport);
            }
            var label = player.Nameplate.transform;
            label.SetPositionAndRotation(position, camera.transform.rotation);
            label.localScale = Vector3.one * Mathf.Clamp(viewport.z * .065f, .072f, .22f);
        }

        public void Clear()
        {
            hand = -1;
            ownCardsVisible = false;
            foreach (var card in own) card.Hide();
            foreach (var card in board) card.Hide();
            foreach (var player in players)
            {
                player.HasCards = player.Looking = false;
                player.Nameplate.gameObject.SetActive(false);
                player.Rig?.SetVisible(false);
                foreach (var card in player.Cards) card.Hide();
            }
        }

        private Vector3 TableCardPosition(PlayerView player, int index) =>
            room.cardLayout.position - player.Seat.forward * room.holeCardDistance
            + player.Seat.right * ((index - .5f) * .09f) + Vector3.up * .008f;

        private Texture2D Texture(string code) => !string.IsNullOrEmpty(code) && textures.TryGetValue(code, out var texture) ? texture : textures["BACK"];

        private void SetCharacter(PlayerView view, string id, bool local)
        {
            if (view.Character != id)
            {
                view.Rig?.Dispose();
                view.Rig = null;
                view.LookYaw = view.Yaw = view.LookPitch = view.Pitch = 0;
                view.Character = id;
                if (!string.IsNullOrEmpty(id) && PokerCharacterRoster.Find(id) is { } character)
                {
                    if (!skins.TryGetValue(id, out var material))
                    {
                        material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                        material.mainTexture = Resources.Load<Texture2D>($"PokerCharacters/{character.model}_Palette");
                        skins[id] = material;
                    }
                    view.Rig = new PokerCharacterRig(character.model, view.Seat, material, local);
                }
            }
            view.Rig?.SetVisible(id != null);
        }

        public void Dispose()
        {
            Object.Destroy(root.gameObject);
            Object.Destroy(cardMaterial);
            Object.Destroy(labelMaterial);
            foreach (var skin in skins.Values) Object.Destroy(skin);
            foreach (var player in players)
                player.Rig?.Dispose();
        }

        private sealed class PlayerView
        {
            public readonly Transform Seat;
            public readonly Card[] Cards;
            public readonly TextMeshPro Nameplate;
            private readonly Transform labelBackground;
            public PokerCharacterRig Rig;
            public string Character;
            public bool HasCards, Looking, Revealed;
            public float Lift, LiftVelocity;
            public float LookYaw, LookPitch, Yaw, Pitch;

            public PlayerView(Transform root, Transform seat, Material cardMaterial, Material labelMaterial)
            {
                Seat = seat;
                Cards = new[] { new Card(root, cardMaterial, .079f), new Card(root, cardMaterial, .079f) };
                Nameplate = new GameObject("Player name and combination").AddComponent<TextMeshPro>();
                Nameplate.transform.SetParent(root, false);
                Nameplate.transform.position = seat.position + Vector3.up * 1.47f;
                Nameplate.transform.localScale = Vector3.one * .15f;
                Nameplate.font = PokerUiKit.UiFont;
                Nameplate.fontSize = 3.2f;
                Nameplate.alignment = TextAlignmentOptions.Center;
                Nameplate.textWrappingMode = TextWrappingModes.NoWrap;
                Nameplate.richText = false;
                Nameplate.outlineWidth = .16f;
                Nameplate.outlineColor = new Color32(9, 14, 14, 255);
                var plate = GameObject.CreatePrimitive(PrimitiveType.Quad);
                plate.name = "Nameplate backing";
                Object.Destroy(plate.GetComponent<Collider>());
                labelBackground = plate.transform;
                labelBackground.SetParent(Nameplate.transform, false);
                labelBackground.localPosition = Vector3.forward * .025f;
                var plateRenderer = plate.GetComponent<Renderer>();
                plateRenderer.sharedMaterial = labelMaterial;
                plateRenderer.shadowCastingMode = ShadowCastingMode.Off;
                Nameplate.gameObject.SetActive(false);
            }

            public void SetNameplate(string label, bool won)
            {
                if (Nameplate.text != label)
                {
                    Nameplate.text = label;
                    var size = Nameplate.GetPreferredValues(label);
                    labelBackground.localScale = new Vector3(size.x + .21f, size.y + .10f, 1);
                }
                Nameplate.color = won ? PokerUiKit.PaleGold : PokerUiKit.Cream;
                Nameplate.gameObject.SetActive(true);
            }
        }

        private sealed class Card
        {
            private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
            private readonly Transform node;
            private readonly Renderer renderer;
            private readonly MaterialPropertyBlock block = new();
            private Vector3 origin, position;
            private Quaternion originRotation, rotation;
            private float started, duration;
            private bool discarding, dealSoundPending;
            private Texture2D face;

            public Card(Transform parent, Material material, float width = .0635f)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Playing card";
                Object.Destroy(quad.GetComponent<Collider>());
                node = quad.transform;
                node.SetParent(parent, false);
                node.localScale = new Vector3(width, width * 1.4f, 1);
                renderer = quad.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                quad.SetActive(false);
            }

            public void Target(Vector3 target, Quaternion facing)
            {
                if (discarding) return;
                position = target;
                rotation = facing;
            }

            public void TargetInHand(Vector3 target, Quaternion facing, int layer)
            {
                // Separate the overlapping planes by one texel at the card's physical width.
                float depth = node.localScale.x / (face != null ? face.width : 512);
                Target(target - facing * Vector3.forward * (layer * depth), facing);
            }

            public void Rest(Vector3 target, Quaternion facing)
            {
                discarding = false;
                dealSoundPending = false;
                duration = 0;
                Target(target, facing);
                node.SetPositionAndRotation(target, facing);
                node.gameObject.SetActive(true);
            }

            public void Face(Texture2D texture)
            {
                if (face == texture) return;
                face = texture;
                block.SetTexture(BaseMap, texture);
                renderer.SetPropertyBlock(block);
            }

            public void Deal(Vector3 from, Quaternion facing, float now, float delay)
            {
                discarding = false;
                dealSoundPending = true;
                origin = from;
                originRotation = facing;
                started = now + delay;
                duration = .39f;
                node.SetPositionAndRotation(from, facing);
                node.gameObject.SetActive(true);
            }

            public void Discard(Vector3 destination, Quaternion facing, float now)
            {
                if (!node.gameObject.activeSelf) return;
                origin = node.position;
                originRotation = node.rotation;
                position = destination;
                rotation = facing;
                started = now;
                duration = .32f;
                discarding = true;
                dealSoundPending = false;
            }

            public void SetVisible(bool visible) => renderer.enabled = visible || duration > 0;

            public void Hide()
            {
                node.gameObject.SetActive(false);
                duration = 0;
                discarding = false;
                dealSoundPending = false;
            }

            public void Tick(float now, float dt)
            {
                if (!node.gameObject.activeSelf) return;
                if (duration > 0)
                {
                    if (dealSoundPending && now >= started)
                    {
                        dealSoundPending = false;
                        GameAudio.Play(GameAudio.Cue.Deal);
                    }
                    float t = Mathf.Clamp01((now - started) / duration);
                    float ease = t * t * (3 - 2 * t);
                    node.SetPositionAndRotation(Vector3.Lerp(origin, position, ease) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * .12f),
                        Quaternion.Slerp(originRotation, rotation, ease));
                    if (t >= 1)
                    {
                        duration = 0;
                        if (discarding) Hide();
                    }
                }
                else
                {
                    float weight = 1 - Mathf.Exp(-21f * dt);
                    node.SetPositionAndRotation(Vector3.Lerp(node.position, position, weight),
                        Quaternion.Slerp(node.rotation, rotation, weight));
                }
            }
        }
    }
}
