using System.Collections.Generic;
using Godot;
using HyraxDefender.Core;

namespace HyraxDefender
{
    /// <summary>Title screen over a live 3D scene of basking hyraxes: stages, How to Play, Options and the engine switch.</summary>
    public partial class MainMenu : Control
    {
        Label _toast;
        Control _howPanel, _optionsPanel;
        VBoxContainer _mainBox;
        Camera3D _camera;
        readonly List<(Node3D head, Node3D jaw, Node3D eyeL, Node3D eyeR, float phase)> _hyraxes = new();
        readonly List<Node3D> _tongues = new();
        float _time;
        float _nextCall = 2f;
        readonly RandomNumberGenerator _random = new RandomNumberGenerator();

        public override void _Ready()
        {
            if (Session.AutoStartStage != null)
            {
                Session.SelectedStage = Session.AutoStartStage;
                Session.AutoStartStage = null;
                CallDeferred(MethodName.GoToLevel);
                return;
            }

            Input.MouseMode = Input.MouseModeEnum.Visible;
            GetNode<ColorRect>("Background").Visible = false;
            _mainBox = GetNode<VBoxContainer>("Center/VBox");
            BuildBackdrop();
            StyleMenu();

            var stageList = _mainBox.GetNode<VBoxContainer>("StageList");
            foreach (StageDef stage in Stages.All)
            {
                bool unlocked = Progression.IsUnlocked(stage); // beat Easy for Medium, Medium for Hard
                var button = new Button
                {
                    Text = unlocked ? $"{stage.Difficulty}: " + HudText.StageButton(stage, Session.Board.GetBest(stage.Id))
                                    : HudText.Difficulty(stage, false),
                    TooltipText = stage.Description,
                    CustomMinimumSize = new Vector2(560, 64),
                    Disabled = !unlocked,
                };
                button.AddThemeFontSizeOverride("font_size", 30);
                button.Pressed += () =>
                {
                    Session.SelectedStage = stage;
                    GoToLevel();
                };
                stageList.AddChild(button);
            }

            var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            row.AddThemeConstantOverride("separation", 16);
            _mainBox.AddChild(row);
            _mainBox.MoveChild(row, _mainBox.GetNode("QuitButton").GetIndex());
            row.AddChild(MenuButton("How to Play", () => ShowPanel(_howPanel)));
            row.AddChild(MenuButton("Options", () => ShowPanel(_optionsPanel)));
            _mainBox.GetNode<Label>("Controls").Visible = false;

            _mainBox.GetNode<Button>("QuitButton").Pressed += () => GetTree().Quit();
            if (stageList.GetChildCount() > 0)
                stageList.GetChild<Button>(0).GrabFocus();

            _howPanel = BuildPanel(HudText.HowToPlayTitle, out var howBox);
            var howText = UiKit.Label(howBox, 22, new Color(1f, 0.95f, 0.85f));
            howText.Text = HudText.HowToPlay;
            howText.AutowrapMode = TextServer.AutowrapMode.Off;
            howBox.AddChild(MenuButton("Back", () => ShowPanel(null)));

            _optionsPanel = BuildPanel("OPTIONS", out var optionsBox);
            AddSlider(optionsBox, "Music", GameSettings.MusicVolume, v => { GameSettings.MusicVolume = v; GameSettings.Save(); });
            AddSlider(optionsBox, "Sound effects", GameSettings.SfxVolume, v =>
            {
                GameSettings.SfxVolume = v;
                GameSettings.Save();
                AudioNode.Instance?.Play(SoundBank.Awawa[0], 0.7f);
            });
            AddToggle(optionsBox, "Music", GameSettings.MusicOn, on => GameSettings.MusicOn = on);
            AddToggle(optionsBox, "Sound effects", GameSettings.SfxOn, on => GameSettings.SfxOn = on);
            AddToggle(optionsBox, "Two players (co-op)", GameSettings.Players == 2, on => GameSettings.Players = on ? 2 : 1);
            AddToggle(optionsBox, "Screen shake", GameSettings.ScreenShake, on => GameSettings.ScreenShake = on);
            AddToggle(optionsBox, "AI debug view (F1)", GameSettings.AiDebug, on => GameSettings.AiDebug = on);
            optionsBox.AddChild(MenuButton("Back", () => ShowPanel(null)));

            var badge = UiKit.Label(this, 22, new Color(1f, 1f, 1f, 0.75f), HorizontalAlignment.Left);
            badge.Text = "Running on GODOT";
            UiKit.Pin(badge, new Vector2(0f, 1f), new Vector2(24f, -20f), new Vector2(400f, 40f));
            var switchButton = UiKit.CornerButton(this, "Switch to Unity  [Tab]", new Vector2(1f, 1f), new Vector2(-24f, -20f), new Vector2(320f, 56f));
            switchButton.Pressed += SwitchEngine;
            _toast = UiKit.Label(this, 26, new Color(1f, 0.85f, 0.5f), HorizontalAlignment.Right);
            UiKit.Pin(_toast, new Vector2(1f, 1f), new Vector2(-24f, -90f), new Vector2(700f, 40f));

            AudioNode.AddButtonSounds(this);
            AudioNode.Instance?.PlayMusic(SoundBank.MenuMusic, false);
        }

