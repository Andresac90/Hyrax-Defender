using System;
using System.Collections.Generic;

namespace HyraxDefender.Core
{
    /// <summary>Outcome of one trigger pull, for the view's sound and muzzle flash.</summary>
    public readonly struct ShotOutcome
    {
        /// <summary>False when out of ammo, reloading or the run is over: nothing happened.</summary>
        public readonly bool Fired;
        public readonly bool Hit;
        /// <summary>Where the flash goes: the hit point, or a point down the ray on a miss.</summary>
        public readonly Vec3 FlashPoint;
        public ShotOutcome(bool fired, bool hit, Vec3 flashPoint) { Fired = fired; Hit = hit; FlashPoint = flashPoint; }
    }

    /// <summary>
    /// One play-through of a stage: the whole game simulation. Views call Update every
    /// frame, forward Fire and Reload, and draw Camera, Actors and Props. The simulation
    /// runs in fixed 1/60 s steps, so a given stage, seed and input give the same run in
    /// every engine.
    /// </summary>
    public sealed class Run
    {
        public const float StepSeconds = 1f / 60f;
        public const float ShotRange = 200f;
        public const float MissFlashDistance = 25f;
        /// <summary>No new encounters this close to the end of the track.</summary>
        public const float EndQuietTime = 6f;

        // Encounter placement
        const float SpawnDistanceMin = 16f, SpawnDistanceMax = 24f, SpawnLateralRange = 6f;
        const float ThreatDelayMin = 0.4f, ThreatDelayMax = 1f;
        const float RockDropHeight = 9f;

        public StageDef Stage { get; }
        public Rail Rail { get; }
        public ScoreKeeper Score { get; }
        public IReadOnlyList<Actor> Actors => _actors;
        public IReadOnlyList<PropPlacement> Props { get; }

        /// <summary>Simulated seconds since the run started.</summary>
        public float Elapsed { get; private set; }
        /// <summary>Track progress, 0..1.</summary>
        public float Progress { get; private set; }
        /// <summary>Camera at the last simulation step (what shots and rushes use).</summary>
        public Pose Camera { get; private set; }
        /// <summary>Camera between steps, for smooth drawing at any frame rate.</summary>
        public Pose RenderCamera => CameraAt(Elapsed + (Score.RunActive ? _accumulator : 0f));
        public int StepCount { get; private set; }

        /// <summary>Raised when an actor enters play, so the view can create its model.</summary>
        public event Action<Actor> ActorSpawned;
        /// <summary>Raised when an actor leaves play, so the view can drop its model.</summary>
        public event Action<Actor> ActorRemoved;

        readonly Rng _rng;
        readonly List<Actor> _actors = new List<Actor>();
        readonly List<(float time, Action action)> _scheduled = new List<(float, Action)>();
        float _accumulator;
        float _nextEncounterTime;
        int _nextActorId = 1;
        bool _started;

        /// <param name="seed">Encounter seed; null uses the stage's own seed (same pattern every run).</param>
        /// <param name="highScores">Board to submit the final score to; null to skip.</param>
        public Run(StageDef stage, HighScores highScores = null, int? seed = null, Rail rail = null)
        {
            Stage = stage;
            Rail = rail ?? Rail.Default();
            Score = new ScoreKeeper(stage, highScores);
            _rng = new Rng((ulong)(seed ?? stage.RngSeed));
            Props = Scenery.Scatter(stage, Rail);
            Camera = CameraAt(0f);
            _nextEncounterTime = stage.FirstEncounterDelay;
        }

        /// <summary>Starts the clock and sends the initial HUD values. Subscribe to events first.</summary>
        public void Start()
        {
            if (_started)
                return;
            _started = true;
            Score.Start();
        }

        /// <summary>Advances the run by real frame time. Pass 0 (or don't call) while paused.</summary>
        public void Update(float deltaSeconds)
        {
            if (!_started || !Score.RunActive)
                return;
            _accumulator += Math.Min(deltaSeconds, 0.25f);
            while (_accumulator >= StepSeconds && Score.RunActive)
            {
                _accumulator -= StepSeconds;
                Step(StepSeconds);
            }
        }

        /// <summary>Exactly one fixed step, for tests and replays.</summary>
        public void Step() => Step(StepSeconds);

        /// <summary>Fires a flash-pellet along a ray in core space.</summary>
        public ShotOutcome Fire(Vec3 origin, Vec3 direction)
        {
            if (!Score.TryFire())
                return new ShotOutcome(false, false, origin);
            direction = direction.Normalized;
            Actor best = null;
            float bestDistance = ShotRange;
            foreach (var actor in _actors)
            {
                if (!actor.HitEnabled || actor.Removed)
                    continue;
                float? distance = actor.Raycast(origin, direction);
                if (distance.HasValue && distance.Value <= bestDistance)
                {
                    best = actor;
                    bestDistance = distance.Value;
                }
            }
            if (best == null)
            {
                Score.Miss();
                return new ShotOutcome(true, false, origin + direction * MissFlashDistance);
            }
            best.OnShot();
            return new ShotOutcome(true, true, origin + direction * bestDistance);
        }

        public void Reload() => Score.StartReload(Elapsed);

        Pose CameraAt(float time) =>
            CameraRig.FromRail(Rail.SampleRatio(Stage.DurationSec > 0f ? time / Stage.DurationSec : 1f));

