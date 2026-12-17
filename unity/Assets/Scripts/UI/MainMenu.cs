using HyraxDefender.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace HyraxDefender
{
    /// <summary>Title screen: Play, Instructions, Options and Exit, over the basking hyraxes.</summary>
    public class MainMenu : MonoBehaviour
    {
        [SerializeField] Transform stageList;
        [Tooltip("Hidden button copied for each menu entry.")]
        [SerializeField] Button stageButtonTemplate;
        [SerializeField] Text descriptionLabel;
        [SerializeField] Button quitButton;

        Text _toast;

        void Start()
        {
            if (LinkDriver.AutoStartStage != null)
            {
                Session.SelectedStage = LinkDriver.AutoStartStage;
                LinkDriver.AutoStartStage = null;
                SceneManager.LoadScene(Session.LevelScene(Session.SelectedStage));
                return;
            }

            Time.timeScale = 1f;
            Cursor.visible = true;
            stageButtonTemplate.gameObject.SetActive(false);
            quitButton.gameObject.SetActive(false);

            StageDef stage = Session.PlayStage;
            descriptionLabel.text = $"{stage.Difficulty}: {stage.DisplayName}   Best {Session.Board.GetBest(stage.Id)}\n" +
                                    (GameSettings.Players == 2 ? "2 players (co-op)" : "1 player");
            Button play = AddButton("Play", () => SceneManager.LoadScene(Session.LevelScene(Session.PlayStage)));
            AddButton("Instructions", () => SceneManager.LoadScene(Session.InstructionsScene));
            AddButton("Options", () => SceneManager.LoadScene(Session.OptionsScene));
            if (Application.platform != RuntimePlatform.WebGLPlayer) // a browser tab can't quit itself
                AddButton("Exit", Quit);
            BuildLook();
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(play.gameObject);

            var canvas = GetComponentInParent<Canvas>().transform;
            var badge = UiKit.Label(canvas, "EngineBadge", 22, TextAnchor.LowerLeft, new Color(1f, 1f, 1f, 0.7f));
            UiKit.Pin(badge.rectTransform, Vector2.zero, new Vector2(24f, 20f));
            badge.text = "Running on UNITY";
            if (LinkDriver.Instance != null) // no engine switch in the web build
            {
                var switchButton = UiKit.CornerButton(canvas, "Switch to Godot  [Tab]", new Vector2(1f, 0f), new Vector2(-24f, 20f), new Vector2(320f, 56f));
                switchButton.onClick.AddListener(SwitchEngine);
            }
            _toast = UiKit.Label(canvas, "Toast", 26, TextAnchor.LowerRight, new Color(1f, 0.85f, 0.5f));
            UiKit.Pin(_toast.rectTransform, new Vector2(1f, 0f), new Vector2(-24f, 90f));

            AudioDriver.AddButtonSounds(canvas.gameObject);
            AudioDriver.Instance?.PlayMusic(SoundBank.MenuMusic, false);
        }

        Button AddButton(string caption, UnityEngine.Events.UnityAction onClick)
        {
            Button button = Instantiate(stageButtonTemplate, stageList);
            button.name = caption;
            button.gameObject.SetActive(true);
            button.GetComponentInChildren<Text>().text = caption;
            button.onClick.AddListener(onClick);
            return button;
        }

        // Same layout as the Godot menu: a dark card on the left, the hyraxes bask on the right.
        void BuildLook()
        {
            var canvas = GetComponentInParent<Canvas>().transform;
            var background = canvas.Find("Background");
            if (background != null)
                background.gameObject.SetActive(false);
            MenuBackdrop.Build(Camera.main);
            ScreenKit.StyleCard((RectTransform)stageList.parent, 0.27f);
            foreach (var text in stageList.parent.GetComponentsInChildren<Text>())
                if (text.text == "Choose a stage" || text.name == "Controls")
                    text.gameObject.SetActive(false);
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

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
