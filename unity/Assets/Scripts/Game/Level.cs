using System.Collections;
using System.Collections.Generic;
using HyraxDefender.Core;
using UnityEngine;
using Pose = HyraxDefender.Core.Pose;

namespace HyraxDefender
{
    /// <summary>Unity view of a run: draws the core's game, plays its sounds and feeds input back.</summary>
    public class Level : MonoBehaviour
    {
        [Tooltip("Stage this level scene plays (canyon, scrubland, rocky_outcrop).")]
        [SerializeField] string stageId = "canyon";

        [Header("Scene references")]
        [SerializeField] Camera viewCamera;
        [SerializeField] Renderer ground;
        [SerializeField] Transform props;
        [SerializeField] Transform actors;
        [SerializeField] GameHUD hud;
        [SerializeField] AudioSource gunshotSound;

        [Header("Actor prefabs (matched to core species by name)")]
        [SerializeField] Hyrax hyraxPrefab;
        [SerializeField] FallingRock rockPrefab;
        [SerializeField] Predator eaglePrefab;
        [SerializeField] Predator snakePrefab;
        [SerializeField] Predator[] fourLeggedPrefabs;

        [Header("Scenery")]
        [SerializeField] Material groundMaterial;
        [SerializeField] Material propMaterial;
        [Tooltip("Box, sphere and prism, in core PropShape order.")]
        [SerializeField] Mesh[] propMeshes;
        [SerializeField] Material flashMaterial;
        [SerializeField] Mesh flashMesh;

        public Run Run { get; private set; }
        /// <summary>Player 1's crosshair, in screen pixels: follows the mouse, or the pad when playing solo.</summary>
        public Vector2 Player1Screen { get; private set; }
        /// <summary>Player 2's crosshair, in screen pixels (moved with arrows or a gamepad stick).</summary>
        public Vector2 Player2Screen { get; private set; }
        public bool AiDebug => GameSettings.AiDebug;

        readonly Dictionary<Species, ActorView> _prefabs = new Dictionary<Species, ActorView>();
        readonly Dictionary<Actor, ActorView> _views = new Dictionary<Actor, ActorView>();
        readonly Dictionary<Actor, Transform> _rockMarkers = new Dictionary<Actor, Transform>();
        readonly List<DebugLine> _debugLines = new List<DebugLine>();
        Mesh _debugMesh;
        Material _debugMaterial;
        Light _trailLight;
        Mesh _cylinderMesh;
        Material _markerMaterial;
        readonly Dictionary<Species, Material> _pickupMaterials = new Dictionary<Species, Material>();
        ParticleRenderer _particles;

        void Awake()
        {
            _prefabs[Species.Hyrax] = hyraxPrefab;
            _prefabs[Species.FallingRock] = rockPrefab;
            _prefabs[Species.Eagle] = eaglePrefab;
            _prefabs[Species.Snake] = snakePrefab;
            foreach (var prefab in fourLeggedPrefabs)
                if (System.Enum.TryParse(prefab.name, out Species species))
                    _prefabs[species] = prefab;

            var cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _cylinderMesh = cylinder.GetComponent<MeshFilter>().sharedMesh;
            Destroy(cylinder);
            _markerMaterial = new Material(flashMaterial) { color = new Color(1f, 0.25f, 0.15f) };
        }

