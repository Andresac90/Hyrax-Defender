using HyraxDefender.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace HyraxDefender
{
    /// <summary>Builds the menu-style screens in code, so every scene shares one look.</summary>
    public static class ScreenKit
    {
        static readonly Color CardColor = new Color(0.08f, 0.05f, 0.03f, 0.72f);
        static readonly Color TitleColor = new Color(1f, 0.88f, 0.6f);

        /// <summary>Camera, basking-hyrax backdrop, canvas and event system for a menu scene.</summary>
        public static Transform Scene()
        {
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.gameObject.AddComponent<AudioListener>();   
            MenuBackdrop.Build(camera);
            if (EventSystem.current == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var canvas = new GameObject("Canvas").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvas.gameObject.AddComponent<GraphicRaycaster>();
            AudioDriver.Instance?.PlayMusic(SoundBank.MenuMusic, false);
            return canvas.transform;
        }

        /// <summary>A dark card with a big title; children stack top to bottom.</summary>
        public static Transform Card(Transform canvas, string title, float x = 0.5f)
        {
            var card = new GameObject(title + "Card", typeof(RectTransform), typeof(VerticalLayoutGroup));
            card.transform.SetParent(canvas, false);
            var layout = card.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 18f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            var heading = UiKit.Label(card.transform, "Title", 64, TextAnchor.MiddleCenter, TitleColor);
            heading.text = title;
            StyleCard((RectTransform)card.transform, x);
            return card.transform;
        }

        /// <summary>The card look shared with the main menu (which has its card in the scene).</summary>
        public static void StyleCard(RectTransform card, float x)
        {
            card.anchorMin = card.anchorMax = new Vector2(x, 0.5f);
            card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
            var image = card.GetComponent<Image>() ?? card.gameObject.AddComponent<Image>();
            image.color = CardColor;
            image.raycastTarget = false;
            if (card.GetComponent<VerticalLayoutGroup>() is VerticalLayoutGroup layout)
                layout.padding = new RectOffset(48, 48, 28, 28);
            var fit = card.GetComponent<ContentSizeFitter>() ?? card.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            if (card.Find("Title")?.GetComponent<Text>() is Text title)
            {
                title.fontStyle = FontStyle.Bold;
                // One Outline only: each effect copies every vertex, and stacking them overflows the UI vertex limit.
                var shadow = title.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
                shadow.effectDistance = new Vector2(0f, -6f);
            }
        }

        public static Text Text(Transform parent, string text, int size = 26, float width = 0f)
        {
            var label = UiKit.Label(parent, "Text", size, TextAnchor.UpperLeft, new Color(1f, 0.95f, 0.85f));
            label.text = text;
            if (width > 0f)
            {
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
                label.gameObject.AddComponent<LayoutElement>().preferredWidth = width;
            }
            return label;
        }

        public static Button Button(Transform parent, string caption, UnityEngine.Events.UnityAction onClick, float width = 340f)
        {
            var button = UiKit.CornerButton(parent, caption, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, 60f));
            button.name = caption;
            button.GetComponentInChildren<Text>().fontSize = 30;
            var element = button.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.preferredHeight = 60f;
            button.onClick.AddListener(onClick);
            return button;
        }

        /// <summary>A button that flips a setting, saves it, and reads "Caption:  ON" / "Caption:  OFF".</summary>
        public static Button Toggle(Transform parent, string caption, System.Func<bool> get, System.Action<bool> set)
        {
            Button button = null;
            button = Button(parent, "", () =>
            {
                set(!get());
                GameSettings.Save();
                AudioDriver.Instance?.Play(SoundBank.Awawa[0], 0.7f);
                SetToggleLabel(button, caption, get());
            }, 520f);
            SetToggleLabel(button, caption, get());
            return button;
        }

        static void SetToggleLabel(Button button, string caption, bool on) =>
            button.GetComponentInChildren<Text>().text = $"{caption}:  {(on ? "ON" : "OFF")}";

        /// <summary>A row of buttons side by side.</summary>
        public static Transform Row(Transform parent)
        {
            var row = new GameObject("Row", typeof(RectTransform)).AddComponent<HorizontalLayoutGroup>();
            row.transform.SetParent(parent, false);
            row.spacing = 16f;
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;
            return row.transform;
        }

        public static void Select(Selectable first)
        {
            AudioDriver.AddButtonSounds(first.GetComponentInParent<Canvas>().gameObject);
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(first.gameObject);
        }

        public static void Load(string scene)
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(scene);
        }
    }
}
