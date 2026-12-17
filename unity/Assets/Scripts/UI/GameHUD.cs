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
        const string MainMenuScene = Session.MainMenuScene;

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
        bool _paused, _optionsOpen;
        GameObject _optionsPanel;
        Button _optionsButton, _optionsFirst;
        RectTransform _switchButton;
        Text _toast;
        float _scorePulse, _comboPulse;
        readonly float[] _kick = new float[2], _hitMarker = new float[2];
        Crosshair _crosshair2;
        Text _ammo2, _whistles;
        readonly List<Text> _aiLabels = new List<Text>();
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
            BuildPauseOptions();
            resultsPanel.SetActive(false);
            warningLabel.gameObject.SetActive(false);
            warningLabel.text = HudText.RushWarning;
            SetGameplayCursor(true);

            var badge = UiKit.Label(transform, "EngineBadge", 20, TextAnchor.LowerLeft, new Color(1f, 1f, 1f, 0.6f));
            UiKit.Pin(badge.rectTransform, Vector2.zero, new Vector2(24f, 72f));
            badge.text = "UNITY";
            if (LinkDriver.Instance != null) // no engine switch in the web build
            {
                var button = UiKit.CornerButton(transform, "Switch to Godot  [Tab]", Vector2.zero,
                    new Vector2(24f, 16f), new Vector2(300f, 50f));
                button.onClick.AddListener(() => _level.SwitchEngine());
                _switchButton = (RectTransform)button.transform;
            }
            _toast = UiKit.Label(transform, "Toast", 26, TextAnchor.LowerLeft, new Color(1f, 0.85f, 0.5f));
            UiKit.Pin(_toast.rectTransform, Vector2.zero, new Vector2(24f, 112f));

            // Player 2 (co-op): an orange crosshair and their own pellet count above player 1's.
            _crosshair2 = Instantiate(crosshair, crosshair.transform.parent);
            _crosshair2.name = "Crosshair P2";
            _crosshair2.Ready = new Color(1f, 0.6f, 0.15f);
            _crosshair2.Empty = false;
            _ammo2 = Instantiate(ammoLabel, ammoLabel.transform.parent);
            _ammo2.rectTransform.anchoredPosition += new Vector2(0f, 44f);
            _whistles = Instantiate(ammoLabel, ammoLabel.transform.parent);
            _whistles.rectTransform.anchoredPosition += new Vector2(0f, 88f);
            _whistles.color = new Color(0.75f, 0.9f, 1f);
        }

        public void Bind(Level level)
        {
            _level = level;
            _score = level.Run.Score;
            _camera = Camera.main;
            _score.ScoreChanged += OnScoreChanged;
            _score.ComboChanged += OnComboChanged;
            _score.LivesChanged += OnLivesChanged;
            _score.AmmoChanged += OnAmmoChanged;
            _score.ReloadStateChanged += OnReloadStateChanged;
            _score.Damaged += OnDamaged;
            _score.RushStarted += OnRushStarted;
            _score.RunEnded += OnRunEnded;
            _score.PlayerAmmoChanged += OnPlayerAmmoChanged;
            level.Run.Announced += ShowBanner;
            bool coop = level.Run.Players == 2;
            _crosshair2.gameObject.SetActive(coop);
            _ammo2.gameObject.SetActive(coop);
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
            _score.PlayerAmmoChanged -= OnPlayerAmmoChanged;
            if (_level != null && _level.Run != null)
                _level.Run.Announced -= ShowBanner;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            crosshair.rectTransform.position = _level != null ? _level.Player1Screen : GameInput.PointerPosition;
            if (GameInput.PausePressed && _score != null && _score.RunActive)
            {
                if (_optionsOpen)
                    SetOptionsOpen(false); // Esc / Start steps back out of Options first
                else
                    SetPaused(!_paused);
            }

            if (_level != null && _crosshair2.gameObject.activeSelf)
                _crosshair2.rectTransform.position = _level.Player2Screen;

            // Springy HUD: crosshair recoil, score count-up, combo pulse.
            Animate(crosshair, 0, dt);
            Animate(_crosshair2, 1, dt);
            if (_score != null)
                _whistles.text = HudText.Whistles(_score.Whistles) +
                                 (_score.Bottomless(_level.Run.Elapsed) ? "   BOTTOMLESS!" : "");
            UpdateAiLabels();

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

        void Animate(Crosshair reticle, int player, float dt)
        {
            _kick[player] = Mathf.MoveTowards(_kick[player], 0f, dt * 6f);
            _hitMarker[player] = Mathf.MoveTowards(_hitMarker[player], 0f, dt * 5f);
            reticle.rectTransform.localScale = Vector3.one * (1f + _kick[player] * 0.6f);
            reticle.rectTransform.localRotation = Quaternion.Euler(0f, 0f, _hitMarker[player] * 45f);
            if (!reticle.Empty)
                reticle.color = Color.Lerp(reticle.Ready, new Color(1f, 0.8f, 0.2f), _hitMarker[player]);
        }

        public void ShotFired(bool hit, int player = 0)
        {
            _kick[player] = 1f;
            if (hit)
                _hitMarker[player] = 1f;
        }

        public void DryFire(int player = 0)
        {
            _kick[player] = 0.4f;
            if (_score.AmmoOf(player) == 0)
                Toast(HudText.ReloadPrompt, 0.8f);
        }

        void OnPlayerAmmoChanged(int player, int ammo, int maxAmmo)
        {
            if (player != 1)
                return;
            _ammo2.text = "P2 " + HudText.Ammo(ammo, maxAmmo);
            _crosshair2.Empty = ammo == 0;
        }

        /// <summary>AI debug view: each NPC's current state machine / behaviour tree state above it.</summary>
        void UpdateAiLabels()
        {
            int used = 0;
            if (_level != null && _level.AiDebug && _camera != null)
                foreach (var actor in _level.Run.Actors)
                {
                    string text = actor is Core.Predator p ? $"BT: {p.Brain}" : actor is Core.Hyrax h && h.IsVulnerable ? $"FSM: {h.StateName}" : null;
                    if (text == null)
                        continue;
                    Vector3 screen = _camera.WorldToScreenPoint((actor.Position + Vec3.Up * 1.8f).ToUnity());
                    if (screen.z <= 0f)
                        continue;
                    if (used == _aiLabels.Count)
                        _aiLabels.Add(UiKit.Label(transform, "AiLabel", 28, TextAnchor.MiddleCenter, new Color(0.6f, 1f, 1f)));
                    _aiLabels[used].text = text;
                    _aiLabels[used].rectTransform.position = screen;
                    _aiLabels[used++].gameObject.SetActive(true);
                }
            for (int i = used; i < _aiLabels.Count; i++)
                _aiLabels[i].gameObject.SetActive(false);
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

        /// <summary>Adds an Options button to the pause panel and builds the (music / sound only) options card.</summary>
        void BuildPauseOptions()
        {
            // Button: a copy of Main Menu, slotted in just above it.
            Transform parent = pauseMenuButton.transform.parent;
            _optionsButton = Instantiate(pauseMenuButton, parent);
            _optionsButton.name = "Options";
            _optionsButton.onClick.RemoveAllListeners();
            _optionsButton.onClick.AddListener(() => SetOptionsOpen(true));
            var caption = _optionsButton.GetComponentInChildren<Text>();
            if (caption != null)
                caption.text = "Options";
            _optionsButton.transform.SetSiblingIndex(pauseMenuButton.transform.GetSiblingIndex());
            if (parent.GetComponent<LayoutGroup>() == null)
            {
                // Hand-placed buttons: continue the column and push Main Menu down one step.
                var restart = (RectTransform)pauseRestartButton.transform;
                var menu = (RectTransform)pauseMenuButton.transform;
                Vector2 step = menu.anchoredPosition - restart.anchoredPosition;
                ((RectTransform)_optionsButton.transform).anchoredPosition = menu.anchoredPosition;
                menu.anchoredPosition += step;
            }

            // Card: full-screen dim (also blocks clicks behind it) with the shared card look.
            var root = new GameObject("PauseOptions", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(transform, false);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);
            var card = ScreenKit.Card(root.transform, "OPTIONS");
            _optionsFirst = ScreenKit.Toggle(card, "Music", () => GameSettings.MusicOn, on => GameSettings.MusicOn = on);
            ScreenKit.Toggle(card, "Sound effects", () => GameSettings.SfxOn, on => GameSettings.SfxOn = on);
            ScreenKit.Button(card, "Back", () => SetOptionsOpen(false));
            AudioDriver.AddButtonSounds(root);
            root.SetActive(false);
            _optionsPanel = root;
        }

        void SetOptionsOpen(bool open)
        {
            _optionsOpen = open;
            _optionsPanel.SetActive(open);
            pausePanel.SetActive(!open && _paused);
            Select(open ? _optionsFirst : _optionsButton);
        }

        void SetPaused(bool paused)
        {
            _paused = paused;
            if (!paused && _optionsOpen)
            {
                _optionsOpen = false;
                _optionsPanel.SetActive(false);
            }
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
            ammoLabel.text = (_level != null && _level.Run.Players == 2 ? "P1 " : "") + HudText.Ammo(ammo, maxAmmo);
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
            _crosshair2.gameObject.SetActive(false);
            // The Game Over scene shows the results; Level loads it after this banner.
            ShowBanner(HudText.ResultsTitle(results), !results.Cleared);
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
