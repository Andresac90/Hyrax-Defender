using System.Collections.Generic;
using Godot;
using HyraxDefender.Core;

namespace HyraxDefender
{
    /// <summary>Godot view of a run: draws the core's game, plays its sounds and feeds input back.</summary>
    public partial class Level : Node3D
    {
        static readonly Dictionary<Species, string> Scenes = new Dictionary<Species, string>
        {
            [Species.Hyrax] = "res://scenes/actors/hyrax.tscn",
            [Species.FallingRock] = "res://scenes/actors/falling_rock.tscn",
            [Species.Eagle] = "res://scenes/actors/eagle.tscn",
            [Species.Snake] = "res://scenes/actors/snake.tscn",
            [Species.Leopard] = "res://scenes/actors/leopard.tscn",
            [Species.Lion] = "res://scenes/actors/lion.tscn",
            [Species.Tiger] = "res://scenes/actors/tiger.tscn",
            [Species.Elephant] = "res://scenes/actors/elephant.tscn",
            [Species.Hippo] = "res://scenes/actors/hippo.tscn",
        };

        public Run Run { get; private set; }
        /// <summary>Player 1's crosshair, in viewport pixels: follows the mouse, or the pad when playing solo.</summary>
        public Vector2 Player1Screen { get; private set; }
        /// <summary>Player 2's crosshair, in viewport pixels (arrow keys or a gamepad stick).</summary>
        public Vector2 Player2Screen { get; private set; }

        readonly Dictionary<Species, PackedScene> _packed = new Dictionary<Species, PackedScene>();
        readonly Dictionary<Actor, ActorView> _views = new Dictionary<Actor, ActorView>();
        readonly Dictionary<Actor, MeshInstance3D> _rockMarkers = new Dictionary<Actor, MeshInstance3D>();
        Camera3D _camera;
        MeshInstance3D _ground;
        Node3D _props, _actors;
        GameHud _hud;
        AudioStreamPlayer _gunshot;
        StandardMaterial3D _markerMaterial;
        ParticleRenderer _particles;
        OmniLight3D _trailLight;
        MeshInstance3D _debugView;
        ImmediateMesh _debugMesh;
        readonly List<DebugLine> _debugLines = new List<DebugLine>();
        bool _triggerHeld; // RT is an analog axis in Godot, so fire once per pull

        public override void _Ready()
        {
            _camera = GetNode<Camera3D>("Rail/RailFollow/Camera3D");
            _ground = GetNode<MeshInstance3D>("Ground");
            _props = GetNode<Node3D>("Props");
            _actors = GetNode<Node3D>("Actors");
            _hud = GetNode<GameHud>("HUD");
            _gunshot = GetNode<AudioStreamPlayer>("GunshotSound");
            foreach (var pair in Scenes)
                _packed[pair.Key] = GD.Load<PackedScene>(pair.Value);
            _markerMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1f, 0.25f, 0.15f, 0.85f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            };

            var board = Session.Autoplay ? null : Session.Board; // the bot never touches the high scores
            if (Session.PendingResume != null)
            {
                Run = Run.Resume(Session.PendingResume, board);
                Session.PendingResume = null;
            }
            else
            {
                Run = new Run(Session.SelectedStage ?? Stages.Canyon, board, players: GameSettings.Players);
            }
            Session.SelectedStage = Run.Stage;
            Player1Screen = GetViewport().GetMousePosition();
            Player2Screen = GetViewport().GetVisibleRect().Size * new Vector2(0.65f, 0.5f);

            // A warm point light riding ahead of the camera, over the ground where the hyraxes come out.
            _trailLight = new OmniLight3D { LightColor = Run.Stage.SunColor.ToGodot(), LightEnergy = 1.6f, OmniRange = 16f, LightVolumetricFogEnergy = 0f }; // fog froxels show as boxes
            AddChild(_trailLight);
            _debugMesh = new ImmediateMesh();
            _debugView = new MeshInstance3D
            {
                Mesh = _debugMesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, NoDepthTest = true },
            };
            AddChild(_debugView);

