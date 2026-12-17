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

    public enum FeedbackKind { Tagged, RushStopped, Saved, Spooked, Captured, Missed, Damage, RockLanded, Bonus, ExtraLife, Dodged, PowerUp }

    /// <summary>Something worth a popup, sound or particle burst, at a point in core space.</summary>
    public readonly struct Feedback
    {
        public readonly FeedbackKind Kind;
        public readonly Vec3 Point;
        /// <summary>Score change (negative for a spook); 0 when no points moved.</summary>
        public readonly int Points;
        public readonly int Multiplier;
        /// <summary>Skill bonuses earned by this tag ("QUICK  BULLSEYE"), or null.</summary>
        public readonly string Label;
        public Feedback(FeedbackKind kind, Vec3 point, int points, int multiplier, string label = null)
        {
            Kind = kind; Point = point; Points = points; Multiplier = multiplier; Label = label;
        }

        /// <summary>True when the tag earned at least one skill bonus (views make it bigger).</summary>
        public bool HasBonus => !string.IsNullOrEmpty(Label);

        /// <summary>Popup text, the same in every engine; null for no popup.</summary>
        public string PopupText => Kind switch
        {
            FeedbackKind.Tagged => (Multiplier > 1 ? $"+{Points}  x{Multiplier}" : $"+{Points}") + Suffix,
            FeedbackKind.RushStopped => $"STOPPED!  +{Points}" + Suffix,
            FeedbackKind.Bonus => $"BONUS  +{Points}",
            FeedbackKind.ExtraLife => "+1 LIFE",
            FeedbackKind.Dodged => "DODGED!",
            FeedbackKind.PowerUp => Label,
            FeedbackKind.Saved => $"SAFE  +{Points}",
            FeedbackKind.Spooked => $"DON'T SHOOT HYRAXES  {Points}",
            FeedbackKind.Captured => "CAUGHT!",
            _ => null,
        };

        string Suffix => HasBonus ? "\n" + Label : "";
    }

    /// <summary>
    /// One play-through of a stage: the whole game simulation. Views call Update every
    /// frame, forward Fire and Reload, and draw RenderCamera, Actors and Props. The
    /// simulation runs in fixed 1/60 s steps, so a given stage, seed and input give the
    /// same run in every engine, which is also how a run moves between engines.
    /// </summary>
    public sealed class Run
    {
        public const float StepSeconds = 1f / 60f;
        public const float ShotRange = 200f;
        public const float MissFlashDistance = 25f;
        /// <summary>No new encounters this close to the end of the track.</summary>
        public const float EndQuietTime = 4f;

        // Encounter placement
        const float SpawnDistanceMin = 15f, SpawnDistanceMax = 23f, SpawnLateralRange = 7f;
        const float ThreatDelayMin = 0.2f, ThreatDelayMax = 0.55f;
        const float RockDropHeight = 9f;

        // Skill bonuses (each adds to the tag's base points before the combo multiplier)
        /// <summary>Tag a threat within this many seconds of it appearing: QUICK (+50%).</summary>
        public const float QuickDrawTime = 1.2f;
        /// <summary>Hit within this fraction of the hit shape's centre: BULLSEYE (+50%).</summary>
        public const float BullseyeAim = 0.4f;
        /// <summary>Stop a lunge (or rock) this far through: CLOSE CALL (+100%).</summary>
        public const float CloseCallProgress = 0.6f;
        /// <summary>Two tags within this many seconds: DOUBLE (+100%).</summary>
        public const float DoubleTagWindow = 0.6f;

        // Set pieces
        /// <summary>Stampede waves start at these fractions of the track.</summary>
        static readonly float[] StampedeAt = { 0.33f, 0.66f };
        /// <summary>Last stretch of the stage: more doubles, and a banner.</summary>
        public const float FinalStretchSeconds = 20f;
        const float PodFirstMin = 6f, PodFirstMax = 9f, PodIntervalMin = 7f, PodIntervalMax = 11f;
        /// <summary>The same sound file never starts twice within this many seconds.</summary>
        const float SoundRepeatGap = 0.12f;

        public StageDef Stage { get; }
        public Rail Rail { get; }
        public ScoreKeeper Score { get; }
        public IReadOnlyList<Actor> Actors => _actors;
        public IReadOnlyList<PropPlacement> Props { get; }
        /// <summary>Every input so far; enough to rebuild this exact run anywhere.</summary>
        public RunRecord Record { get; }
        /// <summary>1 = solo, 2 = co-op (each player has a crosshair and pellets; score and lives are shared).</summary>
        public int Players { get; }
        /// <summary>Round things ground predators path around: procedural boulders and big props.</summary>
        public IReadOnlyList<Obstacle> Obstacles => _obstacles;
        /// <summary>Shots fired since the last step, for the predators' near-miss sensors.</summary>
        internal IReadOnlyList<ShotTrace> RecentShots => _recentShots;

        /// <summary>Simulated seconds since the run started.</summary>
        public float Elapsed { get; private set; }
        /// <summary>Track progress, 0..1.</summary>
        public float Progress { get; private set; }
        /// <summary>Camera at the last simulation step (what shots and rushes use).</summary>
        public Pose Camera { get; private set; }
        public int StepCount { get; private set; }

        /// <summary>Raised when an actor enters play, so the view can create its model.</summary>
        public event Action<Actor> ActorSpawned;
        /// <summary>Raised when an actor leaves play, so the view can drop its model.</summary>
        public event Action<Actor> ActorRemoved;
        /// <summary>Hits, saves, spooks... for popups, particles and sounds.</summary>
        public event Action<Feedback> FeedbackRaised;
        /// <summary>Big banner text ("STAMPEDE!", "COMBO x4!"); the bool marks danger (red) vs. reward.</summary>
        public event Action<string, bool> Announced;
        /// <summary>A sound to play (animal calls, hits, set pieces). Input sounds are the view's.</summary>
        public event Action<SoundEvent> SoundPlayed;
        /// <summary>A particle burst to spawn.</summary>
        public event Action<EffectEvent> EffectSpawned;

        /// <summary>True in the last FinalStretchSeconds (views speed the music up).</summary>
        public bool InFinalStretch => _finalStretch;

        readonly Rng _rng;
        /// <summary>Cosmetic randomness (sound variants, pitch): never touches the gameplay generator.</summary>
        readonly Rng _fx;
        readonly Dictionary<string, float> _lastSound = new Dictionary<string, float>();
        readonly List<Actor> _actors = new List<Actor>();
        readonly List<(float time, Action action)> _scheduled = new List<(float, Action)>();
        readonly List<Obstacle> _obstacles = new List<Obstacle>();
        readonly List<ShotTrace> _recentShots = new List<ShotTrace>();
        readonly List<(Vec3 point, float time, Hyrax caller)> _alarms = new List<(Vec3, float, Hyrax)>();
        int _shooter;
        float _accumulator;
        float _nextEncounterTime;
        int _nextActorId = 1;
        bool _started;
        float _lastTagTime = -10f;
        float _nextPodTime;
        int _stampedes;
        bool _finalStretch;

        // Juice
        float _shake;
        float _fovKick;
        float _hitStopTime;
        float _hitStopScale = 1f;

        /// <param name="seed">Encounter seed; null uses the stage's own seed (same pattern every run).</param>
        /// <param name="highScores">Board to submit the final score to; null to skip.</param>
        /// <param name="players">1 for solo, 2 for local co-op.</param>
        public Run(StageDef stage, HighScores highScores = null, int? seed = null, Rail rail = null, int players = 1)
        {
            Stage = stage;
            Rail = rail ?? Rail.Default();
            Players = Math.Clamp(players, 1, 2);
            Score = new ScoreKeeper(stage, highScores, Players);
            int actualSeed = seed ?? stage.RngSeed;
            _rng = new Rng((ulong)actualSeed);
            _fx = new Rng((ulong)actualSeed * 31UL + 17UL);
            Score.RunEnded += results => Sound(results.Cleared ? "stage_clear" : "game_over", Vec3.Zero, 1f, false);
            int lives = Score.Lives;
            Score.LivesChanged += now =>
            {
                if (now < lives)
                    Sound("life_lost", Vec3.Zero, 1f, false);
                lives = now;
            };
            Record = new RunRecord(stage.Id, actualSeed, Players);
            Props = Scenery.Scatter(stage, Rail);
            foreach (var prop in Props)
                _obstacles.Add(new Obstacle(prop.Position, MathF.Max(prop.Scale.X, prop.Scale.Z) * 0.5f));
            Camera = CameraAt(0f);
            _nextEncounterTime = stage.FirstEncounterDelay;
            _nextPodTime = _rng.Range(PodFirstMin, PodFirstMax);
        }

        /// <summary>
        /// Rebuilds a run from its record (fast-forwarding every step and input) so it can
        /// continue live. Used when the player switches engines mid-run.
        /// </summary>
        public static Run Resume(RunRecord record, HighScores highScores)
        {
            var stage = Stages.ById(record.StageId) ?? Stages.Canyon;
            var run = new Run(stage, highScores, record.Seed, players: record.Players);
            run.Start();
            int input = 0;
            var inputs = record.Inputs;
            while (true)
            {
                while (input < inputs.Count && inputs[input].Step == run.StepCount)
                {
                    var e = inputs[input++];
                    if (e.Kind == RunRecord.InputKind.Fire)
                        run.Fire(e.Origin, e.Direction, e.Player);
                    else if (e.Kind == RunRecord.InputKind.Whistle)
                        run.UseWhistle();
                    else
                        run.Reload(e.Player);
                }
                if (run.StepCount >= record.Steps || !run.Score.RunActive)
                    break;
                run.Step(StepSeconds);
            }
            run._shake = 0f;
            run._fovKick = 0f;
            run._hitStopTime = 0f;
            return run;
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
            deltaSeconds = Math.Min(deltaSeconds, 0.25f);
            if (_hitStopTime > 0f)
            {
                _hitStopTime -= deltaSeconds;
                deltaSeconds *= _hitStopScale;
            }
            _shake = MathF.Max(0f, _shake - deltaSeconds * 2.2f);
            _fovKick = MathF.Max(0f, _fovKick - deltaSeconds * 1.6f);
            _accumulator += deltaSeconds;
            while (_accumulator >= StepSeconds && Score.RunActive)
            {
                _accumulator -= StepSeconds;
                Step(StepSeconds);
            }
        }

        /// <summary>Exactly one fixed step, for tests and replays.</summary>
        public void Step() => Step(StepSeconds);

        /// <summary>Fires a flash-pellet along a ray in core space, for player 0 or 1.</summary>
        public ShotOutcome Fire(Vec3 origin, Vec3 direction, int player = 0)
        {
            if (player < 0 || player >= Players || !Score.TryFire(player))
                return new ShotOutcome(false, false, origin);
            direction = direction.Normalized;
            Record.Add(new RunRecord.Input(StepCount, RunRecord.InputKind.Fire, origin, direction, player));
            _shooter = player;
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
            _recentShots.Add(new ShotTrace(origin, direction, StepCount, best));
            if (best == null)
            {
                Score.Miss();
                Vec3 missPoint = origin + direction * MissFlashDistance;
                Raise(FeedbackKind.Missed, missPoint, 0);
                Sound("miss", missPoint, 0.35f, false);
                return new ShotOutcome(true, false, missPoint);
            }
            Vec3 hitPoint = origin + direction * bestDistance;
            // How far off-centre: ray-to-centre distance over the shape's half width.
            HitShape shape = best.Hit;
            float halfWidth = shape.IsBox ? MathF.Min(shape.Size.X, shape.Size.Y) * 0.5f : shape.Radius;
            float aim = Vec3.Cross(best.HitCenter - origin, direction).Length / MathF.Max(halfWidth, 0.01f);
            best.OnShot(hitPoint, aim);
            if (best.Kind != ActorKind.Hyrax)
            {
                HitStop(0.05f, 0.1f);
                AddShake(0.06f);
            }
            return new ShotOutcome(true, true, hitPoint);
        }

        public void Reload(int player = 0)
        {
            if (player < 0 || player >= Players || !Score.RunActive || Score.ReloadingOf(player) || Score.AmmoOf(player) == ScoreKeeper.MaxAmmo)
                return;
            Record.Add(new RunRecord.Input(StepCount, RunRecord.InputKind.Reload, Vec3.Zero, Vec3.Zero, player));
            Score.StartReload(Elapsed, player);
        }

        /// <summary>
        /// Power-up from the inventory: the alarm whistle. Every hyrax in the open dives into
        /// its rocks (counts as saved) and every hunting predator bolts. False if none held.
        /// </summary>
        public bool UseWhistle()
        {
            if (!Score.TryUseWhistle())
                return false;
            Record.Add(new RunRecord.Input(StepCount, RunRecord.InputKind.Whistle, Vec3.Zero, Vec3.Zero));
            Announce("WHISTLE!", false);
            Sound("final_stretch", Vec3.Zero, 1f, false, 1.3f);
            AddShake(0.15f);
            foreach (var actor in _actors.ToArray())
            {
                if (actor is Hyrax hyrax && hyrax.IsVulnerable)
                    hyrax.GoSafe();
                else if (actor is Predator predator && predator.State == Predator.Mode.Stalking)
                    predator.Flee();
            }
            return true;
        }

        /// <summary>Gameplay dice roll (seeded, so replays and engine switches agree).</summary>
        internal bool Roll(float chance) => _rng.NextFloat() < chance;

        /// <summary>A hyrax gave an alarm call; neighbours within hearing pick it up for a second.</summary>
        internal void ReportAlarm(Vec3 point) => _alarms.Add((point, Elapsed, null));

        internal bool HeardAlarm(Vec3 ear, Hyrax listener)
        {
            foreach (var (point, time, _) in _alarms)
                if (Elapsed - time < 1f && (point - ear).Flat.LengthSquared > 0.01f && Hyrax.Hearing.Hears(ear, point))
                    return true;
            return false;
        }

        /// <summary>Obstacles for a predator's path: boulders and every other hyrax's refuge rocks.</summary>
        internal List<Obstacle> ObstaclesFor(Hyrax prey)
        {
            var list = new List<Obstacle>(_obstacles);
            foreach (var actor in _actors)
                if (actor is Hyrax h && h != prey && !h.Removed)
                    list.Add(new Obstacle(h.RefugePoint, Hyrax.RefugeRadius));
            return list;
        }

        // ---------------- Camera and juice ----------------

        /// <summary>Camera to draw this frame: between steps, plus shake.</summary>
        public Pose RenderCamera
        {
            get
            {
                float time = Elapsed + (Score.RunActive ? _accumulator : 0f);
                Pose pose = CameraAt(time);
                if (_shake <= 0f || !GameSettings.ScreenShake)
                    return pose;
                float amount = _shake * _shake * 0.35f;
                Vec3 offset = pose.Right * (MathF.Sin(time * 71f) + MathF.Sin(time * 37f)) * 0.5f * amount
                            + pose.Up * (MathF.Sin(time * 53f + 1.3f) + MathF.Sin(time * 29f)) * 0.5f * amount;
                return new Pose(pose.Position + offset, pose.Forward, pose.Up);
            }
        }

        /// <summary>Vertical field of view to draw this frame (widens during rushes).</summary>
        public float RenderFieldOfView => CameraRig.FieldOfView + 9f * _fovKick;

        internal void AddShake(float amount) => _shake = MathF.Min(1f, _shake + amount);
        internal void AddFovKick(float amount) => _fovKick = MathF.Min(1f, _fovKick + amount);

        /// <summary>Briefly slows time so a hit lands with weight. Doesn't change the simulation.</summary>
        internal void HitStop(float seconds, float timeScale)
        {
            _hitStopTime = MathF.Max(_hitStopTime, seconds);
            _hitStopScale = timeScale;
        }

        internal void Raise(FeedbackKind kind, Vec3 point, int points, string label = null) =>
            FeedbackRaised?.Invoke(new Feedback(kind, point, points, Score.Multiplier, label));

        internal void Announce(string text, bool danger) => Announced?.Invoke(text, danger);

        internal void Sound(string name, Vec3 point, float volume = 1f, bool positional = true, float pitch = 1f)
        {
            if (SoundPlayed == null)
                return; // nobody listening (tests, fast-forward): skip, and keep the variants in step
            if (_lastSound.TryGetValue(name, out float last) && Elapsed - last < SoundRepeatGap)
                return;
            _lastSound[name] = Elapsed;
            SoundPlayed.Invoke(new SoundEvent(name, point, volume, pitch * _fx.Range(0.94f, 1.06f), positional));
        }

        internal void Sound(string[] variants, Vec3 point, float volume = 1f, bool positional = true, float pitch = 1f) =>
            Sound(variants[_fx.Index(variants.Length)], point, volume, positional, pitch);

        internal string PickSpeciesCall(Species species) => SoundBank.SpeciesCall(species, _fx);

        internal void Effect(EffectKind kind, Vec3 point) => EffectSpawned?.Invoke(new EffectEvent(kind, point));

        /// <summary>
        /// Scores a tagged threat with its skill bonuses (quick draw, bullseye, close call,
        /// double), then the combo multiplier, and raises the feedback.
        /// </summary>
        internal int AwardTag(Actor actor, int basePoints, float aim, bool closeCall, Vec3 point, FeedbackKind kind)
        {
            int halves = 2; // base points in half-steps, so +50% bonuses stay whole numbers
            var labels = new List<string>(4);
            if (actor.TimeInPlay <= QuickDrawTime) { halves += 1; labels.Add("QUICK"); }
            if (aim <= BullseyeAim) { halves += 1; labels.Add("BULLSEYE"); }
            if (closeCall) { halves += 2; labels.Add("CLOSE CALL"); }
            if (Elapsed - _lastTagTime <= DoubleTagWindow) { halves += 2; labels.Add("DOUBLE"); }
            _lastTagTime = Elapsed;

            int multiplierBefore = Score.Multiplier;
            int points = Score.Tag(basePoints * halves / 2, _shooter);
            Raise(kind, point, points, labels.Count > 0 ? string.Join("  ", labels) : null);
            if (kind == FeedbackKind.RushStopped)
            {
                Sound("rush_stopped", point, 1f, false);
                Effect(EffectKind.RushBlast, point);
            }
            else
            {
                Sound(labels.Count > 0 ? "tag_bonus" : "tag", point, 0.9f, false);
                Effect(labels.Count > 0 ? EffectKind.BonusSparks : EffectKind.TagSparks, point);
            }
            if (actor.Species == Species.Eagle)
                Effect(EffectKind.Feathers, point);
            else if (actor.Kind == ActorKind.Rock)
                Effect(EffectKind.RockDebris, point);
            else if (actor.Species != Species.Snake && Vec3.Distance(actor.Position, Camera.Position) > 6f)
                Effect(EffectKind.DustPuff, actor.Position);
            if (labels.Count >= 2)
                HitStop(0.08f, 0.05f);
            if (Score.Multiplier > multiplierBefore)
                Sound("combo_up", point, 0.8f, false, 1f + 0.07f * (Score.Multiplier - 2));
            if (Score.Multiplier > multiplierBefore && Score.Multiplier >= 3)
                Announce($"COMBO x{Score.Multiplier}!", false);
            return points;
        }

        internal void CollectPickup(Pickup pickup, Vec3 point)
        {
            Effect(EffectKind.PodSparkle, point);
            switch (pickup.Reward)
            {
                case PickupKind.GoldenPod:
                    Score.RefillAmmo();
                    if (Score.GainLife())
                    {
                        Score.Tag(0, _shooter);
                        Raise(FeedbackKind.ExtraLife, point, 0);
                        Announce("EXTRA LIFE!", false);
                        Sound("extra_life", point, 1f, false);
                    }
                    else
                    {
                        Raise(FeedbackKind.Bonus, point, Score.Tag(SpeciesCatalog.PodPoints, _shooter));
                        Sound("pod_collect", point, 1f, false);
                    }
                    break;
                case PickupKind.Marula:
                    Raise(FeedbackKind.Bonus, point, Score.Tag(SpeciesCatalog.MarulaPoints, _shooter));
                    Announce("MARULA FEAST!", false);
                    Sound("pod_collect", point, 1f, false, 1.15f);
                    break;
                case PickupKind.WaterGourd:
                    Score.Tag(0, _shooter);
                    Score.RefillAmmo();
                    Score.StartBottomless(Elapsed, SpeciesCatalog.BottomlessSeconds);
                    Raise(FeedbackKind.PowerUp, point, 0, "BOTTOMLESS PELLETS!");
                    Announce("BOTTOMLESS PELLETS!", false);
                    Sound("pod_collect", point, 1f, false, 0.85f);
                    break;
                case PickupKind.Whistle:
                    Score.Tag(0, _shooter);
                    if (Score.AddWhistle())
                    {
                        Raise(FeedbackKind.PowerUp, point, 0, "+1 WHISTLE  (E / Y)");
                        Announce("WHISTLE STORED!", false);
                    }
                    else
                        Raise(FeedbackKind.Bonus, point, Score.Tag(SpeciesCatalog.PodPoints, _shooter));
                    Sound("extra_life", point, 1f, false, 1.2f);
                    break;
            }
            HitStop(0.1f, 0.05f);
            AddShake(0.1f);
        }

        Pose CameraAt(float time) =>
            CameraRig.FromRail(Rail.SampleRatio(Stage.DurationSec > 0f ? time / Stage.DurationSec : 1f));

        // ---------------- Simulation ----------------

        void Step(float dt)
        {
            StepCount++;
            Record.Steps = StepCount;
            Elapsed += dt;
            Progress = Ease.Clamp01(Elapsed / Stage.DurationSec);
            Camera = CameraAt(Elapsed);
            Score.Step(Elapsed);

            bool canSpawn = Elapsed < Stage.DurationSec - EndQuietTime;
            if (canSpawn && _stampedes < StampedeAt.Length && Progress >= StampedeAt[_stampedes])
                Stampede(3 + _stampedes++);
            if (!_finalStretch && Elapsed >= Stage.DurationSec - FinalStretchSeconds)
            {
                _finalStretch = true;
                Announce("FINAL STRETCH!", false);
                Sound("final_stretch", Vec3.Zero, 1f, false);
            }
            if (canSpawn && Elapsed >= _nextPodTime)
            {
                TossPod();
                _nextPodTime += _rng.Range(PodIntervalMin, PodIntervalMax);
            }

            if (Elapsed >= _nextEncounterTime && canSpawn)
            {
                SpawnEncounter(0f);
                float doubleChance = Stage.DoubleChanceStart + (Stage.DoubleChanceEnd - Stage.DoubleChanceStart) * Progress;
                if (_finalStretch)
                    doubleChance += 0.25f;
                if (_rng.NextFloat() < doubleChance)
                    SpawnEncounter(_rng.Range(0.3f, 0.7f));
                float pace = 1f + (Stage.EndIntervalScale - 1f) * Progress;
                _nextEncounterTime += _rng.Range(Stage.EncounterIntervalMin, Stage.EncounterIntervalMax) * pace;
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
                _actors[i].Tick(dt);
            _recentShots.Clear();
            _alarms.RemoveAll(a => Elapsed - a.time >= 1f);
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

        /// <summary>Set piece: several hyraxes pop up across the view at once, each with a threat.</summary>
        void Stampede(int count)
        {
            Announce("STAMPEDE!", true);
            Sound("stampede", Vec3.Zero, 1f, false);
            AddShake(0.2f);
            for (int i = 0; i < count; i++)
            {
                float lateral = -SpawnLateralRange + 2f * SpawnLateralRange * (i + 0.5f) / count;
                SpawnEncounter(i * 0.35f, lateral, forceThreat: true);
            }
            // A breather after the wave.
            _nextEncounterTime = MathF.Max(_nextEncounterTime, Elapsed + 1.6f + count * 0.3f);
        }

        /// <summary>
        /// A random reward arcing across the view from one side. Which one is a weighted
        /// roll: golden pod 35%, marula 25%, water gourd 25%, whistle 15%.
        /// </summary>
        void TossPod()
        {
            var reward = (PickupKind)Math.Max(0, _rng.Weighted(0.35f, 0.25f, 0.25f, 0.15f));
            Pose camera = Camera;
            Vec3 forward = camera.Forward.Flat.Normalized;
            Vec3 right = Vec3.Cross(Vec3.Up, forward);
            float side = _rng.NextFloat() < 0.5f ? -1f : 1f;
            Vec3 start = (camera.Position + forward * _rng.Range(13f, 17f) + right * side * _rng.Range(5f, 7f)).WithY(0.2f);
            Vec3 velocity = right * -side * _rng.Range(3.5f, 4.5f) + forward * 2.5f + Vec3.Up * _rng.Range(7f, 8f);
            Add(new Pickup(this, reward, start, velocity));
            Sound("pod_appear", start, 1f);
        }

        void SpawnEncounter(float extraDelay, float? lateral = null, bool forceThreat = false)
        {
            Pose camera = Camera;
            Vec3 forward = camera.Forward.Flat.Normalized;
            Vec3 right = Vec3.Cross(Vec3.Up, forward);
            float across = lateral ?? _rng.Range(-SpawnLateralRange, SpawnLateralRange);
            Vec3 spot = camera.Position
                + forward * _rng.Range(SpawnDistanceMin, SpawnDistanceMax)
                + right * across;
            spot = PushOutOfObstacles(spot.WithY(0f));

            var hyrax = new Hyrax(this, spot, (camera.Position.WithY(0f) - spot).Normalized,
                Stage.HyraxExposureTime + extraDelay, _rng.Range(0f, 6.28f));
            Add(hyrax);
            Score.HyraxSpawned();

            // Roll everything now so the pattern only depends on the seed.
            int threat = _rng.Weighted(Stage.EagleWeight, Stage.LeopardWeight * 5f, Stage.SnakeWeight, Stage.RockWeight);
            if (threat < 0)
            {
                if (!forceThreat)
                    return;
                threat = 1;
            }
            Vec3 side = right * (_rng.NextFloat() < 0.5f ? 1f : -1f);
            bool willRush = _rng.NextFloat() < Stage.RushChance;
            float delay = _rng.Range(ThreatDelayMin, ThreatDelayMax) + extraDelay;
            bool flock = threat == 0 && _rng.NextFloat() < Stage.FlockChance;
            Species species = threat switch
            {
                0 => Species.Eagle,
                1 => SpeciesCatalog.FourLeggedSpecies[_rng.Index(SpeciesCatalog.FourLeggedSpecies.Length)],
                2 => Species.Snake,
                _ => Species.FallingRock,
            };
            if (flock)
                _scheduled.Add((Elapsed + delay, () => SpawnFlock(hyrax, side)));
            else
                _scheduled.Add((Elapsed + delay, () => SpawnThreat(species, hyrax, side, willRush)));
        }

        /// <summary>Three smaller eagles that hunt together with flocking (boids) steering.</summary>
        void SpawnFlock(Hyrax prey, Vec3 side)
        {
            if (!Score.RunActive || prey.Removed || !prey.IsVulnerable)
                return;
            var flock = new Flock();
            var stats = SpeciesCatalog.FlockEagle;
            Vec3 back = (prey.Position - Camera.Position).Flat.Normalized;
            Vec3 center = prey.Position + side * stats.SpawnSideDistance + Vec3.Up * stats.SpawnHeight;
            Vec3[] offsets = { Vec3.Zero, back * 1.8f + side * 1.4f + Vec3.Up * 0.6f, back * -1.6f + side * 1.6f - Vec3.Up * 0.5f };
            foreach (var offset in offsets)
            {
                var bird = new Predator(this, Species.Eagle, center + offset, prey, false, stats, flock, SpeciesCatalog.FlockEagleScale);
                flock.Members.Add(bird);
                Add(bird);
            }
            Announce("EAGLE FLOCK!", true);
        }

        Vec3 PushOutOfObstacles(Vec3 spot)
        {
            foreach (var o in _obstacles)
            {
                Vec3 offset = (spot - o.Center).Flat;
                float clear = o.Radius + 1.6f; // room for the hyrax and its refuge
                if (offset.LengthSquared < clear * clear)
                    spot = o.Center + (offset.LengthSquared > 1e-4f ? offset.Normalized : Vec3.Right) * clear;
            }
            return spot;
        }

        /// <summary>
        /// Lines for the AI debug view: A* paths (cyan), vision cones (yellow), hearing
        /// ranges (green), flock links (pink) and dodges (red). Views draw them on top.
        /// </summary>
        public void CollectDebugLines(List<DebugLine> lines)
        {
            lines.Clear();
            foreach (var actor in _actors)
            {
                if (actor is Predator p && p.State == Predator.Mode.Stalking)
                {
                    Vec3 lift = Vec3.Up * 0.15f;
                    if (!p.Stats.Flies && p.Path.Path.Count > 1)
                    {
                        Vec3 previous = p.Position.WithY(0.15f);
                        for (int i = Math.Max(1, p.Path.Index); i < p.Path.Path.Count; i++)
                        {
                            lines.Add(new DebugLine(previous, p.Path.Path[i] + lift, DebugKind.Path));
                            previous = p.Path.Path[i] + lift;
                        }
                    }
                    DebugLine.Cone(lines, p.Position.WithY(MathF.Max(0.2f, p.Position.Y)), p.Facing, p.Vision);
                    if (p.Flock != null)
                        foreach (var other in p.Flock.Members)
                            if (other.Id > p.Id && other.State == Predator.Mode.Stalking &&
                                Vec3.Distance(other.Position, p.Position) <= Flock.NeighbourRadius)
                                lines.Add(new DebugLine(p.Position, other.Position, DebugKind.Flock));
                    if (p.Dodging)
                        lines.Add(new DebugLine(p.HitCenter, p.HitCenter + p.DodgeDirection * 2.5f, DebugKind.Evade));
                }
                else if (actor is Hyrax h && h.IsVulnerable)
                {
                    DebugLine.Circle(lines, h.Position.WithY(0.1f), Hyrax.Hearing.Radius, DebugKind.Hearing, 40);
                }
            }
            foreach (var o in _obstacles)
                if ((o.Center - Camera.Position).Flat.LengthSquared < 45f * 45f)
                    DebugLine.Circle(lines, o.Center.WithY(0.1f), o.Radius + Predator.WalkerRadius, DebugKind.Path, 12);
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
            // Procedural boulders close to the track: cover the ground predators must path around.
            for (float offset = 3f; offset < rail.Length; offset += 4.5f)
            {
                if (rng.NextFloat() > stage.BoulderDensity)
                    continue;
                Pose frame = rail.Sample(offset);
                float side = rng.NextFloat() < 0.5f ? -1f : 1f;
                float size = rng.Range(1.1f, 2.1f);
                var scale = new Vec3(size * rng.Range(0.9f, 1.3f), size * rng.Range(0.55f, 0.8f), size * rng.Range(0.9f, 1.3f));
                Vec3 position = (frame.Position + frame.Right * side * rng.Range(4f, 11f) + frame.Forward * rng.Range(-1.5f, 1.5f)).WithY(0f);
                props.Add(new PropPlacement(PropShape.Sphere, position, scale, rng.NextFloat() * MathF.PI * 2f));
            }
            return props;
        }
    }
}