        void Start()
        {
            var board = LinkDriver.Autoplay ? null : Session.Board; // the bot never touches the high scores
            if (Session.PendingResume != null)
            {
                Run = Run.Resume(Session.PendingResume, board);
                Session.PendingResume = null;
            }
            else
            {
                Run = new Run(Stages.ById(stageId) ?? Session.SelectedStage ?? Stages.Canyon, board, players: GameSettings.Players);
            }
            Player1Screen = GameInput.PointerPosition;
            Player2Screen = new Vector2(Screen.width * 0.65f, Screen.height * 0.5f);
            Session.SelectedStage = Run.Stage;

            _particles = new GameObject("Particles").AddComponent<ParticleRenderer>();
            ApplyStageLook();
            BuildProps();
            Run.ActorSpawned += SpawnView;
            Run.ActorRemoved += RemoveView;
            Run.FeedbackRaised += OnFeedback;
            Run.SoundPlayed += OnSound;
            Run.EffectSpawned += OnEffect;
            Run.Score.ReloadStateChanged += OnReloadState;
            Run.Score.RunEnded += OnRunEnded;
            AddTrailLight();
            AudioDriver.Instance?.PlayMusic(SoundBank.LevelMusic, true);
            AudioDriver.AddButtonSounds(hud.gameObject);
            hud.Bind(this);
            foreach (var actor in Run.Actors)
                SpawnView(actor);
            Run.Start();
            Run.Score.EmitAll();
            PlaceCamera();
        }

        void OnDestroy()
        {
            if (Run == null)
                return;
            Run.ActorSpawned -= SpawnView;
            Run.ActorRemoved -= RemoveView;
            Run.FeedbackRaised -= OnFeedback;
            Run.SoundPlayed -= OnSound;
            Run.EffectSpawned -= OnEffect;
            Run.Score.ReloadStateChanged -= OnReloadState;
            Run.Score.RunEnded -= OnRunEnded;
        }

        void OnRunEnded(RunResults results)
        {
            Session.LastResults = results;
            StartCoroutine(GoToGameOver());
        }

        static IEnumerator GoToGameOver()
        {
            yield return new WaitForSecondsRealtime(2.5f); // let the last banner and sounds land
            ScreenKit.Load(Session.GameOverScene);
        }

        /// <summary>A warm point light riding ahead of the camera, over the ground where hyraxes come out.</summary>
        void AddTrailLight()
        {
            _trailLight = new GameObject("TrailLight").AddComponent<Light>();
            _trailLight.type = LightType.Point;
            _trailLight.color = Run.Stage.SunColor.ToUnity();
            _trailLight.intensity = 6f;
            _trailLight.range = 16f;
            _trailLight.shadows = LightShadows.None;
        }

        /// <summary>The stage's rock material, so hyrax refuges match the other rocks.</summary>
        public static Material RockMaterial { get; private set; }

        static void OnSound(SoundEvent sound) => AudioDriver.Instance?.Play(sound);

        void OnEffect(EffectEvent effect) => _particles.Spawn(effect);

        static void OnReloadState(bool reloading)
        {
            if (reloading)
                AudioDriver.Instance?.Play(SoundBank.Reload, 0.8f);
        }

        void Update()
        {
            if (LinkDriver.Switching)
                return; // hold this exact moment while Godot takes over
            if (Run.Score.RunActive && Time.timeScale > 0f && Time.frameCount != GameHUD.LastUnpauseFrame)
            {
                if (GameInput.PointerMoved)
                    Player1Screen = GameInput.PointerPosition;
                if (GameInput.ShootPressed && !hud.PointerOverButton)
                    Fire(GameInput.PointerPosition, 0);
                else if (GameInput.ReloadPressed)
                    Run.Reload(0);

                // The pad set is Player 2 in co-op; solo, it drives Player 1 so a controller alone is enough.
                int padPlayer = Run.Players == 2 ? 1 : 0;
                Vector2 aim = (padPlayer == 1 ? Player2Screen : Player1Screen) + GameInput.PadAim * (Screen.height * 0.9f * Time.unscaledDeltaTime);
                aim = new Vector2(Mathf.Clamp(aim.x, 0f, Screen.width), Mathf.Clamp(aim.y, 0f, Screen.height));
                if (padPlayer == 1)
                    Player2Screen = aim;
                else
                    Player1Screen = aim;
                if (GameInput.PadShootPressed)
                    Fire(aim, padPlayer);
                else if (GameInput.PadReloadPressed)
                    Run.Reload(padPlayer);
                if (GameInput.WhistlePressed && !Run.UseWhistle())
                    AudioDriver.Instance?.Play(SoundBank.DryFire, 0.7f);
            }
            if (GameInput.DebugTogglePressed)
            {
                GameSettings.AiDebug = !GameSettings.AiDebug;
                GameSettings.Save();
            }
            if (GameInput.SwitchEnginePressed)
                SwitchEngine();

            if (LinkDriver.Autoplay && ReplayBot.Decide(Run, out Vec3 target))
                FireRay(Run.Camera.Position, target - Run.Camera.Position);
            Run.Update(Time.deltaTime);
            PlaceCamera();
            foreach (var view in _views.Values)
                view.Sync();
            UpdateRockMarkers();
            DrawAiDebug();
            Pose camera = Run.Camera;
            _trailLight.transform.position = (camera.Position + camera.Forward.Flat.Normalized * 17f + Vec3.Up * 4f).ToUnity();
            hud.SetTrackProgress(Run.Progress);
            AudioDriver.Instance?.SetMusicPitch(Run.InFinalStretch && Run.Score.RunActive ? 1.07f : 1f);
        }

