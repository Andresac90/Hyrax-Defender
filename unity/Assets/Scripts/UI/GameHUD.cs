using System.Collections;
using System.Collections.Generic;
using HyraxDefender.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace HyraxDefender
{
    /// <summary>In-game HUD plus the pause and results panels. Text comes from the shared HudText.</summary>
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

        Level _level;
        ScoreKeeper _score;
        Coroutine _warningRoutine, _damageRoutine, _toastRoutine;
        bool _paused;
        RectTransform _switchButton;
        Text _toast;
        float _crosshairKick, _scorePulse, _comboPulse, _hitMarker;
        int _shownScore;
        readonly List<(Text text, Vector3 world, float age, float life)> _popups = new List<(Text, Vector3, float, float)>();
        Camera _camera;

        public bool PointerOverButton =>
            _switchButton != null && RectTransformUtility.RectangleContainsScreenPoint(_switchButton, GameInput.PointerPosition);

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
            warningLabel.text = HudText.RushWarning;
            SetGameplayCursor(true);

            var badge = UiKit.Label(transform, "EngineBadge", 20, TextAnchor.LowerLeft, new Color(1f, 1f, 1f, 0.6f));
            UiKit.Pin(badge.rectTransform, Vector2.zero, new Vector2(24f, 72f));
            badge.text = "UNITY";
            var button = UiKit.CornerButton(transform, "Switch to Godot  [Tab]", Vector2.zero,
                new Vector2(24f, 16f), new Vector2(300f, 50f));
            button.onClick.AddListener(() => _level.SwitchEngine());
            _switchButton = (RectTransform)button.transform;
            _toast = UiKit.Label(transform, "Toast", 26, TextAnchor.LowerLeft, new Color(1f, 0.85f, 0.5f));
            UiKit.Pin(_toast.rectTransform, Vector2.zero, new Vector2(24f, 112f));
        }

        public void Bind(Level level)
        {
            _level = level;
            _score = level.Run.Score;
            _score.ScoreChanged += OnScoreChanged;
            _score.ComboChanged += OnComboChanged;
            _score.LivesChanged += OnLivesChanged;
            _score.AmmoChanged += OnAmmoChanged;
            _score.ReloadStateChanged += OnReloadStateChanged;
            _score.Damaged += OnDamaged;
            _score.RushStarted += OnRushStarted;
            _score.RunEnded += OnRunEnded;
            level.Run.Announced += ShowBanner;
        }

        void OnEnable() => LinkDriver.Message += ShowMessage;

        void ShowMessage(string message) => Toast(message);

        void OnDestroy()
        {
            LinkDriver.Message -= ShowMessage;
            if (_score == null)
                return;
            _score.ScoreChanged -= OnScoreChanged;
            _score.ComboChanged -= OnComboChanged;
            _score.LivesChanged -= OnLivesChanged;
            _score.AmmoChanged -= OnAmmoChanged;
            _score.ReloadStateChanged -= OnReloadStateChanged;
            _score.Damaged -= OnDamaged;
            _score.RushStarted -= OnRushStarted;
            _score.RunEnded -= OnRunEnded;
            if (_level != null && _level.Run != null)
                _level.Run.Announced -= ShowBanner;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            crosshair.rectTransform.position = GameInput.PointerPosition;
            if (GameInput.PausePressed && _score != null && _score.RunActive)
                SetPaused(!_paused);

            // Springy HUD: crosshair recoil, score count-up, combo pulse.
            _crosshairKick = Mathf.MoveTowards(_crosshairKick, 0f, dt * 6f);
            _hitMarker = Mathf.MoveTowards(_hitMarker, 0f, dt * 5f);
            crosshair.rectTransform.localScale = Vector3.one * (1f + _crosshairKick * 0.6f);
            crosshair.rectTransform.localRotation = Quaternion.Euler(0f, 0f, _hitMarker * 45f);
            if (!crosshair.Empty)
                crosshair.color = Color.Lerp(Color.white, new Color(1f, 0.8f, 0.2f), _hitMarker);

            if (_score != null && _shownScore != _score.Score)
            {
                int step = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(_score.Score - _shownScore) * dt * 12f));
                _shownScore = (int)Mathf.MoveTowards(_shownScore, _score.Score, step);
                scoreLabel.text = HudText.Score(_shownScore);
            }
            _scorePulse = Mathf.MoveTowards(_scorePulse, 0f, dt * 4f);
            _comboPulse = Mathf.MoveTowards(_comboPulse, 0f, dt * 4f);
            scoreLabel.rectTransform.localScale = Vector3.one * (1f + _scorePulse * 0.3f);
            comboLabel.rectTransform.localScale = Vector3.one * (1f + _comboPulse * 0.5f);
            if (_score != null && _score.Ammo <= 2 && !_score.Reloading)
                ammoLabel.color = Color.Lerp(Color.white, new Color(1f, 0.35f, 0.25f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 12f));
            else
                ammoLabel.color = Color.white;

            UpdatePopups(dt);
        }

        public void SetTrackProgress(float ratio) => trackProgressFill.anchorMax = new Vector2(ratio, 1f);

        public void ShotFired(bool hit)
        {
            _crosshairKick = 1f;
            if (hit)
                _hitMarker = 1f;
        }

        public void DryFire()
        {
            _crosshairKick = 0.4f;
            if (_score.Ammo == 0)
                Toast(HudText.ReloadPrompt, 0.8f);
        }

        public void Toast(string message, float seconds = 2.5f)
        {
            if (_toastRoutine != null)
                StopCoroutine(_toastRoutine);
            _toastRoutine = StartCoroutine(ToastRoutine(message, seconds));
        }

        IEnumerator ToastRoutine(string message, float seconds)
        {
            _toast.text = message;
            yield return new WaitForSecondsRealtime(seconds);
            _toast.text = "";
        }

        /// <summary>Floating score text where something happened.</summary>
        public void ShowFeedback(Feedback feedback, Camera worldCamera)
        {
            _camera = worldCamera;
            string text = feedback.PopupText;
            if (text == null)
                return;
            Color color = feedback.Kind switch
            {
                FeedbackKind.Saved => new Color(0.55f, 1f, 0.55f),
                FeedbackKind.Spooked => new Color(1f, 0.4f, 0.3f),
                FeedbackKind.Captured => new Color(1f, 0.4f, 0.3f),
                FeedbackKind.RushStopped => new Color(1f, 0.6f, 0.2f),
                FeedbackKind.ExtraLife => new Color(0.55f, 1f, 0.55f),
                FeedbackKind.Bonus => new Color(1f, 0.8f, 0.1f),
                _ => feedback.HasBonus ? new Color(1f, 0.75f, 0.2f) : new Color(1f, 0.9f, 0.35f),
            };
            int size = feedback.Kind == FeedbackKind.Bonus || feedback.Kind == FeedbackKind.ExtraLife ? 50
                : feedback.Kind == FeedbackKind.RushStopped || feedback.HasBonus ? 44
                : feedback.Multiplier >= 4 ? 40 : 32;
            var label = UiKit.Label(transform, "Popup", size, TextAnchor.MiddleCenter, color);
            label.text = text;
            label.transform.SetSiblingIndex(0);
            _popups.Add((label, feedback.Point.ToUnity(), 0f, feedback.HasBonus ? 1.2f : 0.9f));
        }

        void UpdatePopups(float dt)
        {
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                var p = _popups[i];
                p.age += dt;
                if (p.age >= p.life || _camera == null)
                {
                    Destroy(p.text.gameObject);
                    _popups.RemoveAt(i);
                    continue;
                }
                float t = p.age / p.life;
                Vector3 screen = _camera.WorldToScreenPoint(p.world + Vector3.up * (t * 1.6f));
                p.text.gameObject.SetActive(screen.z > 0f);
                p.text.rectTransform.position = screen;
                float pop = t < 0.15f ? Mathf.Lerp(0.4f, 1.25f, t / 0.15f) : Mathf.Lerp(1.25f, 1f, (t - 0.15f) / 0.2f);
                p.text.rectTransform.localScale = Vector3.one * pop;
                var c = p.text.color;
                c.a = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
                p.text.color = c;
                _popups[i] = p;
            }
        }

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

        void OnScoreChanged(int score) => _scorePulse = 1f;

        void OnComboChanged(int combo, int multiplier)
        {
            comboLabel.text = HudText.Combo(combo, multiplier);
            if (combo > 0)
                _comboPulse = 1f;
        }

        void OnLivesChanged(int lives) => livesLabel.text = HudText.Lives(lives);

        void OnAmmoChanged(int ammo, int maxAmmo)
        {
            ammoLabel.text = HudText.Ammo(ammo, maxAmmo);
            crosshair.Empty = ammo == 0;
            UpdateReloadPrompt();
        }

        void OnReloadStateChanged(bool reloading) => UpdateReloadPrompt();

        void UpdateReloadPrompt()
        {
            string line = HudText.ReloadLine(_score.Reloading, _score.Ammo);
            reloadLabel.gameObject.SetActive(line != null);
            if (line != null)
                reloadLabel.text = line;
        }

        void OnDamaged()
        {
            if (_damageRoutine != null)
                StopCoroutine(_damageRoutine);
            _damageRoutine = StartCoroutine(DamageFlashRoutine());
        }

        IEnumerator DamageFlashRoutine()
        {
            const float duration = 0.5f;
            Color c = damageFlash.color;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                c.a = Mathf.Lerp(0.55f, 0f, elapsed / duration);
                damageFlash.color = c;
                yield return null;
            }
            c.a = 0f;
            damageFlash.color = c;
        }

        static readonly Color DangerColor = new Color(1f, 0.25f, 0.15f);
        static readonly Color RewardColor = new Color(1f, 0.85f, 0.3f);

        void OnRushStarted() => ShowBanner(HudText.RushWarning, true);

        /// <summary>Big centre banner: red for danger ("STAMPEDE!"), gold for rewards ("COMBO x4!").</summary>
        void ShowBanner(string text, bool danger)
        {
            if (_score != null && !_score.RunActive)
                return;
            warningLabel.text = text;
            warningLabel.color = danger ? DangerColor : RewardColor;
            if (_warningRoutine != null)
                StopCoroutine(_warningRoutine);
            _warningRoutine = StartCoroutine(WarningRoutine());
        }

        IEnumerator WarningRoutine()
        {
            warningLabel.gameObject.SetActive(true);
            for (float elapsed = 0f; elapsed < 1.2f; elapsed += Time.unscaledDeltaTime)
            {
                // Slam in, then throb.
                float scale = elapsed < 0.12f ? Mathf.Lerp(2.2f, 1f, elapsed / 0.12f) : 1f + Mathf.Sin(elapsed * 20f) * 0.06f;
                warningLabel.rectTransform.localScale = Vector3.one * scale;
                SetAlpha(warningLabel, elapsed < 0.9f ? 1f : 1f - (elapsed - 0.9f) / 0.3f);
                yield return null;
            }
            warningLabel.gameObject.SetActive(false);
        }

        void OnRunEnded(RunResults results)
        {
            SetGameplayCursor(false);
            warningLabel.gameObject.SetActive(false);
            reloadLabel.gameObject.SetActive(false);
            resultsTitle.text = HudText.ResultsTitle(results);
            resultsStats.text = HudText.ResultsBody(results);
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
