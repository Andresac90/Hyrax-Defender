using HyraxDefender.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace HyraxDefender
{
    /// <summary>Title screen. Picking a stage drops the player straight into the action.</summary>
    public class MainMenu : MonoBehaviour
    {
        public const string LevelScene = "Level";

        [SerializeField] Transform stageList;
        [Tooltip("Hidden button copied once per stage.")]
        [SerializeField] Button stageButtonTemplate;
        [Tooltip("Shows the description of the stage under the mouse or keyboard focus.")]
        [SerializeField] Text descriptionLabel;
        [SerializeField] Button quitButton;

        Text _toast;
        GameObject _howPanel, _optionsPanel, _center;

        void Start()
        {
            if (LinkDriver.AutoStartStage != null)
            {
                StageDef stage = LinkDriver.AutoStartStage;
                LinkDriver.AutoStartStage = null;
                StartStage(stage);
                return;
            }

            Time.timeScale = 1f;
            Cursor.visible = true;
            stageButtonTemplate.gameObject.SetActive(false);
            descriptionLabel.text = "";

            Button first = null;
            foreach (StageDef stage in Stages.All)
            {
                Button button = Instantiate(stageButtonTemplate, stageList);
                button.name = stage.DisplayName;
                button.gameObject.SetActive(true);
                button.GetComponentInChildren<Text>().text = HudText.StageButton(stage, Session.Board.GetBest(stage.Id));
                button.onClick.AddListener(() => StartStage(stage));
                AddDescriptionTrigger(button, stage.Description);
                if (first == null)
                    first = button;
            }
            quitButton.onClick.AddListener(Quit);
            BuildLook();
            if (first != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(first.gameObject);

            var canvas = GetComponentInParent<Canvas>().transform;
            var badge = UiKit.Label(canvas, "EngineBadge", 22, TextAnchor.LowerLeft, new Color(1f, 1f, 1f, 0.7f));
            UiKit.Pin(badge.rectTransform, Vector2.zero, new Vector2(24f, 20f));
            badge.text = "Running on UNITY";
            var switchButton = UiKit.CornerButton(canvas, "Switch to Godot  [Tab]", new Vector2(1f, 0f), new Vector2(-24f, 20f), new Vector2(320f, 56f));
            switchButton.onClick.AddListener(SwitchEngine);
            _toast = UiKit.Label(canvas, "Toast", 26, TextAnchor.LowerRight, new Color(1f, 0.85f, 0.5f));
            UiKit.Pin(_toast.rectTransform, new Vector2(1f, 0f), new Vector2(-24f, 90f));
            var credits = UiKit.Label(canvas, "Credits", 18, TextAnchor.LowerCenter, new Color(1f, 1f, 1f, 0.65f));
            UiKit.Pin(credits.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 24f));
            credits.text = HudText.Credits;

            AudioDriver.AddButtonSounds(canvas.gameObject);
            AudioDriver.Instance?.PlayMusic(SoundBank.MenuMusic, false);
        }

        // ---------------- menu look (same layout as the Godot menu) ----------------

        void BuildLook()
        {
            var canvas = GetComponentInParent<Canvas>().transform;
            var background = canvas.Find("Background");
            if (background != null)
                background.gameObject.SetActive(false);
            MenuBackdrop.Build(Camera.main);

            // The menu sits in a dark translucent card on the left; the hyraxes bask on the right.
            var vbox = (RectTransform)stageList.parent;
            _center = vbox.gameObject;
            vbox.anchorMin = vbox.anchorMax = new Vector2(0.27f, 0.5f);
            vbox.pivot = new Vector2(0.5f, 0.5f);
            vbox.anchoredPosition = Vector2.zero;
            var card = vbox.gameObject.GetComponent<Image>() ?? vbox.gameObject.AddComponent<Image>();
            card.color = new Color(0.08f, 0.05f, 0.03f, 0.62f);
            card.raycastTarget = false;
            if (vbox.GetComponent<VerticalLayoutGroup>() is VerticalLayoutGroup layout)
                layout.padding = new RectOffset(48, 48, 28, 28);
            var fit = vbox.GetComponent<ContentSizeFitter>() ?? vbox.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            // A chunky outlined title with a drop shadow, like the Godot menu.
            if (vbox.Find("Title")?.GetComponent<Text>() is Text title)
            {
                title.fontStyle = FontStyle.Bold;
                title.horizontalOverflow = HorizontalWrapMode.Overflow; // bold is wider; never truncate
                title.verticalOverflow = VerticalWrapMode.Overflow;
                // One Outline only: each effect copies every vertex 5x, and stacking them
                // overflows the UI vertex limit (the title then vanishes).
                var edge = title.gameObject.AddComponent<Outline>();
                edge.effectColor = new Color(0.25f, 0.12f, 0.04f);
                edge.effectDistance = new Vector2(4f, -4f);
                var shadow = title.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
                shadow.effectDistance = new Vector2(0f, -8f);
            }
            var controls = vbox.Find("Controls");
            if (controls != null)
                controls.gameObject.SetActive(false);

            var row = new GameObject("MoreButtons", typeof(RectTransform)).AddComponent<HorizontalLayoutGroup>();
            row.transform.SetParent(vbox, false);
            row.transform.SetSiblingIndex(quitButton.transform.GetSiblingIndex());
            row.spacing = 16f;
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = ((RectTransform)quitButton.transform).sizeDelta.y;
            CopyButton("How to Play", row.transform, () => ShowPanel(_howPanel));
            CopyButton("Options", row.transform, () => ShowPanel(_optionsPanel));

            _howPanel = BuildPanel(canvas, HudText.HowToPlayTitle, out var howBox);
            var howText = UiKit.Label(howBox, "Text", 22, TextAnchor.UpperLeft, new Color(1f, 0.95f, 0.85f));
            howText.text = HudText.HowToPlay;
            howText.gameObject.AddComponent<LayoutElement>().preferredWidth = 760f;
            howText.horizontalOverflow = HorizontalWrapMode.Wrap;
            CopyButton("Back", howBox, () => ShowPanel(null));

            _optionsPanel = BuildPanel(canvas, "OPTIONS", out var optionsBox);
            AddSlider(optionsBox, "Music", GameSettings.MusicVolume, v => { GameSettings.MusicVolume = v; GameSettings.Save(); });
            AddSlider(optionsBox, "Sound effects", GameSettings.SfxVolume, v =>
            {
                GameSettings.SfxVolume = v;
                GameSettings.Save();
                AudioDriver.Instance?.Play(SoundBank.Awawa[0], 0.7f);
            });
            var shake = DefaultControls.CreateToggle(new DefaultControls.Resources());
            shake.transform.SetParent(optionsBox, false);
            shake.AddComponent<LayoutElement>().preferredHeight = 40f;
            var toggle = shake.GetComponent<Toggle>();
            toggle.isOn = GameSettings.ScreenShake;
            toggle.onValueChanged.AddListener(on => { GameSettings.ScreenShake = on; GameSettings.Save(); });
            var toggleLabel = shake.GetComponentInChildren<Text>();
            toggleLabel.text = "  Screen shake";
            toggleLabel.font = UiKit.Font;
            toggleLabel.fontSize = 26;
            toggleLabel.color = Color.white;
            toggleLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            CopyButton("Back", optionsBox, () => ShowPanel(null));
        }

        Button CopyButton(string caption, Transform parent, UnityEngine.Events.UnityAction onClick)
        {
            var button = Instantiate(quitButton, parent);
            button.name = caption;
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(onClick);
            button.GetComponentInChildren<Text>().text = caption;
            var element = button.GetComponent<LayoutElement>() ?? button.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = 220f;
            element.preferredHeight = 52f;
            return button;
        }

        static GameObject BuildPanel(Transform canvas, string title, out Transform box)
        {
            var panel = new GameObject(title + "Panel", typeof(RectTransform));
            panel.transform.SetParent(canvas, false);
            var rect = (RectTransform)panel.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            panel.AddComponent<Image>().color = new Color(0.08f, 0.05f, 0.03f, 0.9f);
            var layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(48, 48, 32, 32);
            layout.spacing = 20f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            var fitter = panel.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            layout.childControlWidth = layout.childControlHeight = true;
            var heading = UiKit.Label(panel.transform, "Heading", 48, TextAnchor.MiddleCenter, new Color(1f, 0.88f, 0.6f));
            heading.text = title;
            panel.SetActive(false);
            box = panel.transform;
            return panel;
        }

        static void AddSlider(Transform box, string caption, float value, UnityEngine.Events.UnityAction<float> changed)
        {
            var row = new GameObject(caption, typeof(RectTransform)).AddComponent<HorizontalLayoutGroup>();
            row.transform.SetParent(box, false);
            row.spacing = 20f;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;
            var label = UiKit.Label(row.transform, "Label", 26, TextAnchor.MiddleLeft, Color.white);
            label.text = caption;
            label.gameObject.AddComponent<LayoutElement>().preferredWidth = 240f;
            var sliderObject = DefaultControls.CreateSlider(new DefaultControls.Resources());
            sliderObject.transform.SetParent(row.transform, false);
            var element = sliderObject.AddComponent<LayoutElement>();
            element.preferredWidth = 360f;
            element.preferredHeight = 30f;
            var slider = sliderObject.GetComponent<Slider>();
            slider.value = value;
            slider.onValueChanged.AddListener(changed);
            foreach (var image in sliderObject.GetComponentsInChildren<Image>())
                image.color = image.name == "Handle" ? new Color(1f, 0.85f, 0.5f) : image.name == "Fill" ? new Color(0.95f, 0.6f, 0.25f) : new Color(1f, 1f, 1f, 0.25f);
        }

        void ShowPanel(GameObject panel)
        {
            _howPanel.SetActive(panel == _howPanel);
            _optionsPanel.SetActive(panel == _optionsPanel);
            _center.SetActive(panel == null);
            AudioDriver.AddButtonSounds(GetComponentInParent<Canvas>().gameObject);
            var first = panel != null ? panel.GetComponentInChildren<Selectable>() : stageList.GetComponentInChildren<Button>();
            if (first != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(first.gameObject);
        }

        void Update()
        {
            if (GameInput.SwitchEnginePressed && !LinkDriver.Switching)
                SwitchEngine();
        }

        void SwitchEngine() => LinkDriver.Instance?.RequestSwitch(null);

        void OnEnable() => LinkDriver.Message += ShowMessage;

        void OnDisable() => LinkDriver.Message -= ShowMessage;

        void ShowMessage(string message)
        {
            if (_toast != null)
                _toast.text = message;
        }

        void StartStage(StageDef stage)
        {
            Session.SelectedStage = stage;
            SceneManager.LoadScene(LevelScene);
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // A label shows the stage description (Godot shows a tooltip).
        void AddDescriptionTrigger(Button button, string description)
        {
            var trigger = button.gameObject.AddComponent<EventTrigger>();
            foreach (var type in new[] { EventTriggerType.PointerEnter, EventTriggerType.Select })
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddListener(_ => descriptionLabel.text = description);
                trigger.triggers.Add(entry);
            }
        }
    }
}
