using System.Collections.Generic;
using Godot;
using HyraxDefender.Core;

namespace HyraxDefender
{
    /// <summary>
    /// Godot view of a run. The shared core (core/Runtime) plays the game; this node
    /// draws it, plays sounds and effects, and passes mouse and keyboard input back.
    /// </summary>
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

        readonly Dictionary<Species, PackedScene> _packed = new Dictionary<Species, PackedScene>();
        readonly Dictionary<Actor, ActorView> _views = new Dictionary<Actor, ActorView>();
        readonly Dictionary<Actor, MeshInstance3D> _rockMarkers = new Dictionary<Actor, MeshInstance3D>();
        Camera3D _camera;
        MeshInstance3D _ground;
        Node3D _props, _actors;
        GameHud _hud;
        AudioStreamPlayer _gunshot;
        StandardMaterial3D _markerMaterial;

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
                Run = new Run(Session.SelectedStage ?? Stages.Canyon, board);
            }
            Session.SelectedStage = Run.Stage;

            ApplyStageLook();
            BuildProps();
            Run.ActorSpawned += SpawnView;
            Run.ActorRemoved += RemoveView;
            Run.FeedbackRaised += OnFeedback;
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
            _hud.SetTrackProgress(Run.Progress);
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
            if (LinkNode.Switching || !Run.Score.RunActive)
                return;
            if (e.IsActionPressed("shoot"))
                Fire(GetViewport().GetMousePosition());
            else if (e.IsActionPressed("reload"))
                Run.Reload();
        }

        void PlaceCamera()
        {
            _camera.GlobalTransform = Run.RenderCamera.ToGodot();
            _camera.Fov = Run.RenderFieldOfView;
        }

        void Fire(Vector2 screenPosition)
        {
            Vector3 origin = _camera.ProjectRayOrigin(screenPosition);
            Vector3 direction = _camera.ProjectRayNormal(screenPosition);
            FireRay(origin.ToCore(), direction.ToCore());
        }

        void FireRay(Vec3 origin, Vec3 direction)
        {
            ShotOutcome shot = Run.Fire(origin, direction);
            if (!shot.Fired)
            {
                _hud.DryFire();
                return;
            }
            _gunshot.PitchScale = (float)GD.RandRange(0.92, 1.08);
            _gunshot.Play();
            SpawnFlash(shot.FlashPoint.ToGodot(), shot.Hit);
            _hud.ShotFired(shot.Hit);
        }

        /// <summary>Hands this exact run to the Unity build, which carries on from this moment.</summary>
        public void SwitchEngine() => Session.SwitchToUnity(Run.Score.RunActive ? Run.Record : null);

        void SpawnView(Actor actor)
        {
            var view = _packed.TryGetValue(actor.Species, out var scene) ? scene.Instantiate<ActorView>() : CreatePodView();
            _actors.AddChild(view);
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

        /// <summary>Golden acacia pod, built from primitives: a glowing gold capsule.</summary>
        static ActorView CreatePodView()
        {
            var root = new ActorView { Name = "GoldenPod" };
            var gold = new Color(1f, 0.78f, 0.15f);
            var pod = new MeshInstance3D
            {
                Mesh = new SphereMesh
                {
                    Radius = 0.5f,
                    Height = 1f,
                    Material = new StandardMaterial3D
                    {
                        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                        AlbedoColor = gold,
                    },
                },
                Scale = new Vector3(0.55f, 0.55f, 1.1f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            root.AddChild(pod);
            root.AddChild(new OmniLight3D { LightColor = new Color(1f, 0.8f, 0.3f), LightEnergy = 3f, OmniRange = 4f });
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
            Vector3 at = feedback.Point.ToGodot();
            if (feedback.Kind == FeedbackKind.Bonus || feedback.Kind == FeedbackKind.ExtraLife)
                SpawnBurst(at, new Color(1f, 0.8f, 0.15f), 22);
            else if (feedback.Kind == FeedbackKind.Tagged || feedback.Kind == FeedbackKind.RushStopped)
                SpawnBurst(at, new Color(1f, 0.85f, 0.3f), feedback.HasBonus ? 18 : 10);
            else if (feedback.Kind == FeedbackKind.RockLanded)
                SpawnBurst(at, new Color(0.6f, 0.55f, 0.5f), 8);
            else if (feedback.Kind == FeedbackKind.Saved)
                SpawnBurst(at, new Color(0.5f, 1f, 0.5f), 6);
        }

        void ApplyStageLook()
        {
            _ground.MaterialOverride = new StandardMaterial3D { AlbedoColor = Run.Stage.GroundColor.ToGodot() };
        }

        void BuildProps()
        {
            var material = new StandardMaterial3D { AlbedoColor = Run.Stage.PropColor.ToGodot() };
            PrimitiveMesh[] meshes = { new BoxMesh(), new SphereMesh(), new PrismMesh() };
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

        /// <summary>Little cubes flying out of an impact.</summary>
        void SpawnBurst(Vector3 at, Color color, int count)
        {
            var material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = color };
            var mesh = new BoxMesh { Material = material };
            for (int i = 0; i < count; i++)
            {
                var bit = new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                AddChild(bit);
                bit.GlobalPosition = at;
                float size = (float)GD.RandRange(0.08, 0.16);
                bit.Scale = Vector3.One * size;
                var direction = new Vector3((float)GD.RandRange(-1, 1), (float)GD.RandRange(-1, 1), (float)GD.RandRange(-1, 1)).Normalized();
                Vector3 velocity = direction * (float)GD.RandRange(3, 6) + Vector3.Up * 3f;
                Vector3 start = at;
                var tween = bit.CreateTween();
                tween.TweenMethod(Callable.From<float>(t =>
                {
                    float age = t * 0.5f;
                    bit.GlobalPosition = start + velocity * age + Vector3.Down * 7f * age * age;
                    bit.Rotation = new Vector3(age * 7f, age * 5f, 0f);
                    bit.Scale = Vector3.One * size * (1f - t);
                }), 0f, 1f, 0.5f);
                tween.TweenCallback(Callable.From(bit.QueueFree));
            }
        }
    }
}
