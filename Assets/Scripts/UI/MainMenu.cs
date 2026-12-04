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

        [Tooltip("Stages listed on the menu, top to bottom.")]
        [SerializeField] StageData[] stages;
        [SerializeField] Transform stageList;
        [Tooltip("Hidden button copied once per stage.")]
        [SerializeField] Button stageButtonTemplate;
        [Tooltip("Shows the description of the stage under the mouse or keyboard focus.")]
        [SerializeField] Text descriptionLabel;
        [SerializeField] Button quitButton;

        void Start()
        {
            Time.timeScale = 1f;
            Cursor.visible = true;
            stageButtonTemplate.gameObject.SetActive(false);
            descriptionLabel.text = "";

            Button first = null;
            foreach (StageData stage in stages)
            {
                Button button = Instantiate(stageButtonTemplate, stageList);
                button.name = stage.displayName;
                button.gameObject.SetActive(true);
                button.GetComponentInChildren<Text>().text =
                    $"{stage.displayName}      Best: {HighScores.GetBest(stage.id)}";
                button.onClick.AddListener(() => StartStage(stage));
                AddDescriptionTrigger(button, stage.description);
                if (first == null)
                    first = button;
            }
            quitButton.onClick.AddListener(Quit);
            if (first != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(first.gameObject);
        }

        void StartStage(StageData stage)
        {
            GameState.Instance.Stage = stage;
            SceneManager.LoadScene(LevelScene);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // Godot showed the description as a tooltip; uGUI has none, so a label shows it instead.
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
