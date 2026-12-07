using UnityEngine;
using UnityEngine.UI;

namespace HyraxDefender
{
    /// <summary>Small helpers for UI built in code (engine badge, switch button, popups).</summary>
    public static class UiKit
    {
        static Font _font;
        public static Font Font => _font ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static Text Label(Transform parent, string name, int size, TextAnchor anchor, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = Font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        /// <summary>A button pinned to a screen corner (anchor 0..1), with its pivot on that corner.</summary>
        public static Button CornerButton(Transform parent, string caption, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            var go = new GameObject("SwitchEngineButton", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
            var image = go.AddComponent<Image>();
            image.color = new Color(0.12f, 0.1f, 0.08f, 0.85f);
            var button = go.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1f, 0.85f, 0.5f);
            colors.pressedColor = new Color(1f, 0.7f, 0.3f);
            button.colors = colors;
            var label = Label(go.transform, "Label", 24, TextAnchor.MiddleCenter, Color.white);
            var labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            label.text = caption;
            return button;
        }

        public static void Pin(RectTransform rect, Vector2 anchor, Vector2 offset)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = offset;
        }
    }
}
