using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace HyraxDefender
{
    /// <summary>In-game HUD plus the pause and results panels. Listens to GameState events.</summary>
    public class GameHUD : MonoBehaviour
    {
        public const string MainMenuScene = "MainMenu";

        /// <summary>Frame the game was unpaused on, so that click doesn't also fire a shot.</summary>
        public static int LastUnpauseFrame { get; private set; } = -1;

        [SerializeField] Text scoreLabel;
        [SerializeField] Text comboLabel;
        [SerializeField] Text livesLabel;
        [SerializeField] Text ammoLabel;
        [SerializeField] Text reloadLabel;
        [SerializeField] Text warningLabel;
        [SerializeField] RectTransform trackProgressFill;
        [SerializeField] Image damageFlash;
        [SerializeField] Crosshair crosshair;

        [Header("Pause panel")]
        [SerializeField] GameObject pausePanel;
        [SerializeField] Button resumeButton;
        [SerializeField] Button pauseRestartButton;
        [SerializeField] Button pauseMenuButton;

        [Header("Results panel")]
        [SerializeField] GameObject resultsPanel;
        [SerializeField] Text resultsTitle;
        [SerializeField] Text resultsStats;
        [SerializeField] Button retryButton;
        [SerializeField] Button resultsMenuButton;

        Coroutine _warningRoutine;
        Coroutine _damageRoutine;
        bool _paused;

        GameState State => GameState.Instance;

        void Awake()
        {
            resumeButton.onClick.AddListener(() => SetPaused(false));
            pauseRestartButton.onClick.AddListener(Restart);
            pauseMenuButton.onClick.AddListener(GoToMenu);
            retryButton.onClick.AddListener(Restart);
            resultsMenuButton.onClick.AddListener(GoToMenu);

            pausePanel.SetActive(false);
            resultsPanel.SetActive(false);
            warningLabel.gameObject.SetActive(false);
            SetGameplayCursor(true);
        }

        void OnEnable()
        {
            State.ScoreChanged += OnScoreChanged;
            State.ComboChanged += OnComboChanged;
            State.LivesChanged += OnLivesChanged;
            State.AmmoChanged += OnAmmoChanged;
            State.ReloadStateChanged += OnReloadStateChanged;
            State.Damaged += OnDamaged;
            State.RushStarted += OnRushStarted;
            State.RunEnded += OnRunEnded;
        }

        void OnDisable()
        {
            if (GameState.Instance == null)
                return;
            State.ScoreChanged -= OnScoreChanged;
            State.ComboChanged -= OnComboChanged;
            State.LivesChanged -= OnLivesChanged;
            State.AmmoChanged -= OnAmmoChanged;
            State.ReloadStateChanged -= OnReloadStateChanged;
            State.Damaged -= OnDamaged;
            State.RushStarted -= OnRushStarted;
            State.RunEnded -= OnRunEnded;
        }

        void Update()
        {
            crosshair.rectTransform.position = GameInput.PointerPosition;
            if (GameInput.PausePressed && State.RunActive)
                SetPaused(!_paused);
        }

        public void SetTrackProgress(float ratio) => trackProgressFill.anchorMax = new Vector2(ratio, 1f);

        void SetPaused(bool paused)
        {
            _paused = paused;
            Time.timeScale = paused ? 0f : 1f;
            pausePanel.SetActive(paused);
            SetGameplayCursor(!paused);
            if (paused)
                Select(resumeButton);
            else
                LastUnpauseFrame = Time.frameCount;
        }

        void SetGameplayCursor(bool gameplay)
        {
            Cursor.visible = !gameplay;
            crosshair.gameObject.SetActive(gameplay);
        }

        void Restart()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void GoToMenu()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(MainMenuScene);
        }

        void OnScoreChanged(int score) => scoreLabel.text = score.ToString();

        void OnComboChanged(int combo, int multiplier) => comboLabel.text = $"x{multiplier}   combo {combo}";

        void OnLivesChanged(int lives) => livesLabel.text = $"LIVES  {lives}";

        void OnAmmoChanged(int ammo, int maxAmmo)
        {
            ammoLabel.text = $"AMMO  {ammo} / {maxAmmo}";
            crosshair.Empty = ammo == 0;
            UpdateReloadPrompt();
        }

        void OnReloadStateChanged(bool reloading) => UpdateReloadPrompt();

        void UpdateReloadPrompt()
        {
            if (State.Reloading)
            {
                reloadLabel.text = "RELOADING...";
                reloadLabel.gameObject.SetActive(true);
            }
            else if (State.Ammo == 0)
            {
                reloadLabel.text = "RELOAD!   Right-click / Space";
                reloadLabel.gameObject.SetActive(true);
            }
            else
            {
                reloadLabel.gameObject.SetActive(false);
            }
        }

        void OnDamaged()
        {
            if (_damageRoutine != null)
                StopCoroutine(_damageRoutine);
            _damageRoutine = StartCoroutine(DamageFlashRoutine());
        }

        IEnumerator DamageFlashRoutine()
        {
            const float duration = 0.4f;
            Color c = damageFlash.color;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                c.a = Mathf.Lerp(0.45f, 0f, elapsed / duration);
                damageFlash.color = c;
                yield return null;
            }
            c.a = 0f;
            damageFlash.color = c;
        }

        void OnRushStarted()
        {
            if (_warningRoutine != null)
                StopCoroutine(_warningRoutine);
            _warningRoutine = StartCoroutine(WarningRoutine());
        }

        IEnumerator WarningRoutine()
        {
            SetAlpha(warningLabel, 1f);
            warningLabel.gameObject.SetActive(true);
            yield return new WaitForSecondsRealtime(0.9f);
            const float fade = 0.3f;
            for (float elapsed = 0f; elapsed < fade; elapsed += Time.unscaledDeltaTime)
            {
                SetAlpha(warningLabel, 1f - elapsed / fade);
                yield return null;
            }
            warningLabel.gameObject.SetActive(false);
        }

        void OnRunEnded(RunResults results)
        {
            SetGameplayCursor(false);
            warningLabel.gameObject.SetActive(false);
            reloadLabel.gameObject.SetActive(false);

            resultsTitle.text = results.cleared ? "STAGE CLEAR!" : "COLONY OVERRUN";
            string rankLine = results.rank == 0 ? "NEW HIGH SCORE!"
                : results.rank > 0 ? $"#{results.rank + 1} on the board   (best {results.best})"
                : $"Best:  {results.best}";
            resultsStats.text = string.Join("\n",
                results.stageName,
                "",
                $"Score:  {results.score}",
                $"Accuracy:  {Mathf.RoundToInt(results.accuracy * 100f)}%   (+{results.accuracyBonus})",
                $"Best combo:  {results.maxCombo}   (+{results.comboBonus})",
                $"Hyraxes saved:  {results.saved} / {results.spawned}   (+{results.saveBonus})",
                "",
                $"FINAL SCORE:  {results.finalScore}",
                rankLine);
            resultsPanel.SetActive(true);
            Select(retryButton);
        }

        static void SetAlpha(Graphic graphic, float alpha)
        {
            Color c = graphic.color;
            c.a = alpha;
            graphic.color = c;
        }

        static void Select(Selectable selectable)
        {
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(selectable.gameObject);
        }
    }
}
