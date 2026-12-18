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
        Crosshair _crosshair2;
        Label _ammo2, _whistles;
        readonly List<Label> _aiLabels = new List<Label>();
        readonly float[] _kick = new float[2], _hitMarker = new float[2];
        float _scorePulse, _comboPulse, _toastTime, _warningAge = -1f, _damage;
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
            // Same music / sound switches as the Unity pause menu, just above Main Menu.
            var pauseBox = GetNode<VBoxContainer>("PausePanel/Margin/VBox");
            int menuIndex = pauseBox.GetNode("MenuButton").GetIndex();
            pauseBox.MoveChild(MainMenu.AddToggle(pauseBox, "Music", GameSettings.MusicOn, on => GameSettings.MusicOn = on), menuIndex);
            pauseBox.MoveChild(MainMenu.AddToggle(pauseBox, "Sound effects", GameSettings.SfxOn, on => GameSettings.SfxOn = on), menuIndex + 1);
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

            // Player 2 (co-op): an orange crosshair and their own pellet count above player 1's.
            _crosshair2 = (Crosshair)_crosshair.Duplicate();
            _crosshair2.Ready = new Color(1f, 0.6f, 0.15f);
            AddChild(_crosshair2);
            _ammo2 = (Label)_ammoLabel.Duplicate();
            _ammo2.Position += new Vector2(0f, -44f);
            AddChild(_ammo2);
            _whistles = (Label)_ammoLabel.Duplicate();
            _whistles.Position += new Vector2(0f, -88f);
            _whistles.Modulate = new Color(0.75f, 0.9f, 1f);
            _whistles.Text = "";
            AddChild(_whistles);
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
            _score.PlayerAmmoChanged += OnPlayerAmmoChanged;
            level.Run.Announced += ShowBanner;
            _camera = GetViewport().GetCamera3D();
            _crosshair2.Visible = _ammo2.Visible = level.Run.Players == 2;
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
            _score.PlayerAmmoChanged -= OnPlayerAmmoChanged;
            if (_level?.Run != null)
                _level.Run.Announced -= ShowBanner;
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            _crosshair.Position = _level != null ? _level.Player1Screen : GetViewport().GetMousePosition();

            if (_level != null)
                _crosshair2.Position = _level.Player2Screen;

            // Springy HUD: crosshair recoil, score count-up, combo pulse.
            Animate(_crosshair, 0, dt);
            Animate(_crosshair2, 1, dt);
            if (_score != null)
                _whistles.Text = HudText.Whistles(_score.Whistles) + (_score.Bottomless(_level.Run.Elapsed) ? "   BOTTOMLESS!" : "");
            UpdateAiLabels();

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
            bool start = e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start };
            if ((e.IsActionPressed("pause") || start) && _score != null && _score.RunActive)
            {
                SetPaused(!GetTree().Paused);
                GetViewport().SetInputAsHandled();
            }
        }

        public void SetTrackProgress(float ratio) => _trackProgress.Value = ratio;

        void Animate(Crosshair reticle, int player, float dt)
        {
            _kick[player] = Mathf.MoveToward(_kick[player], 0f, dt * 6f);
            _hitMarker[player] = Mathf.MoveToward(_hitMarker[player], 0f, dt * 5f);
            reticle.Scale = Vector2.One * (1f + _kick[player] * 0.6f);
            reticle.Rotation = _hitMarker[player] * Mathf.Pi / 4f;
            reticle.HitAmount = _hitMarker[player];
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
            _ammo2.Text = "P2 " + HudText.Ammo(ammo, maxAmmo);
            _crosshair2.Empty = ammo == 0;
        }

        /// <summary>AI debug view: each NPC's current state machine / behaviour tree state above it.</summary>
        void UpdateAiLabels()
        {
            int used = 0;
            if (_level != null && GameSettings.AiDebug && _camera != null)
                foreach (var actor in _level.Run.Actors)
                {
                    string text = actor is Core.Predator p ? $"BT: {p.Brain}" : actor is Core.Hyrax h && h.IsVulnerable ? $"FSM: {h.StateName}" : null;
                    Vector3 world = (actor.Position + Vec3.Up * 1.8f).ToGodot();
                    if (text == null || _camera.IsPositionBehind(world))
                        continue;
                    if (used == _aiLabels.Count)
                        _aiLabels.Add(UiKit.Label(this, 28, new Color(0.6f, 1f, 1f), HorizontalAlignment.Center));
                    _aiLabels[used].Text = text;
                    _aiLabels[used].Size = new Vector2(240f, 30f);
                    _aiLabels[used].Position = _camera.UnprojectPosition(world) - new Vector2(120f, 15f);
                    _aiLabels[used++].Show();
                }
            for (int i = used; i < _aiLabels.Count; i++)
                _aiLabels[i].Hide();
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
            _ammoLabel.Text = (_level != null && _level.Run.Players == 2 ? "P1 " : "") + HudText.Ammo(ammo, maxAmmo);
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
            _crosshair2.Hide();
            _resultsTitle.Text = HudText.ResultsTitle(results);
            _resultsStats.Text = HudText.ResultsBody(results);
            _resultsPanel.Show();
            _retryButton.GrabFocus();
        }
    }
}