            _particles = new ParticleRenderer { Name = "Particles" };
            AddChild(_particles);
            ApplyStageLook();
            BuildProps();
            Run.ActorSpawned += SpawnView;
            Run.ActorRemoved += RemoveView;
            Run.FeedbackRaised += OnFeedback;
            Run.SoundPlayed += OnSound;
            Run.EffectSpawned += OnEffect;
            Run.Score.ReloadStateChanged += OnReloadState;
            AudioNode.Instance?.PlayMusic(SoundBank.LevelMusic, true);
            _hud.Bind(this);
            foreach (var actor in Run.Actors)
                SpawnView(actor);
            Run.Start();
            Run.Score.EmitAll();
            PlaceCamera();
        }

        public override void _ExitTree()
        {
            if (Run == null)
                return;
            Run.ActorSpawned -= SpawnView;
            Run.ActorRemoved -= RemoveView;
            Run.FeedbackRaised -= OnFeedback;
            Run.SoundPlayed -= OnSound;
            Run.EffectSpawned -= OnEffect;
            Run.Score.ReloadStateChanged -= OnReloadState;
        }

        /// <summary>The stage's rock material, so hyrax refuges match the other rocks.</summary>
        public static Material RockMaterial { get; private set; }

        static void OnSound(SoundEvent sound) => AudioNode.Instance?.Play(sound);

        void OnEffect(EffectEvent effect) => _particles.Spawn(effect);

        static void OnReloadState(bool reloading)
        {
            if (reloading)
                AudioNode.Instance?.Play(SoundBank.Reload, 0.8f);
        }

        public override void _Process(double delta)
        {
            if (LinkNode.Switching)
                return; // hold this exact moment while Unity takes over
            if (Session.Autoplay && ReplayBot.Decide(Run, out Vec3 target))
                FireRay(Run.Camera.Position, target - Run.Camera.Position);
            Run.Update((float)delta);
            PlaceCamera();
            foreach (var view in _views.Values)
                view.Sync();
            UpdateRockMarkers();
            DrawAiDebug();
            MovePad((float)delta);
            Pose camera = Run.Camera;
            _trailLight.GlobalPosition = (camera.Position + camera.Forward.Flat.Normalized * 17f + Vec3.Up * 4f).ToGodot();
            _hud.SetTrackProgress(Run.Progress);
            AudioNode.Instance?.SetMusicPitch(Run.InFinalStretch && Run.Score.RunActive ? 1.07f : 1f);
        }

        // Tab is caught here, before the GUI, which would otherwise use it to move focus.
        public override void _Input(InputEvent e)
        {
            if (e is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Tab)
            {
                GetViewport().SetInputAsHandled();
                SwitchEngine();
            }
        }

        public override void _UnhandledInput(InputEvent e)
        {
            if (e is InputEventMouseMotion motion)
                Player1Screen = motion.Position;
            if (LinkNode.Switching || !Run.Score.RunActive)
                return;
            if (e.IsActionPressed("shoot"))
                Fire(GetViewport().GetMousePosition(), 0);
            else if (e.IsActionPressed("reload"))
                Run.Reload(0);
            else if (Pressed(e, Key.E, JoyButton.Y) && !Run.UseWhistle())
                AudioNode.Instance?.Play(SoundBank.DryFire, 0.7f);
            else if (Pressed(e, Key.F1, JoyButton.Invalid))
            {
                GameSettings.AiDebug = !GameSettings.AiDebug;
                GameSettings.Save();
            }
            else if (Pressed(e, Key.Enter, JoyButton.A) || Pressed(e, Key.KpEnter, JoyButton.Invalid))
                FirePad();
            else if (e is InputEventKey { Pressed: true, Keycode: Key.Shift, Location: KeyLocation.Right } || Pressed(e, Key.None, JoyButton.X))
                Run.Reload(PadPlayer);
        }

        static bool Pressed(InputEvent e, Key key, JoyButton button) =>
            e is InputEventKey { Pressed: true, Echo: false } k && k.Keycode == key && key != Key.None ||
            e is InputEventJoypadButton { Pressed: true } b && b.ButtonIndex == button;

        /// <summary>The pad set (arrows, stick, Enter/A/RT) is Player 2 in co-op; solo, it drives Player 1 so a controller alone is enough.</summary>
        int PadPlayer => Run.Players == 2 ? 1 : 0;

        void FirePad() => Fire(PadPlayer == 1 ? Player2Screen : Player1Screen, PadPlayer);

        /// <summary>The pad crosshair moves with the arrow keys or the left stick (same speed as in Unity).</summary>
        void MovePad(float dt)
        {
            var aim = new Vector2(Input.GetJoyAxis(0, JoyAxis.LeftX), Input.GetJoyAxis(0, JoyAxis.LeftY));
            if (aim.Length() < 0.2f)
                aim = Vector2.Zero; // stick dead zone
            aim += new Vector2((Input.IsKeyPressed(Key.Right) ? 1 : 0) - (Input.IsKeyPressed(Key.Left) ? 1 : 0),
                               (Input.IsKeyPressed(Key.Down) ? 1 : 0) - (Input.IsKeyPressed(Key.Up) ? 1 : 0));
            Vector2 size = GetViewport().GetVisibleRect().Size;
            Vector2 step = aim.LimitLength(1f) * size.Y * 0.9f * dt;
            if (PadPlayer == 1)
                Player2Screen = (Player2Screen + step).Clamp(Vector2.Zero, size);
            else
                Player1Screen = (Player1Screen + step).Clamp(Vector2.Zero, size);

            bool trigger = Input.GetJoyAxis(0, JoyAxis.TriggerRight) > 0.5f;
            if (trigger && !_triggerHeld && Run.Score.RunActive)
                FirePad();
            _triggerHeld = trigger;
        }

        /// <summary>AI debug view (F1): every technique as coloured lines (see Run.CollectDebugLines).</summary>
        void DrawAiDebug()
        {
            _debugMesh.ClearSurfaces();
            if (!GameSettings.AiDebug)
                return;
            Run.CollectDebugLines(_debugLines);
            if (_debugLines.Count == 0)
                return;
            _debugMesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
            foreach (var line in _debugLines)
                for (int copy = 0; copy < 3; copy++) // stacked copies: lines are only 1 pixel wide
                {
                    var lift = new Vector3(0f, 0.12f + copy * 0.04f, 0f);
                    _debugMesh.SurfaceSetColor(line.Color.ToGodot());
                    _debugMesh.SurfaceAddVertex(line.From.ToGodot() + lift);
                    _debugMesh.SurfaceAddVertex(line.To.ToGodot() + lift);
                }
            _debugMesh.SurfaceEnd();
        }

        void PlaceCamera()
        {
            _camera.GlobalTransform = Run.RenderCamera.ToGodot();
            _camera.Fov = Run.RenderFieldOfView;
        }

        void Fire(Vector2 screenPosition, int player)
        {
            Vector3 origin = _camera.ProjectRayOrigin(screenPosition);
            Vector3 direction = _camera.ProjectRayNormal(screenPosition);
            FireRay(origin.ToCore(), direction.ToCore(), player);
        }

        void FireRay(Vec3 origin, Vec3 direction, int player = 0)
        {
            ShotOutcome shot = Run.Fire(origin, direction, player);
            if (!shot.Fired)
            {
                _hud.DryFire(player);
                if (Run.Score.RunActive && !Run.Score.ReloadingOf(player))
                    AudioNode.Instance?.Play(SoundBank.DryFire, 0.7f);
                return;
            }
            _gunshot.PitchScale = (float)GD.RandRange(0.92, 1.08);
            _gunshot.Play();
            SpawnFlash(shot.FlashPoint.ToGodot(), shot.Hit);
            _hud.ShotFired(shot.Hit, player);
        }

        /// <summary>Hands this exact run to the Unity build, which carries on from this moment.</summary>
        public void SwitchEngine() => Session.SwitchToUnity(Run.Score.RunActive ? Run.Record : null);

        void SpawnView(Actor actor)
        {
            var view = _packed.TryGetValue(actor.Species, out var scene) ? scene.Instantiate<ActorView>() : CreatePickupView(actor.Species);
            _actors.AddChild(view);
            if (actor.Kind != ActorKind.Bonus)
                Toon.Apply(view, actor.Kind == ActorKind.Hyrax ? 0.012f : 0.022f);
            view.Bind(actor);
            _views[actor] = view;
            if (actor is Core.FallingRock)
            {
                var marker = new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 32 },
                    MaterialOverride = _markerMaterial,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                _actors.AddChild(marker);
                _rockMarkers[actor] = marker;
            }
        }

        /// <summary>A reward pickup built from primitives, each with its own colour and glow (a point light).</summary>
        static ActorView CreatePickupView(Species species)
        {
            (Color color, Vector3 size, PrimitiveMesh mesh) = species switch
            {
                Species.Marula => (new Color(0.75f, 0.85f, 0.2f), new Vector3(0.75f, 0.7f, 0.75f), (PrimitiveMesh)new SphereMesh { Radius = 0.5f, Height = 1f }),
                Species.WaterGourd => (new Color(0.35f, 0.7f, 1f), new Vector3(0.6f, 0.95f, 0.6f), new CapsuleMesh { Radius = 0.5f, Height = 2f }),
                Species.Whistle => (new Color(0.85f, 0.88f, 0.95f), new Vector3(0.35f, 0.5f, 0.35f), new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 2f }),
                _ => (new Color(1f, 0.78f, 0.15f), new Vector3(0.55f, 0.55f, 1.1f), new SphereMesh { Radius = 0.5f, Height = 1f }),
            };
            mesh.Material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = color * 1.8f, // HDR: blooms
            };
            var root = new ActorView { Name = species.ToString() };
            root.AddChild(new MeshInstance3D
            {
                Mesh = mesh,
                Scale = size,
                RotationDegrees = species == Species.Whistle ? new Vector3(90f, 0f, 0f) : Vector3.Zero,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
            root.AddChild(new OmniLight3D { LightColor = color, LightEnergy = 3f, OmniRange = 4f });
            return root;
        }

        void RemoveView(Actor actor)
        {
            if (_views.Remove(actor, out var view))
                view.QueueFree();
            if (_rockMarkers.Remove(actor, out var marker))
                marker.QueueFree();
        }

        void UpdateRockMarkers()
        {
            float time = Time.GetTicksMsec() / 1000f;
            foreach (var pair in _rockMarkers)
            {
                var rock = (Core.FallingRock)pair.Key;
                pair.Value.Visible = rock.HitEnabled;
                if (!rock.HitEnabled)
                    continue;
                // A red ring that tightens as the rock comes down.
                float radius = Mathf.Lerp(2.6f, 1.2f, rock.FallProgress);
                float pulse = 1f + Mathf.Sin(time * 18f) * 0.06f;
                pair.Value.GlobalPosition = rock.TargetPoint.ToGodot() + Vector3.Up * 0.03f;
                pair.Value.Scale = new Vector3(radius * 2f * pulse, 0.01f, radius * 2f * pulse);
            }
        }

        void OnFeedback(Feedback feedback)
        {
            _hud.ShowFeedback(feedback, _camera);
            // Particles and sounds for feedback come from the core (EffectSpawned, SoundPlayed).
        }

        static ImageTexture MakeTexture(byte[] pixels, int size)
        {
            var image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, pixels);
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }

        /// <summary>Sun, fill light, sky, fog and grading from the stage's light settings, plus the ground texture.</summary>
        void ApplyStageLook()
        {
            StageDef stage = Run.Stage;
            _ground.MaterialOverride = Toon.Material(Colors.White, MakeTexture(Textures.Ground(stage), 256),
                uvScale: new Vector3(250f, 250f, 1f), rim: 0f);
            if (GetNodeOrNull("Zoo") is Node zoo)
            {
                Toon.Apply(zoo, 0.03f);
                // The giant cage frames and 10x fences wall off the view like scaffolding;
                // the open habitat reads better.
                foreach (Node child in zoo.GetChildren())
                    if (child is Node3D piece && (piece.Name.ToString().StartsWith("cage_bars")
                        || (piece.Name.ToString().StartsWith("fence_section") && piece.Scale.Y >= 5f)))
                        piece.Visible = false;
            }

            var sun = GetNode<DirectionalLight3D>("Sun");
            Vector3 sunDirection = stage.SunDirection.ToGodot();
            sun.GlobalBasis = Basis.LookingAt(sunDirection, Mathf.Abs(sunDirection.Y) > 0.99f ? Vector3.Forward : Vector3.Up);
            sun.LightColor = stage.SunColor.ToGodot();
            sun.LightEnergy = stage.SunEnergy;
            sun.ShadowEnabled = true;
            sun.ShadowBlur = 2.5f;
            sun.LightAngularDistance = 0.6f;
            sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
            sun.DirectionalShadowMaxDistance = 80f;

            Vector3 fillDirection = new Vector3(-sunDirection.X, -0.45f, -sunDirection.Z).Normalized();
            var fill = new DirectionalLight3D
            {
                Name = "Fill",
                LightColor = stage.FillColor.ToGodot(),
                LightEnergy = stage.FillEnergy,
                LightSpecular = 0.1f,
                ShadowEnabled = false,
            };
            AddChild(fill);
            fill.GlobalBasis = Basis.LookingAt(fillDirection, Vector3.Up);

            var env = GetNode<WorldEnvironment>("WorldEnvironment").Environment;
            if (env.Sky?.SkyMaterial is ProceduralSkyMaterial sky)
            {
                sky.SkyTopColor = stage.SkyTop.ToGodot();
                sky.SkyHorizonColor = stage.SkyHorizon.ToGodot();
                sky.GroundHorizonColor = stage.SkyHorizon.ToGodot();
                sky.GroundBottomColor = stage.SkyGround.ToGodot();
                sky.SunAngleMax = 25f;
                sky.SunCurve = 0.12f;
            }
            env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
            env.AmbientLightSkyContribution = 1f;
            env.AmbientLightEnergy = stage.AmbientEnergy * 0.7f;
            env.TonemapMode = Godot.Environment.ToneMapper.Aces;
            env.TonemapExposure = 0.62f; // matched by eye to the Unity build
            env.TonemapWhite = 6f;
            env.SsaoEnabled = true;
            env.SsaoRadius = 1.2f;
            env.SsaoIntensity = 1.0f;
            env.GlowEnabled = true;
            env.GlowIntensity = 0.7f;
            env.GlowBloom = 0.04f;
            env.GlowHdrThreshold = 1.1f;
            env.AdjustmentEnabled = true;
            env.AdjustmentContrast = 1.14f;
            env.AdjustmentSaturation = 1.3f;
            env.FogEnabled = true;
            env.FogLightColor = stage.FogColor.ToGodot();
            // Godot's fog is plain exponential (Unity's is squared), so it hazes the near ground much sooner: thin it.
            env.FogDensity = stage.FogDensity * 0.35f;
            env.FogSunScatter = 0.08f;
            env.FogAerialPerspective = 0f;
            env.FogSkyAffect = 0.1f;
            // Bounce light off the sunlit sand and rock, and faint shafts of sunlight in the haze.
            env.SsilEnabled = true;
            env.SsilRadius = 4f;
            env.SsilIntensity = 0.8f;
            env.VolumetricFogEnabled = false; // reads as haze over the bright sand; SSIL carries the bounce light
            env.VolumetricFogDensity = 0.0015f;
            env.VolumetricFogAlbedo = stage.FogColor.ToGodot();
            env.VolumetricFogAnisotropy = 0.6f;
            env.VolumetricFogLength = 120f;
            env.VolumetricFogSkyAffect = 0f;
            sun.LightVolumetricFogEnergy = 1f;
        }

        void BuildProps()
        {
            // Cute dressing from the core: grass tufts, flower patches, bushes and puffy clouds.
            _props.AddChild(Toon.Scenery(Decor.Ground(Run.Stage, Run.Rail), 0f, true));
            _props.AddChild(Toon.Clouds(Decor.Clouds(Run.Stage, Run.Rail), 0.35f));

            var material = Toon.Material(Colors.White, MakeTexture(Textures.Rock(Run.Stage), 128),
                triplanar: true, uvScale: new Vector3(0.35f, 0.35f, 0.35f), outline: 0.03f, rim: 0.2f, flat: true);
            RockMaterial = material;
            // Chunky low-poly rocks: few-sided spheres and boxes with flat facets.
            PrimitiveMesh[] meshes =
            {
                new SphereMesh { RadialSegments = 7, Rings = 4 },
                new SphereMesh { RadialSegments = 6, Rings = 3 },
                new CylinderMesh { TopRadius = 0.32f, BottomRadius = 0.5f, RadialSegments = 6, Rings = 1 },
            };
            foreach (var mesh in meshes)
                mesh.Material = material;
            foreach (var placement in Run.Props)
            {
                var prop = new MeshInstance3D { Mesh = meshes[(int)placement.Shape] };
                _props.AddChild(prop);
                prop.Scale = new Vector3(placement.Scale.X, placement.Scale.Y, placement.Scale.Z);
                prop.Rotation = new Vector3(0f, -placement.Yaw, 0f);
                prop.Position = placement.Position.ToGodot();
            }
        }

        void SpawnFlash(Vector3 at, bool hit)
        {
            var light = new OmniLight3D
            {
                LightColor = hit ? new Color(1f, 0.95f, 0.7f) : new Color(0.8f, 0.85f, 1f),
                LightEnergy = hit ? 8f : 3f,
                OmniRange = hit ? 6f : 4f,
            };
            float radius = hit ? 0.22f : 0.12f;
            var orb = new MeshInstance3D
            {
                Mesh = new SphereMesh
                {
                    Radius = radius,
                    Height = radius * 2f,
                    Material = new StandardMaterial3D
                    {
                        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                        AlbedoColor = new Color(1f, 1f, 0.85f),
                    },
                },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            light.AddChild(orb);
            AddChild(light);
            light.GlobalPosition = at;
            var tween = light.CreateTween().SetParallel();
            tween.TweenProperty(light, "light_energy", 0f, 0.25f);
            tween.TweenProperty(orb, "scale", Vector3.One * 3f, 0.25f);
            tween.Chain().TweenCallback(Callable.From(light.QueueFree));
        }
    }
}
