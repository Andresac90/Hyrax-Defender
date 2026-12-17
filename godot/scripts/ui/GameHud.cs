using System.Collections.Generic;
using Godot;
using HyraxDefender.Core;

namespace HyraxDefender
{
    /// <summary>In-game HUD plus the pause and results panels. Text comes from the shared HudText.</summary>
    public partial class GameHud : CanvasLayer
    {
        Label _scoreLabel, _comboLabel, _livesLabel, _ammoLabel, _reloadLabel, _warningLabel;
        ProgressBar _trackProgress;
        ColorRect _damageFlash;
        Crosshair _crosshair;
        Control _pausePanel, _resultsPanel;
        Button _resumeButton, _retryButton;
        Label _resultsTitle, _resultsStats;
        Label _toast;
        Button _switchButton;

        Level _level;
        ScoreKeeper _score;
        Camera3D _camera;
        float _crosshairKick, _hitMarker, _scorePulse, _comboPulse, _toastTime, _warningAge = -1f, _damage;
        int _shownScore;
        readonly List<(Label label, Vector3 world, float age, float life)> _popups = new List<(Label, Vector3, float, float)>();

        public override void _Ready()
        {
            _scoreLabel = GetNode<Label>("ScoreLabel");
            _comboLabel = GetNode<Label>("ComboLabel");
            _livesLabel = GetNode<Label>("LivesLabel");
            _ammoLabel = GetNode<Label>("AmmoLabel");
            _reloadLabel = GetNode<Label>("ReloadLabel");
            _warningLabel = GetNode<Label>("WarningLabel");
            _trackProgress = GetNode<ProgressBar>("TrackProgress");
            _damageFlash = GetNode<ColorRect>("DamageFlash");
            _crosshair = GetNode<Crosshair>("Crosshair");
            _pausePanel = GetNode<Control>("PausePanel");
            _resultsPanel = GetNode<Control>("ResultsPanel");
            _resumeButton = GetNode<Button>("PausePanel/Margin/VBox/ResumeButton");
            _retryButton = GetNode<Button>("ResultsPanel/Margin/VBox/RetryButton");
            _resultsTitle = GetNode<Label>("ResultsPanel/Margin/VBox/Title");
            _resultsStats = GetNode<Label>("ResultsPanel/Margin/VBox/Stats");

            AudioNode.AddButtonSounds(this);
            _resumeButton.Pressed += () => SetPaused(false);
            GetNode<Button>("PausePanel/Margin/VBox/RestartButton").Pressed += Restart;
            GetNode<Button>("PausePanel/Margin/VBox/MenuButton").Pressed += GoToMenu;
            _retryButton.Pressed += Restart;
            GetNode<Button>("ResultsPanel/Margin/VBox/MenuButton").Pressed += GoToMenu;

            _pausePanel.Hide();
            _resultsPanel.Hide();
            _warningLabel.Hide();
            _warningLabel.Text = HudText.RushWarning;
            _warningLabel.PivotOffset = _warningLabel.Size / 2f;
            _scoreLabel.PivotOffset = _scoreLabel.Size / 2f;
            _comboLabel.PivotOffset = _comboLabel.Size / 2f;
            SetGameplayCursor(true);

            var badge = UiKit.Label(this, 20, new Color(1f, 1f, 1f, 0.6f), HorizontalAlignment.Left);
            badge.Text = "GODOT";
            UiKit.Pin(badge, new Vector2(0f, 1f), new Vector2(24f, -72f), new Vector2(300f, 36f));
            _switchButton = UiKit.CornerButton(this, "Switch to Unity  [Tab]", new Vector2(0f, 1f), new Vector2(24f, -16f), new Vector2(300f, 50f));
            _switchButton.Pressed += () => _level.SwitchEngine();
            _toast = UiKit.Label(this, 26, new Color(1f, 0.85f, 0.5f), HorizontalAlignment.Left);
            UiKit.Pin(_toast, new Vector2(0f, 1f), new Vector2(24f, -112f), new Vector2(800f, 40f));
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

        public override void _EnterTree() => LinkNode.Message += ShowMessage;

        void ShowMessage(string message) => Toast(message);

        public override void _ExitTree()
        {
            LinkNode.Message -= ShowMessage;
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
            if (_level?.Run != null)
                _level.Run.Announced -= ShowBanner;
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            _crosshair.Position = GetViewport().GetMousePosition();

            // Springy HUD: crosshair recoil, score count-up, combo pulse.
            _crosshairKick = Mathf.MoveToward(_crosshairKick, 0f, dt * 6f);
            _hitMarker = Mathf.MoveToward(_hitMarker, 0f, dt * 5f);
            _crosshair.Scale = Vector2.One * (1f + _crosshairKick * 0.6f);
            _crosshair.Rotation = _hitMarker * Mathf.Pi / 4f;
            _crosshair.HitAmount = _hitMarker;

            if (_score != null && _shownScore != _score.Score)
            {
                int step = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(_score.Score - _shownScore) * dt * 12f));
                _shownScore = (int)Mathf.MoveToward(_shownScore, _score.Score, step);
                _scoreLabel.Text = HudText.Score(_shownScore);
            }
            _scorePulse = Mathf.MoveToward(_scorePulse, 0f, dt * 4f);
            _comboPulse = Mathf.MoveToward(_comboPulse, 0f, dt * 4f);
            _scoreLabel.Scale = Vector2.One * (1f + _scorePulse * 0.3f);
            _comboLabel.Scale = Vector2.One * (1f + _comboPulse * 0.5f);
            bool lowAmmo = _score != null && _score.Ammo <= 2 && !_score.Reloading;
            float blink = 0.5f + 0.5f * Mathf.Sin(Time.GetTicksMsec() / 1000f * 12f);
            _ammoLabel.Modulate = lowAmmo ? Colors.White.Lerp(new Color(1f, 0.35f, 0.25f), blink) : Colors.White;