        // ---------------- menu look ----------------

        void StyleMenu()
        {
            // A dark translucent card behind the menu so it reads over the 3D scene.
            var card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.08f, 0.05f, 0.03f, 0.62f),
                CornerRadiusTopLeft = 18, CornerRadiusTopRight = 18, CornerRadiusBottomLeft = 18, CornerRadiusBottomRight = 18,
                ContentMarginLeft = 48, ContentMarginRight = 48, ContentMarginTop = 28, ContentMarginBottom = 28,
            });
            var center = GetNode<CenterContainer>("Center");
            center.AnchorRight = 0.5f; // menu on the left, the hyraxes on the right
            var vbox = _mainBox;
            center.RemoveChild(vbox);
            card.AddChild(vbox);
            center.AddChild(card);
            var title = vbox.GetNode<Label>("Title");
            title.AddThemeColorOverride("font_outline_color", new Color(0.25f, 0.12f, 0.04f));
            title.AddThemeConstantOverride("outline_size", 14);
            title.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.6f));
            title.AddThemeConstantOverride("shadow_offset_y", 6);
        }

        Button MenuButton(string caption, System.Action onPressed)
        {
            var button = new Button { Text = caption, CustomMinimumSize = new Vector2(240, 52) };
            button.AddThemeFontSizeOverride("font_size", 24);
            button.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            button.Pressed += onPressed;
            return button;
        }

        Control BuildPanel(string title, out VBoxContainer box)
        {
            var center = new CenterContainer { Visible = false };
            center.SetAnchorsPreset(LayoutPreset.FullRect);
            AddChild(center);
            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.08f, 0.05f, 0.03f, 0.88f),
                CornerRadiusTopLeft = 18, CornerRadiusTopRight = 18, CornerRadiusBottomLeft = 18, CornerRadiusBottomRight = 18,
                ContentMarginLeft = 48, ContentMarginRight = 48, ContentMarginTop = 32, ContentMarginBottom = 32,
            });
            center.AddChild(panel);
            box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", 20);
            panel.AddChild(box);
            var heading = UiKit.Label(box, 48, new Color(1f, 0.88f, 0.6f));
            heading.Text = title;
            return center;
        }

        /// <summary>A saved on/off option (also used by the pause menu).</summary>
        public static CheckButton AddToggle(VBoxContainer box, string caption, bool value, System.Action<bool> set)
        {
            var toggle = new CheckButton { Text = caption, ButtonPressed = value };
            toggle.AddThemeFontSizeOverride("font_size", 26);
            toggle.Toggled += on => { set(on); GameSettings.Save(); };
            box.AddChild(toggle);
            return toggle;
        }

        static void AddSlider(VBoxContainer box, string caption, float value, System.Action<float> changed)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 20);
            var label = new Label { Text = caption, CustomMinimumSize = new Vector2(240, 0) };
            label.AddThemeFontSizeOverride("font_size", 26);
            var slider = new HSlider
            {
                MinValue = 0, MaxValue = 1, Step = 0.05, Value = value,
                CustomMinimumSize = new Vector2(360, 36),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            slider.ValueChanged += v => changed((float)v);
            row.AddChild(label);
            row.AddChild(slider);
            box.AddChild(row);
        }

        void ShowPanel(Control panel)
        {
            _howPanel.Visible = panel == _howPanel;
            _optionsPanel.Visible = panel == _optionsPanel;
            GetNode<Control>("Center").Visible = panel == null;
            AudioNode.AddButtonSounds(this);
            FocusFirst(this); // the focused button was just hidden, so give the pad a new one
        }

        /// <summary>Focus the first visible, enabled control so the pad and arrow keys have something to move.</summary>
        static bool FocusFirst(Node node)
        {
            foreach (Node child in node.GetChildren())
            {
                if (child is Control { Visible: false })
                    continue;
                if (child is Control c && c.FocusMode == FocusModeEnum.All && !(c is BaseButton { Disabled: true }))
                {
                    c.GrabFocus();
                    return true;
                }
                if (FocusFirst(child))
                    return true;
            }
            return false;
        }

        // ---------------- 3D backdrop ----------------

        void BuildBackdrop()
        {
            StageDef look = Stages.Canyon;
            var world = new Node3D { Name = "Backdrop" };
            AddChild(world);
            MoveChild(world, 0);

            var sky = new ProceduralSkyMaterial
            {
                SkyTopColor = look.SkyTop.ToGodot(), SkyHorizonColor = look.SkyHorizon.ToGodot(),
                GroundHorizonColor = look.SkyHorizon.ToGodot(), GroundBottomColor = look.SkyGround.ToGodot(),
                SunAngleMax = 25f, SunCurve = 0.12f,
            };
            var env = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = sky },
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                TonemapMode = Godot.Environment.ToneMapper.Aces,
                TonemapWhite = 6f,
                TonemapExposure = 0.75f,
                AmbientLightEnergy = look.AmbientEnergy,
                SsaoEnabled = true,
                SsilEnabled = true,
                SsilIntensity = 0.8f,
                GlowEnabled = true,
                GlowIntensity = 0.6f,
                AdjustmentEnabled = true,
                AdjustmentSaturation = 1.12f,
                FogEnabled = true,
                FogLightColor = look.FogColor.ToGodot(),
                FogDensity = 0.008f,
                FogSkyAffect = 0.1f,
            };
            world.AddChild(new WorldEnvironment
            {
                Environment = env,
                CameraAttributes = new CameraAttributesPractical { DofBlurFarEnabled = true, DofBlurFarDistance = 9f, DofBlurFarTransition = 6f },
            });

            var sun = new DirectionalLight3D
            {
                LightColor = look.SunColor.ToGodot(), LightEnergy = look.SunEnergy, ShadowEnabled = true,
                ShadowBlur = 1.5f, LightAngularDistance = 0.8f, DirectionalShadowMaxDistance = 25f,
            };
            world.AddChild(sun);
            sun.GlobalBasis = Basis.LookingAt(look.SunDirection.ToGodot(), Vector3.Up);
            var fill = new DirectionalLight3D { LightColor = look.FillColor.ToGodot(), LightEnergy = 0.35f };
            world.AddChild(fill);
            fill.GlobalBasis = Basis.LookingAt(new Vector3(0.5f, -0.4f, 0.6f).Normalized(), Vector3.Up);

            var ground = new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2(200f, 200f) },
                MaterialOverride = Toon.Material(Colors.White, MakeTexture(Textures.Ground(look), 256), uvScale: new Vector3(40f, 40f, 1f), rim: 0f),
            };
            world.AddChild(ground);

            // A low rock ledge the hyraxes sit on, and boulders behind.
            var rock = Toon.Material(Colors.White, MakeTexture(Textures.Rock(look), 128), triplanar: true,
                uvScale: Vector3.One * 0.6f, outline: 0.03f, rim: 0.2f, flat: true);
            void Boulder(Vector3 at, Vector3 size, float yaw)
            {
                var mesh = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 4 }, MaterialOverride = rock };
                world.AddChild(mesh);
                mesh.Position = at;
                mesh.Scale = size;
                mesh.Rotation = new Vector3(0f, yaw, 0f);
            }
            Boulder(new Vector3(0f, -0.35f, 0f), new Vector3(5.5f, 1.4f, 3.2f), 0.2f);
            Boulder(new Vector3(-3.6f, 0.2f, -3f), new Vector3(3.5f, 3.2f, 3f), 0.6f);
            Boulder(new Vector3(3.8f, 0.5f, -4f), new Vector3(4f, 4f, 3.5f), 1.1f);
            Boulder(new Vector3(1.2f, -0.2f, -6f), new Vector3(6f, 3f, 4f), 0.4f);
            Boulder(new Vector3(-6f, -0.4f, 2f), new Vector3(3f, 2f, 2.6f), 0.9f);

            var model = GD.Load<PackedScene>("res://assets/animal/hyrax.glb");
            var spots = new[] { (new Vector3(-1.1f, 0.33f, 0.2f), 0.5f), (new Vector3(0.6f, 0.34f, -0.3f), -0.4f), (new Vector3(1.7f, 0.3f, 0.5f), -1.1f) };
            for (int i = 0; i < spots.Length; i++)
            {
                var hyrax = model.Instantiate<Node3D>();
                world.AddChild(hyrax);
                hyrax.Position = spots[i].Item1;
                hyrax.Rotation = new Vector3(0f, spots[i].Item2, 0f);
                hyrax.Scale = Vector3.One * (i == 1 ? 1.1f : 0.95f);
                _hyraxes.Add((hyrax.FindChild("Head", true, false) as Node3D, hyrax.FindChild("Jaw", true, false) as Node3D,
                    hyrax.FindChild("EyeL", true, false) as Node3D, hyrax.FindChild("EyeR", true, false) as Node3D, i * 2.1f));
                _tongues.Add(hyrax.FindChild("Tongue", true, false) as Node3D);
                Toon.Apply(hyrax, 0.012f);
                if (hyrax.FindChild("Burrow", true, false) is Node3D burrow)
                    burrow.Visible = false; // sunbathing on the rock, not at a burrow
            }
            // Flowers and grass round the ledge, and puffy clouds in the sky.
            var meadow = Toon.Scenery(Decor.Patch(look, new Vec3(0f, 0f, 0f), 7f, 70, 394), 0f, true);
            world.AddChild(meadow);
            var clouds = Toon.Clouds(Decor.Clouds(look, new Vec3(0f, 0f, 0f), 45f, 70f, 0.45f), 0.2f);
            world.AddChild(clouds);

            _camera = new Camera3D { Fov = 40f, Current = true };
            world.AddChild(_camera);
            UpdateBackdrop(0f);
        }

        static ImageTexture MakeTexture(byte[] pixels, int size)
        {
            var image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, pixels);
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }

        public override void _Process(double delta)
        {
            _time += (float)delta;
            UpdateBackdrop((float)delta);
        }

        void UpdateBackdrop(float delta)
        {
            if (_camera == null)
                return;
            float angle = Mathf.Sin(_time * 0.12f) * 0.5f;
            _camera.Position = new Vector3(Mathf.Sin(angle) * 5.2f, 1.5f, Mathf.Cos(angle) * 5.2f);
            _camera.LookAt(new Vector3(-1.6f, 0.6f, 0f), Vector3.Up);

            for (int i = 0; i < _hyraxes.Count; i++)
            {
                var (head, jaw, eyeL, eyeR, phase) = _hyraxes[i];
                float t = _time + phase;
                if (head != null)
                {
                    float nibble = Mathf.Max(0f, Mathf.Sin(t * 1.3f));
                    head.Rotation = new Vector3(Mathf.Pow(nibble, 6f) * 0.4f - 0.08f, Mathf.Sin(t * 0.7f) * 0.6f, 0f);
                }
                float blink = (t * 0.35f) % 1f < 0.035f ? 0.08f : 0.8f; // sleepy, half under the brows
                if (eyeL != null) eyeL.Scale = new Vector3(1f, blink, 1f);
                if (eyeR != null) eyeR.Scale = new Vector3(1f, blink, 1f);
                float blep = (t * 0.22f) % 1f < 0.16f ? Mathf.Sin((t * 0.22f) % 1f / 0.16f * Mathf.Pi) : 0f;
                if (jaw != null) jaw.Rotation = new Vector3(Mathf.Max(Mathf.Max(0f, Mathf.Sin(t * 0.9f)) > 0.97f ? 0.35f : 0f, blep * 0.15f), 0f, 0f);
                if (_tongues[i] != null) _tongues[i].Scale = new Vector3(1f, 1f, Mathf.Max(blep, 0.05f));
            }

            // Now and then one of them calls.
            _nextCall -= delta;
            if (_nextCall <= 0f)
            {
                _nextCall = _random.RandfRange(4f, 9f);
                var calls = SoundBank.Awawa;
                AudioNode.Instance?.Play(calls[_random.RandiRange(0, calls.Length - 1)], 0.35f, _random.RandfRange(0.95f, 1.05f));
            }
        }

        // ---------------- engine switch ----------------

        // _Input, not _UnhandledInput: the focused stage button would take Tab for focus moves.
        public override void _Input(InputEvent e)
        {
            if (e is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Tab)
            {
                GetViewport().SetInputAsHandled();
                SwitchEngine();
            }
            else if (e is InputEventJoypadButton or InputEventJoypadMotion && GetViewport().GuiGetFocusOwner() == null)
                FocusFirst(this); // a mouse click can leave nothing focused
            else if (e.IsActionPressed("ui_cancel") && (_howPanel?.Visible == true || _optionsPanel?.Visible == true))
            {
                GetViewport().SetInputAsHandled();
                ShowPanel(null);
            }
        }

        void SwitchEngine() => Session.SwitchToUnity(null);

        void ShowMessage(string message) { if (_toast != null) _toast.Text = message; }

        public override void _EnterTree() => LinkNode.Message += ShowMessage;

        public override void _ExitTree() => LinkNode.Message -= ShowMessage;

        void GoToLevel() => GetTree().ChangeSceneToFile(Session.LevelScene);
    }
}
