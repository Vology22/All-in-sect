using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AllInSect
{
    internal static class PokerUiKit
    {
        internal static readonly Color Ink = new Color32(8, 18, 17, 255);
        internal static readonly Color Surface = new Color32(15, 31, 28, 246);
        internal static readonly Color Raised = new Color32(24, 45, 39, 255);
        internal static readonly Color Gold = new Color32(211, 174, 104, 255);
        internal static readonly Color PaleGold = new Color32(244, 221, 168, 255);
        internal static readonly Color Cream = new Color32(239, 234, 215, 255);
        internal static readonly Color Muted = new Color32(145, 161, 150, 255);
        internal static readonly Color Green = new Color32(61, 157, 113, 255);
        internal static readonly Color Red = new Color32(174, 70, 66, 255);

        private static Sprite rounded;
        private static TMP_FontAsset font;

        internal static TMP_FontAsset UiFont
        {
            get
            {
                if (font != null) return font;
                font = TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null;
                if (font == null)
                {
                    var source = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    font = TMP_FontAsset.CreateFontAsset(source);
                }
                return font;
            }
        }

        internal static RectTransform Rect(Transform parent, string name)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            var rect = gameObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        internal static RectTransform Anchor(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        internal static RectTransform Center(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        internal static RectTransform Stretch(RectTransform rect, float left, float top, float right, float bottom)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            return rect;
        }

        internal static Image Image(Transform parent, string name, Color color, bool roundedCorners = false)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            if (roundedCorners)
            {
                image.sprite = Rounded;
                image.type = UnityEngine.UI.Image.Type.Sliced;
            }
            return image;
        }

        internal static Image Panel(Transform parent, string name, Color color)
        {
            var image = Image(parent, name, color, true);
            var shadow = image.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, .5f);
            shadow.effectDistance = new Vector2(0, -7);
            return image;
        }

        internal static TextMeshProUGUI Text(Transform parent, string name, string value, float size,
            Color color, TextAlignmentOptions alignment = TextAlignmentOptions.Left)
        {
            var text = Rect(parent, name).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = UiFont;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Truncate;
            text.raycastTarget = false;
            return text;
        }

        internal static Button Button(Transform parent, string name, string label, Vector2 position, Vector2 size,
            Color background, Color foreground, Action clicked, bool primary = false)
        {
            var image = Image(parent, name, background, true);
            Center(image.rectTransform, position, size);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => clicked());
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1);
            colors.pressedColor = new Color(.78f, .78f, .78f, 1);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(.48f, .48f, .48f, .55f);
            colors.fadeDuration = .12f;
            button.colors = colors;
            var text = Text(image.transform, "Label", label, primary ? 22 : 19, foreground, TextAlignmentOptions.Center);
            text.fontStyle = FontStyles.Bold;
            text.characterSpacing = primary ? 5 : 2;
            Stretch(text.rectTransform, 8, 0, 8, 0);
            return button;
        }

        internal static TMP_InputField Input(Transform parent, string name, string value, string placeholder,
            Vector2 position, Vector2 size, TMP_FontAsset fontAsset)
        {
            var background = Image(parent, name, new Color32(7, 18, 16, 255), true);
            Center(background.rectTransform, position, size);
            background.raycastTarget = true;
            var border = Image(background.transform, "Border", new Color(Gold.r, Gold.g, Gold.b, .42f), true);
            Stretch(border.rectTransform, 0, 0, 0, 0);
            border.transform.SetAsFirstSibling();
            var inner = Image(background.transform, "Inset", new Color32(8, 21, 18, 255), true);
            Stretch(inner.rectTransform, 2, 2, 2, 2);

            var viewport = Rect(background.transform, "Text Area");
            Stretch(viewport, 18, 6, 18, 6);
            var mask = viewport.gameObject.AddComponent<RectMask2D>();
            mask.padding = new Vector4(-2, -2, -2, -2);

            var text = Text(viewport, "Text", value, 20, Cream);
            Stretch(text.rectTransform, 0, 0, 0, 0);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.font = fontAsset;
            var hint = Text(viewport, "Placeholder", placeholder, 20, new Color(Muted.r, Muted.g, Muted.b, .5f));
            Stretch(hint.rectTransform, 0, 0, 0, 0);
            hint.font = fontAsset;
            hint.fontStyle = FontStyles.Italic;

            var input = background.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = viewport;
            input.textComponent = text;
            input.placeholder = hint;
            input.fontAsset = fontAsset;
            input.text = value;
            input.caretColor = PaleGold;
            input.customCaretColor = true;
            input.selectionColor = new Color(Gold.r, Gold.g, Gold.b, .35f);
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.contentType = TMP_InputField.ContentType.Standard;
            return input;
        }

        internal static void Line(Transform parent, Vector2 position, Vector2 size, Color color)
        {
            var line = Image(parent, "Divider", color);
            Center(line.rectTransform, position, size);
        }

        private static Sprite Rounded
        {
            get
            {
                if (rounded != null) return rounded;
                const int size = 64;
                const float radius = 15;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                var pixels = new Color32[size * size];
                for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    float closestX = Mathf.Clamp(x + .5f, radius, size - radius);
                    float closestY = Mathf.Clamp(y + .5f, radius, size - radius);
                    float distance = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(closestX, closestY));
                    byte alpha = (byte)(Mathf.Clamp01(radius + .25f - distance) * 255);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
                texture.SetPixels32(pixels);
                texture.Apply();
                rounded = Sprite.Create(texture, new UnityEngine.Rect(0, 0, size, size), new Vector2(.5f, .5f),
                    100, 0, SpriteMeshType.FullRect, new Vector4(18, 18, 18, 18));
                rounded.hideFlags = HideFlags.HideAndDontSave;
                return rounded;
            }
        }
    }
}