            if (_damage > 0f)
            {
                _damage = Mathf.MoveToward(_damage, 0f, dt / 0.5f);
                var c = _damageFlash.Color;
                c.A = 0.55f * _damage;
                _damageFlash.Color = c;
            }
            if (_warningAge >= 0f)
            {
                _warningAge += dt;
                float scale = _warningAge < 0.12f ? Mathf.Lerp(2.2f, 1f, _warningAge / 0.12f) : 1f + Mathf.Sin(_warningAge * 20f) * 0.06f;
                _warningLabel.Scale = Vector2.One * scale;
                _warningLabel.Modulate = new Color(1f, 1f, 1f, _warningAge < 0.9f ? 1f : 1f - (_warningAge - 0.9f) / 0.3f);
                if (_warningAge >= 1.2f)
                {
                    _warningAge = -1f;
                    _warningLabel.Hide();
                }
            }
            if (_toastTime > 0f)
            {
                _toastTime -= dt;
                if (_toastTime <= 0f)
                    _toast.Text = "";
            }
            UpdatePopups(dt);
        }

        public override void _UnhandledInput(InputEvent e)
        {
            if (e.IsActionPressed("pause") && _score != null && _score.RunActive)
            {
                SetPaused(!GetTree().Paused);
                GetViewport().SetInputAsHandled();
            }
        }

