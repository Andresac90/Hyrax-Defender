using System.Collections;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// Runs a stage: carries the camera along the rail, spawns hyrax encounters and
    /// resolves the player's shots.
    /// </summary>
    public class Level : MonoBehaviour
    {
        /// <summary>Order must match the weights built in PickThreat().</summary>
        enum Threat { Eagle, Leopard, Snake, Rock }

        const float ShotRange = 200f;
        const float MissFlashDistance = 25f;
        /// <summary>No new encounters this close to the end of the track.</summary>
        const float EndQuietTime = 6f;
        const float PropSpacing = 6f;

        [Tooltip("Used when this scene is played directly instead of from the main menu.")]
        [SerializeField] StageData fallbackStage;

        [Header("Scene references")]
        [SerializeField] RailPath rail;
        [SerializeField] Transform railFollow;
        [SerializeField] Camera viewCamera;
        [SerializeField] Renderer ground;
        [SerializeField] Transform props;
        [SerializeField] Transform actors;
        [SerializeField] GameHUD hud;
        [SerializeField] AudioSource gunshotSound;
        [SerializeField] LayerMask targetsMask;

        [Header("Actor prefabs")]
        [SerializeField] Hyrax hyraxPrefab;
        [SerializeField] FallingRock rockPrefab;
        [SerializeField] Predator eaglePrefab;
        [SerializeField] Predator snakePrefab;
        [Tooltip("A \"leopard\" threat picks one of these at random.")]
        [SerializeField] Predator[] fourLeggedPrefabs;

        [Header("Scenery")]
        [SerializeField] Material groundMaterial;
        [SerializeField] Material propMaterial;
        [Tooltip("Box, sphere and prism.")]
        [SerializeField] Mesh[] propMeshes;
        [SerializeField] Material flashMaterial;
        [SerializeField] Mesh flashMesh;

        [Header("Encounter placement")]
        [SerializeField] float spawnDistanceMin = 16f;
        [SerializeField] float spawnDistanceMax = 24f;
        [SerializeField] float spawnLateralRange = 6f;
        [SerializeField] float threatDelayMin = 0.4f;
        [SerializeField] float threatDelayMax = 1f;
        [SerializeField] float rockDropHeight = 9f;

        StageData _stage;
        System.Random _rng;
        float _elapsed;
        float _nextEncounterTime;

        GameState State => GameState.Instance;

        void Awake()
        {
            Shootable.Frozen = false;
            State.RunEnded += OnRunEnded;
        }

        void OnDestroy()
        {
            if (GameState.Instance != null)
                GameState.Instance.RunEnded -= OnRunEnded;
        }

        void Start()
        {
            // Falls back to a default stage so the scene can be played directly.
            _stage = State.Stage != null ? State.Stage : fallbackStage;
            _rng = new System.Random();
            ApplyStageLook();
            ScatterProps();
            PlaceCamera(0f);
            _nextEncounterTime = _stage.firstEncounterDelay;
            State.StartRun(_stage);
        }

        void Update()
        {
            if (!State.RunActive)
                return;

            HandleInput();

            _elapsed += Time.deltaTime;
            float ratio = Mathf.Clamp01(_elapsed / _stage.durationSec);
            PlaceCamera(ratio);
            hud.SetTrackProgress(ratio);

            if (_elapsed >= _nextEncounterTime && _elapsed < _stage.durationSec - EndQuietTime)
            {
                SpawnEncounter();
                _nextEncounterTime += RandRange(_stage.encounterIntervalMin, _stage.encounterIntervalMax);
            }

            if (ratio >= 1f)
                State.EndRun(true);
        }

        void HandleInput()
        {
            // No shooting while paused, or on the click that pressed a pause-menu button.
            if (Time.timeScale == 0f || Time.frameCount == GameHUD.LastUnpauseFrame)
                return;
            if (GameInput.ShootPressed)
                Fire(GameInput.PointerPosition);
            else if (GameInput.ReloadPressed)
                State.StartReload();
        }

        void PlaceCamera(float ratio)
        {
            rail.SampleRatio(ratio, out Vector3 position, out Quaternion rotation);
            railFollow.SetPositionAndRotation(position, rotation);
        }

        void Fire(Vector2 screenPosition)
        {
            if (!State.TryFire())
                return;

            gunshotSound.Play();

            Ray ray = viewCamera.ScreenPointToRay(screenPosition);
            // Make sure colliders that moved this frame are where the ray expects them.
            Physics.SyncTransforms();
            if (Physics.Raycast(ray, out RaycastHit hit, ShotRange, targetsMask, QueryTriggerInteraction.Collide) &&
                hit.collider.GetComponentInParent<Shootable>() is Shootable target)
            {
                target.OnShot(hit.point);
                SpawnFlash(hit.point);
            }
            else
            {
                State.RegisterMiss();
                SpawnFlash(ray.origin + ray.direction * MissFlashDistance);
            }
        }

        void SpawnEncounter()
        {
            Vector3 forward = viewCamera.transform.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 cameraPosition = viewCamera.transform.position;

            Vector3 spot = cameraPosition
                + forward * RandRange(spawnDistanceMin, spawnDistanceMax)
                + right * RandRange(-spawnLateralRange, spawnLateralRange);
            spot.y = 0f;

            Hyrax hyrax = Instantiate(hyraxPrefab, spot, Quaternion.identity, actors);
            hyrax.exposureTime = _stage.hyraxExposureTime;
            hyrax.transform.LookAt(new Vector3(cameraPosition.x, 0f, cameraPosition.z), Vector3.up);

            // Roll everything now so the encounter is decided the moment it spawns.
            int threat = PickThreat();
            if (threat < 0)
                return;
            Vector3 side = right * (_rng.NextDouble() < 0.5 ? 1f : -1f);
            bool willRush = _rng.NextDouble() < _stage.rushChance;
            float delay = RandRange(threatDelayMin, threatDelayMax);
            StartCoroutine(SpawnThreatAfter(delay, (Threat)threat, hyrax, side, willRush));
        }

        int PickThreat()
        {
            float[] weights =
            {
                _stage.eagleWeight,
                _stage.leopardWeight * 5f,
                _stage.snakeWeight,
                _stage.rockWeight,
            };
            float total = 0f;
            foreach (float weight in weights)
                total += weight;
            if (total <= 0f)
                return -1;
            double roll = _rng.NextDouble() * total;
            for (int i = 0; i < weights.Length; i++)
            {
                roll -= weights[i];
                if (roll < 0)
                    return i;
            }
            return weights.Length - 1;
        }

        IEnumerator SpawnThreatAfter(float delay, Threat threat, Hyrax prey, Vector3 side, bool willRush)
        {
            yield return new WaitForSeconds(delay);
            // The hyrax may already be gone when the timer fires.
            if (!State.RunActive || prey == null || !prey.IsVulnerable())
                yield break;
            Vector3 origin = prey.transform.position;

            if (threat == Threat.Rock)
            {
                FallingRock rock = Instantiate(rockPrefab, origin + Vector3.up * rockDropHeight, Quaternion.identity, actors);
                rock.Setup(prey);
                yield break;
            }

            // A "leopard" threat picks one of the four-legged animals at random.
            Predator prefab = threat switch
            {
                Threat.Eagle => eaglePrefab,
                Threat.Snake => snakePrefab,
                _ => fourLeggedPrefabs[_rng.Next(fourLeggedPrefabs.Length)],
            };
            Vector3 position = origin + side * prefab.spawnSideDistance + Vector3.up * prefab.spawnHeight;
            Predator predator = Instantiate(prefab, position, Quaternion.identity, actors);
            predator.Setup(prey, viewCamera, willRush);
        }

        void SpawnFlash(Vector3 at)
        {
            var flash = new GameObject("Flash");
            flash.transform.SetParent(transform);
            flash.transform.position = at;
            var flashLight = flash.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.color = new Color(1f, 0.95f, 0.7f);
            flashLight.intensity = 4f;
            flashLight.range = 4f;

            var orb = new GameObject("Orb");
            orb.transform.SetParent(flash.transform, false);
            orb.transform.localScale = Vector3.one * 0.3f;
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
                elapsed += Time.deltaTime;
                float t = Mathf.Min(elapsed / duration, 1f);
                flashLight.intensity = Mathf.Lerp(startIntensity, 0f, t);
                orb.localScale = Vector3.Lerp(startScale, startScale * 3f, t);
            }
            Destroy(flashLight.gameObject);
        }

        void ApplyStageLook()
        {
            var material = new Material(groundMaterial) { color = _stage.groundColor };
            ground.sharedMaterial = material;
        }

        /// <summary>Placeholder scenery: random rocks along both sides of the rail.</summary>
        void ScatterProps()
        {
            var propRng = new System.Random(_stage.rngSeed + 7919);
            var material = new Material(propMaterial) { color = _stage.propColor };

            float length = rail.Length;
            for (float offset = 0f; offset < length; offset += PropSpacing)
            {
                rail.Sample(offset, out Vector3 framePosition, out Quaternion frameRotation);
                Vector3 frameRight = frameRotation * Vector3.right;
                foreach (float side in new[] { -1f, 1f })
                {
                    if (propRng.NextDouble() > _stage.propDensity)
                        continue;
                    var prop = new GameObject("Prop");
                    prop.transform.SetParent(props, false);
                    prop.AddComponent<MeshFilter>().sharedMesh = propMeshes[propRng.Next(propMeshes.Length)];
                    prop.AddComponent<MeshRenderer>().sharedMaterial = material;
                    float size = Range(propRng, 1.5f, 6f);
                    prop.transform.localScale = new Vector3(
                        size * Range(propRng, 0.7f, 1.4f),
                        size * Range(propRng, 0.5f, 1.5f),
                        size * Range(propRng, 0.7f, 1.4f));
                    prop.transform.localRotation = Quaternion.Euler(0f, (float)propRng.NextDouble() * 360f, 0f);
                    Vector3 propPosition = framePosition + frameRight * side * Range(propRng, 9f, 35f);
                    propPosition.y = 0f;
                    prop.transform.localPosition = propPosition;
                }
            }
        }

        void OnRunEnded(RunResults results) => Shootable.Frozen = true;

        float RandRange(float min, float max) => Range(_rng, min, max);

        static float Range(System.Random rng, float min, float max) =>
            min + (float)rng.NextDouble() * (max - min);
    }
}