        void Step(float dt)
        {
            StepCount++;
            Elapsed += dt;
            Progress = Ease.Clamp01(Elapsed / Stage.DurationSec);
            Camera = CameraAt(Elapsed);
            Score.Step(Elapsed);

            if (Elapsed >= _nextEncounterTime && Elapsed < Stage.DurationSec - EndQuietTime)
            {
                SpawnEncounter();
                _nextEncounterTime += _rng.Range(Stage.EncounterIntervalMin, Stage.EncounterIntervalMax);
            }

            for (int i = 0; i < _scheduled.Count; i++)
            {
                if (_scheduled[i].time > Elapsed)
                    continue;
                var action = _scheduled[i].action;
                _scheduled.RemoveAt(i--);
                action();
            }

            for (int i = 0; i < _actors.Count; i++)
                _actors[i].Step(dt);
            for (int i = _actors.Count - 1; i >= 0; i--)
            {
                if (!_actors[i].Removed)
                    continue;
                var actor = _actors[i];
                _actors.RemoveAt(i);
                ActorRemoved?.Invoke(actor);
            }

            if (Progress >= 1f)
                Score.End(true);
        }

        void Add(Actor actor)
        {
            actor.Id = _nextActorId++;
            _actors.Add(actor);
            ActorSpawned?.Invoke(actor);
        }

        void SpawnEncounter()
        {
            Pose camera = Camera;
            Vec3 forward = camera.Forward.Flat.Normalized;
            Vec3 right = Vec3.Cross(Vec3.Up, forward);
            Vec3 spot = camera.Position
                + forward * _rng.Range(SpawnDistanceMin, SpawnDistanceMax)
                + right * _rng.Range(-SpawnLateralRange, SpawnLateralRange);
            spot = spot.WithY(0f);

            var hyrax = new Hyrax(this, spot, (camera.Position.WithY(0f) - spot).Normalized, Stage.HyraxExposureTime);
            Add(hyrax);
            Score.HyraxSpawned();

            // Roll everything now so the pattern only depends on the seed.
            int threat = _rng.Weighted(Stage.EagleWeight, Stage.LeopardWeight * 5f, Stage.SnakeWeight, Stage.RockWeight);
            if (threat < 0)
                return;
            Vec3 side = right * (_rng.NextFloat() < 0.5f ? 1f : -1f);
            bool willRush = _rng.NextFloat() < Stage.RushChance;
            float delay = _rng.Range(ThreatDelayMin, ThreatDelayMax);
            Species species = threat switch
            {
                0 => Species.Eagle,
                1 => SpeciesCatalog.FourLeggedSpecies[_rng.Index(SpeciesCatalog.FourLeggedSpecies.Length)],
                2 => Species.Snake,
                _ => Species.FallingRock,
            };
            _scheduled.Add((Elapsed + delay, () => SpawnThreat(species, hyrax, side, willRush)));
        }

        void SpawnThreat(Species species, Hyrax prey, Vec3 side, bool willRush)
        {
            if (!Score.RunActive || prey.Removed || !prey.IsVulnerable)
                return;
            if (species == Species.FallingRock)
            {
                Add(new FallingRock(this, prey.Position + Vec3.Up * RockDropHeight, prey));
                return;
            }
            var stats = SpeciesCatalog.Predator(species);
            Vec3 position = prey.Position + side * stats.SpawnSideDistance + Vec3.Up * stats.SpawnHeight;
            Add(new Predator(this, species, position, prey, willRush));
        }
    }

    public enum PropShape { Box, Sphere, Prism }

    /// <summary>A placeholder rock beside the track. Unit-sized shape, scaled.</summary>
    public readonly struct PropPlacement
    {
        public readonly PropShape Shape;
        public readonly Vec3 Position, Scale;
        /// <summary>Turn around the up axis, in radians, clockwise seen from above (core space).</summary>
        public readonly float Yaw;
        public PropPlacement(PropShape shape, Vec3 position, Vec3 scale, float yaw)
        {
            Shape = shape; Position = position; Scale = scale; Yaw = yaw;
        }
    }

    public static class Scenery
    {
        const float PropSpacing = 6f;

        /// <summary>Random rocks along both sides of the rail, the same for every run of a stage.</summary>
        public static IReadOnlyList<PropPlacement> Scatter(StageDef stage, Rail rail)
        {
            var rng = new Rng((ulong)(stage.RngSeed + 7919));
            var props = new List<PropPlacement>();
            for (float offset = 0f; offset < rail.Length; offset += PropSpacing)
            {
                Pose frame = rail.Sample(offset);
                foreach (float side in new[] { -1f, 1f })
                {
                    if (rng.NextFloat() > stage.PropDensity)
                        continue;
                    var shape = (PropShape)rng.Index(3);
                    float size = rng.Range(1.5f, 6f);
                    var scale = new Vec3(size * rng.Range(0.7f, 1.4f), size * rng.Range(0.5f, 1.5f), size * rng.Range(0.7f, 1.4f));
                    float yaw = rng.NextFloat() * MathF.PI * 2f;
                    Vec3 position = (frame.Position + frame.Right * side * rng.Range(9f, 35f)).WithY(0f);
                    props.Add(new PropPlacement(shape, position, scale, yaw));
                }
            }
            return props;
        }
    }
}