        public void SetTrackProgress(float ratio) => _trackProgress.Value = ratio;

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
            _toast.Text = message;
            _toastTime = seconds;
        }

        /// <summary>Floating score text where something happened.</summary>
        public void ShowFeedback(Feedback feedback, Camera3D camera)
        {
            _camera = camera;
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
            var label = UiKit.Label(this, size, color);
            label.Text = text;
            label.Size = new Vector2(600f, feedback.HasBonus ? 120f : 60f);
            label.PivotOffset = label.Size / 2f;
            MoveChild(label, 1);
            _popups.Add((label, feedback.Point.ToGodot(), 0f, feedback.HasBonus ? 1.2f : 0.9f));
        }

        void UpdatePopups(float dt)
        {
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                var p = _popups[i];
                p.age += dt;
                if (p.age >= p.life || _camera == null)
                {
                    p.label.QueueFree();
                    _popups.RemoveAt(i);
                    continue;
                }
                float t = p.age / p.life;
                Vector3 world = p.world + Vector3.Up * (t * 1.6f);
                p.label.Visible = !_camera.IsPositionBehind(world);
                p.label.Position = _camera.UnprojectPosition(world) - p.label.Size / 2f;
                float pop = t < 0.15f ? Mathf.Lerp(0.4f, 1.25f, t / 0.15f) : Mathf.Lerp(1.25f, 1f, Mathf.Min((t - 0.15f) / 0.2f, 1f));
                p.label.Scale = Vector2.One * pop;
                p.label.Modulate = new Color(1f, 1f, 1f, t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f);
                _popups[i] = p;
            }
        }

        void SetPaused(bool paused)
        {
            GetTree().Paused = paused;
            _pausePanel.Visible = paused;
            SetGameplayCursor(!paused);
            if (paused)
                _resumeButton.GrabFocus();
        }

        void SetGameplayCursor(bool gameplay)
        {
            Input.MouseMode = gameplay ? Input.MouseModeEnum.Hidden : Input.MouseModeEnum.Visible;
            _crosshair.Visible = gameplay;
        }

        void Restart()
        {
            GetTree().Paused = false;
            GetTree().ReloadCurrentScene();
        }

        void GoToMenu()
        {
            GetTree().Paused = false;
            GetTree().ChangeSceneToFile(Session.MainMenuScene);
        }

        void OnScoreChanged(int score) => _scorePulse = 1f;

        void OnComboChanged(int combo, int multiplier)
        {
            _comboLabel.Text = HudText.Combo(combo, multiplier);
            if (combo > 0)
                _comboPulse = 1f;
        }

        void OnLivesChanged(int lives) => _livesLabel.Text = HudText.Lives(lives);

        void OnAmmoChanged(int ammo, int maxAmmo)
        {
            _ammoLabel.Text = HudText.Ammo(ammo, maxAmmo);
            _crosshair.Empty = ammo == 0;
            UpdateReloadPrompt();
        }

        void OnReloadStateChanged(bool reloading) => UpdateReloadPrompt();

        void UpdateReloadPrompt()
        {
            string line = HudText.ReloadLine(_score.Reloading, _score.Ammo);
            _reloadLabel.Visible = line != null;
            if (line != null)
                _reloadLabel.Text = line;
        }

        void OnDamaged() => _damage = 1f;

        static readonly Color DangerColor = new Color(1f, 0.25f, 0.15f);
        static readonly Color RewardColor = new Color(1f, 0.85f, 0.3f);

        void OnRushStarted() => ShowBanner(HudText.RushWarning, true);

        /// <summary>Big centre banner: red for danger ("STAMPEDE!"), gold for rewards ("COMBO x4!").</summary>
        void ShowBanner(string text, bool danger)
        {
            if (_score != null && !_score.RunActive)
                return;
            _warningLabel.Text = text;
            _warningLabel.AddThemeColorOverride("font_color", danger ? DangerColor : RewardColor);
            _warningAge = 0f;
            _warningLabel.PivotOffset = _warningLabel.Size / 2f;
            _warningLabel.Show();
        }

        void OnRunEnded(RunResults results)
        {
            SetGameplayCursor(false);
            _warningLabel.Hide();
            _reloadLabel.Hide();
            _resultsTitle.Text = HudText.ResultsTitle(results);
            _resultsStats.Text = HudText.ResultsBody(results);
            _resultsPanel.Show();
            _retryButton.GrabFocus();
        }
    }
}