        void PlaceCamera()
        {
            Pose pose = Run.RenderCamera;
            viewCamera.transform.SetPositionAndRotation(pose.Position.ToUnity(), pose.Rotation());
            viewCamera.fieldOfView = Run.RenderFieldOfView;
        }

        void Fire(Vector2 screenPosition, int player)
        {
            Ray ray = viewCamera.ScreenPointToRay(screenPosition);
            FireRay(ray.origin.ToCore(), ray.direction.ToCore(), player);
        }

        void FireRay(Vec3 origin, Vec3 direction, int player = 0)
        {
            ShotOutcome shot = Run.Fire(origin, direction, player);
            if (!shot.Fired)
            {
                hud.DryFire(player);
                if (Run.Score.RunActive && !Run.Score.ReloadingOf(player))
                    AudioDriver.Instance?.Play(SoundBank.DryFire, 0.7f);
                return;
            }
            gunshotSound.pitch = Random.Range(0.92f, 1.08f);
            gunshotSound.Play();
            SpawnFlash(shot.FlashPoint.ToUnity(), shot.Hit);
            hud.ShotFired(shot.Hit, player);
        }

        /// <summary>Hands this exact run to the Godot build, which carries on from this moment.</summary>
        public void SwitchEngine() => LinkDriver.Instance?.RequestSwitch(Run.Score.RunActive ? Run.Record : null);

        void SpawnView(Actor actor)
        {
            var view = _prefabs.TryGetValue(actor.Species, out var prefab) && prefab != null
                ? Instantiate(prefab, actors)
                : CreatePickupView(actor.Species);
            if (actor.Kind == ActorKind.Predator || actor.Kind == ActorKind.Rock)
                Toon.Apply(view.gameObject, 0.022f);
            view.Bind(actor);
            _views[actor] = view;
            if (actor is Core.FallingRock)
            {
                var marker = new GameObject("RockMarker");
                marker.transform.SetParent(actors, false);
                marker.AddComponent<MeshFilter>().sharedMesh = _cylinderMesh;
                var markerRenderer = marker.AddComponent<MeshRenderer>();
                markerRenderer.sharedMaterial = _markerMaterial;
                markerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _rockMarkers[actor] = marker.transform;
            }
        }

