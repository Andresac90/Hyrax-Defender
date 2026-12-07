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

        static bool _checkedHandoff;
        Text _toast;

        void Start()
        {
            // Arriving from the Godot build: carry on with its run (or stay on the menu).
            if (!_checkedHandoff)
            {
                _checkedHandoff = true;
                if (EngineSwitch.TakeHandoff(out RunRecord run) == EngineSwitch.HandoffKind.Run)
                {
                    Session.PendingResume = run;
                    SceneManager.LoadScene(LevelScene);
                    return;
                }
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
        }

        void Update()
        {
            if (GameInput.SwitchEnginePressed)
                SwitchEngine();
        }

        void SwitchEngine()
        {
            string error = EngineSwitch.SwitchTo(EngineSwitch.Godot, Application.dataPath, null);
            if (error != null)
            {
                _toast.text = error;
                return;
            }
            _toast.text = "Switching to Godot...";
            Invoke(nameof(Quit), 0.4f);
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