        /// <summary>A reward pickup built from primitives, each with its own colour and glow (a point light).</summary>
        ActorView CreatePickupView(Species species)
        {
            (Color color, Vector3 size, PrimitiveType shape) = species switch
            {
                Species.Marula => (new Color(0.75f, 0.85f, 0.2f), new Vector3(0.75f, 0.7f, 0.75f), PrimitiveType.Sphere),
                Species.WaterGourd => (new Color(0.35f, 0.7f, 1f), new Vector3(0.6f, 0.95f, 0.6f), PrimitiveType.Capsule),
                Species.Whistle => (new Color(0.85f, 0.88f, 0.95f), new Vector3(0.35f, 0.5f, 0.35f), PrimitiveType.Cylinder),
                _ => (new Color(1f, 0.78f, 0.15f), new Vector3(0.55f, 0.55f, 1.1f), PrimitiveType.Sphere),
            };
            var root = new GameObject(species.ToString());
            root.transform.SetParent(actors, false);
            var body = GameObject.CreatePrimitive(shape);
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = size;
            if (species == Species.Whistle)
                body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var renderer = body.GetComponent<MeshRenderer>();
            if (!_pickupMaterials.TryGetValue(species, out var material))
            {
                material = Toon.Material(color, rim: 0.6f);
                material.SetColor("_EmissionColor", color * 1.5f); // HDR, so bloom makes it glow
                _pickupMaterials[species] = material;
            }
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var glow = root.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = color;
            glow.intensity = 3f;
            glow.range = 4f;
            return root.AddComponent<ActorView>();
        }

        /// <summary>AI debug view: every technique as coloured lines (see Run.CollectDebugLines).</summary>
        void DrawAiDebug()
        {
            if (!GameSettings.AiDebug)
            {
                _debugLines.Clear();
                return;
            }
            if (_debugMesh == null)
            {
                _debugMesh = new Mesh { name = "AiDebug" };
                _debugMesh.MarkDynamic();
                _debugMaterial = Resources.Load<Material>("Materials/DebugLines");
            }
            Run.CollectDebugLines(_debugLines);
            const int copies = 3; // stacked copies: lines are only 1 pixel wide
            var points = new Vector3[_debugLines.Count * 2 * copies];
            var colors = new Color[points.Length];
            var indices = new int[points.Length];
            for (int i = 0; i < points.Length / 2; i++)
            {
                DebugLine line = _debugLines[i / copies];
                var lift = new Vector3(0f, 0.12f + (i % copies) * 0.04f, 0f);
                points[i * 2] = line.From.ToUnity() + lift;
                points[i * 2 + 1] = line.To.ToUnity() + lift;
                colors[i * 2] = colors[i * 2 + 1] = line.Color.ToUnity();
                indices[i * 2] = i * 2;
                indices[i * 2 + 1] = i * 2 + 1;
            }
            _debugMesh.Clear();
            _debugMesh.vertices = points;
            _debugMesh.colors = colors;
            _debugMesh.SetIndices(indices, MeshTopology.Lines, 0);
            _debugMesh.RecalculateBounds();
            if (_debugMaterial != null)
                Graphics.RenderMesh(new RenderParams(_debugMaterial), _debugMesh, 0, Matrix4x4.identity);
        }

        void RemoveView(Actor actor)
        {
            if (_views.TryGetValue(actor, out var view))
            {
                Destroy(view.gameObject);
                _views.Remove(actor);
            }
            if (_rockMarkers.TryGetValue(actor, out var marker))
            {
                Destroy(marker.gameObject);
                _rockMarkers.Remove(actor);
            }
        }

        void UpdateRockMarkers()
        {
            foreach (var pair in _rockMarkers)
            {
                var rock = (Core.FallingRock)pair.Key;
                bool show = rock.HitEnabled;
                pair.Value.gameObject.SetActive(show);
                if (!show)
                    continue;
                // A red ring that tightens as the rock comes down.
                float radius = Mathf.Lerp(2.6f, 1.2f, rock.FallProgress);
                float pulse = 1f + Mathf.Sin(Time.time * 18f) * 0.06f;
                pair.Value.position = rock.TargetPoint.ToUnity() + Vector3.up * 0.03f;
                pair.Value.localScale = new Vector3(radius * 2f * pulse, 0.01f, radius * 2f * pulse);
            }
        }

        // Particles and sounds for feedback come from the core (EffectSpawned, SoundPlayed).
        void OnFeedback(Feedback feedback) => hud.ShowFeedback(feedback, viewCamera);

        /// <summary>Sun, fill light, sky, fog and grading from the stage's light settings, plus toon ground and scenery.</summary>
        void ApplyStageLook()
        {
            StageDef stage = Run.Stage;
            ground.sharedMaterial = Toon.Material(Color.white, Toon.Texture(Textures.Ground(stage), 256), triplanar: true,
                uvScale: Vector3.one * 0.25f, rim: 0f);
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (root.transform == actors)
                    continue;
                // The giant cage frames and 10x fences wall off the view like scaffolding;
                // the open habitat reads better.
                foreach (var piece in root.GetComponentsInChildren<Transform>(true))
                    if (piece.name.StartsWith("cage_bars") || (piece.name.StartsWith("fence_section") && piece.lossyScale.y >= 5f))
                        piece.gameObject.SetActive(false);
                Toon.Apply(root, 0.03f);
            }
            Light sun = null;
            foreach (var light in FindObjectsByType<Light>())
                if (light.type == LightType.Directional)
                    sun = light;
            StageLook.Apply(stage, sun, viewCamera);
        }

        void BuildProps()
        {
            // Cute dressing from the core: grass tufts, flower patches, bushes and puffy clouds.
            Toon.Scenery(Decor.Ground(Run.Stage, Run.Rail), props, 0f, true);
            Toon.Clouds(Decor.Clouds(Run.Stage, Run.Rail), props, 0.35f);

            var material = Toon.Material(Color.white, Toon.Texture(Textures.Rock(Run.Stage), 128), triplanar: true,
                uvScale: Vector3.one * 0.35f, outline: 0.03f, rim: 0.2f, flat: true);
            RockMaterial = material;
            // Chunky low-poly rocks: few-sided spheres and a tapered prism with flat facets.
            Mesh[] meshes = { LowPoly.Sphere(7, 4), LowPoly.Sphere(6, 3), LowPoly.Prism(6, 0.32f, 0.5f) };
            foreach (var placement in Run.Props)
            {
                var prop = new GameObject("Prop");
                prop.transform.SetParent(props, false);
                prop.AddComponent<MeshFilter>().sharedMesh = meshes[(int)placement.Shape];
                prop.AddComponent<MeshRenderer>().sharedMaterial = material;
                prop.transform.localScale = placement.Scale.ToUnity();
                prop.transform.localRotation = Quaternion.Euler(0f, placement.Yaw * Mathf.Rad2Deg, 0f);
                prop.transform.localPosition = placement.Position.ToUnity();
            }
        }

        void SpawnFlash(Vector3 at, bool hit)
        {
            var flash = new GameObject("Flash");
            flash.transform.SetParent(transform);
            flash.transform.position = at;
            var flashLight = flash.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.color = hit ? new Color(1f, 0.95f, 0.7f) : new Color(0.8f, 0.85f, 1f);
            flashLight.intensity = hit ? 8f : 3f;
            flashLight.range = hit ? 6f : 4f;

            var orb = new GameObject("Orb");
            orb.transform.SetParent(flash.transform, false);
            orb.transform.localScale = Vector3.one * (hit ? 0.45f : 0.25f);
            orb.AddComponent<MeshFilter>().sharedMesh = flashMesh;
            var orbRenderer = orb.AddComponent<MeshRenderer>();
            orbRenderer.sharedMaterial = flashMaterial;
            orbRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            StartCoroutine(FadeFlash(flashLight, orb.transform));
        }

        static IEnumerator FadeFlash(Light flashLight, Transform orb)
        {
            const float duration = 0.25f;
            float startIntensity = flashLight.intensity;
            Vector3 startScale = orb.localScale;
            for (float elapsed = 0f; elapsed < duration;)
            {
                yield return null;
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Min(elapsed / duration, 1f);
                flashLight.intensity = Mathf.Lerp(startIntensity, 0f, t);
                orb.localScale = Vector3.Lerp(startScale, startScale * 3f, t);
            }
            Destroy(flashLight.gameObject);
        }
    }
}
