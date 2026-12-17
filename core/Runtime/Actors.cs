using System;

namespace HyraxDefender.Core
{
    /// <summary>
    /// Anything in play: a hyrax, a predator or a falling rock. The core moves and
    /// animates it; a view only copies these values onto its model every frame, so the
    /// animation is identical in every engine.
    /// </summary>
    public abstract class Actor
    {
        public int Id { get; internal set; }
        public Species Species { get; }
        public abstract ActorKind Kind { get; }
        public abstract HitShape Hit { get; }

        /// <summary>Gameplay position (what shots and catches use).</summary>
        public Vec3 Position { get; protected set; }
        /// <summary>Horizontal unit vector the actor faces.</summary>
        public Vec3 Facing { get; protected set; } = Vec3.Forward;

        // ---- Animation, for views only ----
        /// <summary>Uniform scale of the whole model (includes the hit punch).</summary>
        public float Scale => _baseScale * (1f + _punch);
        /// <summary>Extra height of the whole model: gallop bounce, hops.</summary>
        public float VisualOffsetY { get; protected set; }
        /// <summary>Nose-down tilt in radians (lunges, dives).</summary>
        public float Pitch { get; protected set; }
        /// <summary>Turn on top of Facing, in radians, clockwise seen from above (slither, spin, glances).</summary>
        public float YawOffset { get; protected set; }
        /// <summary>
        /// Hyrax only: 0 = out in the open, -1 = all the way back inside its rock crevice,
        /// above 0 = hopping. Rock hyraxes don't dig; they scurry back into cracks between rocks.
        /// </summary>
        public float BodyOffsetY { get; protected set; }
        /// <summary>Hyrax only, for views: how far the body has backed into its crevice, in metres.</summary>
        public float HideBack => MathF.Max(0f, -BodyOffsetY) * 1.25f;
        /// <summary>Hyrax only, for views: body height (hops go up; scurrying back stays on the ground).</summary>
        public float BodyLift => BodyOffsetY >= 0f ? BodyOffsetY : BodyOffsetY * 0.06f;
        /// <summary>Hyrax only: body scale (shrinks when captured).</summary>
        public float BodyScale { get; protected set; } = 1f;
        /// <summary>Rock: tumble angle. Eagle: wing-beat angle. Radians.</summary>
        public float Spin { get; protected set; }

        public bool HitEnabled { get; protected set; } = true;
        /// <summary>Set when the actor has left play. The view removes its model.</summary>
        public bool Removed { get; protected set; }

        protected readonly Run Run;
        protected float Age;
        protected float _baseScale = 1f;
        float _punch;

        protected Actor(Run run, Species species, Vec3 position)
        {
            Run = run;
            Species = species;
            Position = position;
        }

        internal void Tick(float dt)
        {
            Age += dt;
            _punch = MathF.Max(0f, _punch - dt * 3f);
            Step(dt);
        }

        protected abstract void Step(float dt);
        /// <param name="aim">How far off-centre the shot was: 0 dead centre, 1 at the edge of the hit shape.</param>
        internal abstract void OnShot(Vec3 hitPoint, float aim);

        /// <summary>Seconds since this actor entered play (quick-draw bonus).</summary>
        internal float TimeInPlay => Age;

        /// <summary>Quick swell when hit, so the impact reads.</summary>
        protected void PunchScale(float amount = 0.45f) => _punch = amount;

        protected void FaceToward(Vec3 target)
        {
            Vec3 flat = target.WithY(Position.Y) - Position;
            if (flat.LengthSquared > 0.0025f)
                Facing = flat.Normalized;
        }

        /// <summary>Hit-shape centre in core space.</summary>
        public Vec3 HitCenter => Position + Hit.Center;

        /// <summary>Distance along the ray to this actor's hit shape, or null if the ray misses.</summary>
        public float? Raycast(Vec3 origin, Vec3 direction)
        {
            HitShape hit = Hit;
            Vec3 center = HitCenter;
            if (!hit.IsBox)
            {
                Vec3 offset = origin - center;
                float b = Vec3.Dot(offset, direction);
                float c = offset.LengthSquared - hit.Radius * hit.Radius;
                if (c > 0f && b > 0f)
                    return null;
                float discriminant = b * b - c;
                if (discriminant < 0f)
                    return null;
                return Math.Max(-b - MathF.Sqrt(discriminant), 0f);
            }

            // Oriented box: x across, y up, z along the facing.
            Vec3 forward = Facing;
            Vec3 right = Vec3.Cross(Vec3.Up, forward);
            Vec3 local = origin - center;
            Vec3 o = new Vec3(Vec3.Dot(local, right), local.Y, Vec3.Dot(local, forward));
            Vec3 d = new Vec3(Vec3.Dot(direction, right), direction.Y, Vec3.Dot(direction, forward));
            Vec3 half = hit.Size * 0.5f;
            float tMin = 0f, tMax = float.MaxValue;
            if (!Slab(o.X, d.X, half.X, ref tMin, ref tMax) ||
                !Slab(o.Y, d.Y, half.Y, ref tMin, ref tMax) ||
                !Slab(o.Z, d.Z, half.Z, ref tMin, ref tMax))
                return null;
            return tMin;
        }

        static bool Slab(float origin, float direction, float half, ref float tMin, ref float tMax)
        {
            if (MathF.Abs(direction) < 1e-8f)
                return origin >= -half && origin <= half;
            float t1 = (-half - origin) / direction;
            float t2 = (half - origin) / direction;
            if (t1 > t2)
                (t1, t2) = (t2, t1);
            tMin = Math.Max(tMin, t1);
            tMax = Math.Min(tMax, t2);
            return tMin <= tMax;
        }
    }

    /// <summary>Tween over time, driven by the core's fixed step.</summary>
    internal sealed class Tween
    {
        readonly float _duration;
        readonly Action<float> _apply;
        readonly Action _done;
        float _elapsed;
        public bool Finished { get; private set; }

        public Tween(float duration, Action<float> apply, Action done = null)
        {
            _duration = duration; _apply = apply; _done = done;
        }

        public void Step(float dt)
        {
            if (Finished)
                return;
            _elapsed += dt;
            float t = Ease.Clamp01(_elapsed / _duration);
            _apply(t);
            if (t >= 1f)
            {
                Finished = true;
                _done?.Invoke();
            }
        }
    }

    /// <summary>
    /// A rock hyrax that pops out of its rock crevice to forage, then darts back to safety.
    /// Never shoot it: a stray flash-pellet spooks it and breaks the combo.
    /// Its behaviour is a finite state machine:
    ///   Emerging -> Foraging <-> Alarmed (a sentry: hears a predator, or a neighbour's alarm call)
    ///   Foraging/Alarmed -> Safe (time's up, or the whistle) | Caught | Spooked.
    /// </summary>
    public sealed class Hyrax : Actor
    {
        public override ActorKind Kind => ActorKind.Hyrax;
        public override HitShape Hit => SpeciesCatalog.HyraxHit;

        /// <summary>Raised once when the hyrax leaves play (escaped, captured or spooked).</summary>
        internal event Action Resolved;

        /// <summary>True while a threat is on its way to this hyrax (the view can show alarm).</summary>
        public bool Threatened { get; internal set; }
        /// <summary>0..1 share of the exposure time left; the view can show a timer ring.</summary>
        public float ExposureLeft => _gone ? 0f : Ease.Clamp01(1f - Age / _exposureTime);

        // ---- Face and head, for views only ----
        /// <summary>Head turn on top of the body, radians (glances around).</summary>
        public float HeadYaw { get; private set; }
        /// <summary>Head tilt, radians: positive = nose down (nibbling), negative = looking up.</summary>
        public float HeadPitch { get; private set; }
        /// <summary>1 = eyes open, 0 = shut (blinks).</summary>
        public float EyeOpen { get; private set; } = 1f;
        /// <summary>0..1 how far the mouth is open (calls and shrieks bare the tusks).</summary>
        public float MouthOpen { get; private set; }
        /// <summary>Head tilt to the side, radians (a curious, puppyish tilt).</summary>
        public float HeadRoll { get; private set; }
        /// <summary>0..1 how far the tongue sticks out (hyraxes love a good blep).</summary>
        public float TongueOut { get; private set; }
        /// <summary>Ear flick, radians; views tilt each ear by this, mirrored.</summary>
        public float EarFlick { get; private set; }
        /// <summary>
        /// Squash and stretch for the body: height scale (1 = rest). Views keep the volume
        /// by scaling width and depth by 1/sqrt(Squash). Purely cosmetic.
        /// </summary>
        public float Squash { get; private set; } = 1f;

        // ---- Look variety, for views only (the hit shape never changes) ----
        /// <summary>Overall size: pups are small, old chonks a touch bigger.</summary>
        public float LookSize { get; }
        /// <summary>Extra width and depth on top of LookSize (old ones are round loaves).</summary>
        public float LookGirth { get; }
        /// <summary>Head size relative to the body (pups have big heads).</summary>
        public float LookHead { get; }

        // ---- AI ----
        /// <summary>Sentry hearing: predators (and other hyraxes' alarm calls) inside this radius.</summary>
        public static readonly HearingSensor Hearing = new HearingSensor(13f);
        public StateMachine<Hyrax> Brain { get; }
        /// <summary>FSM state name, for the AI debug view.</summary>
        public string StateName => Brain.CurrentName;
        /// <summary>True in the Alarmed state: ears flat, head up, scanning (views use it).</summary>
        public bool Alert => Brain.Is(SAlarmed);

        static readonly State<Hyrax> SEmerging = new State<Hyrax>("Emerging", tick: (h, dt) => h.TickEmerging(dt));
        static readonly State<Hyrax> SForaging = new State<Hyrax>("Foraging", tick: (h, dt) => h.TickForaging(dt));
        static readonly State<Hyrax> SAlarmed = new State<Hyrax>("Alarmed", enter: h => h.EnterAlarmed(), tick: (h, dt) => h.TickAlarmed(dt));
        static readonly State<Hyrax> SSafe = new State<Hyrax>("Safe");
        static readonly State<Hyrax> SCaught = new State<Hyrax>("Caught");
        static readonly State<Hyrax> SSpooked = new State<Hyrax>("Spooked");

        readonly float _exposureTime;
        readonly float _glancePhase;
        float _quietFor;
        bool _gone, _called, _alarmed, _happy;
        float _callTime = -10f, _landTime = -1f;
        float _exitSquash = 1f;
        Tween _popTween, _exitTween;

        internal Hyrax(Run run, Vec3 position, Vec3 facing, float exposureTime, float glancePhase)
            : base(run, Species.Hyrax, position)
        {
            Facing = facing;
            _exposureTime = exposureTime;
            _glancePhase = glancePhase;
            // Like a real colony: mostly adults, some pups, the odd big old chonk.
            float pick = (glancePhase * 7.31f) % 1f;
            (LookSize, LookGirth, LookHead) = pick < 0.22f ? (0.72f, 1.05f, 1.25f)
                : pick > 0.86f ? (1.08f, 1.18f, 0.95f)
                : (0.94f + 0.1f * pick, 1f + 0.06f * pick, 1f);
            BodyOffsetY = -1f;
            _popTween = new Tween(0.16f, t => BodyOffsetY = -1f + Ease.BackOut(t));
            Brain = new StateMachine<Hyrax>(this);
            Brain.ChangeTo(SEmerging);
        }

        // ---------------- FSM states ----------------

        void TickEmerging(float dt)
        {
            if (_popTween == null)
                Brain.ChangeTo(SForaging);
        }

        void TickForaging(float dt)
        {
            if (HearsDanger())
                Brain.ChangeTo(SAlarmed);
            else
                CheckSafe();
        }

        void EnterAlarmed()
        {
            _quietFor = 0f;
            if (!_alarmed)
            {
                _alarmed = true;
                Call(SoundBank.HyraxAlarm, 0.9f);
                Run.ReportAlarm(Position); // neighbours hear it and go on alert too
            }
        }

        void TickAlarmed(float dt)
        {
            _quietFor = HearsDanger() ? 0f : _quietFor + dt;
            if (_quietFor > 1.5f)
                Brain.ChangeTo(SForaging); // false alarm: back to nibbling
            else
                CheckSafe();
        }

        /// <summary>Sensor check: a hunting predator, or a neighbour's alarm call, within hearing.</summary>
        bool HearsDanger()
        {
            if (Threatened)
                return true;
            foreach (var actor in Run.Actors)
                if (actor is Predator p && p.State == Predator.Mode.Stalking && Hearing.Hears(Position, p.Position))
                    return true;
            return Run.HeardAlarm(Position, this);
        }

        void CheckSafe()
        {
            if (Age >= _exposureTime)
                GoSafe();
        }

        public bool IsVulnerable => !_gone;

        /// <summary>Its refuge rocks sit just behind it (away from the camera); predators walk around them.</summary>
        public Vec3 RefugePoint => Position - Facing * 1.05f;
        public const float RefugeRadius = 0.85f;

        void Call(string[] sounds, float volume)
        {
            Run.Sound(sounds, Position + Vec3.Up * 0.6f, volume);
            _callTime = Age;
        }

        void AnimateFace()
        {
            // Mouth: opens with each call, so the tusks flash.
            float sinceCall = Age - _callTime;
            MouthOpen = sinceCall < 0.45f ? MathF.Sin(sinceCall / 0.45f * MathF.PI) : 0f;
            // Blink every few seconds (each hyrax on its own rhythm).
            float blink = (Age * 0.45f + _glancePhase) % 1f;
            EyeOpen = blink < 0.04f ? 0.1f : 1f;
            // Ears: a quick flick now and then; perked and twitchy when in danger.
            float flick = (Age * 0.6f + _glancePhase * 0.37f) % 1f;
            EarFlick = flick < 0.07f ? MathF.Sin(flick / 0.07f * MathF.PI * 2f) * 0.3f : 0f;
            if (Alert)
                EarFlick = -0.55f + MathF.Sin(Age * 30f) * 0.06f; // ears pinned flat: scared
            // Now and then a silly blep: the tongue pokes out and slides back in.
            float blep = (Age * 0.3f + _glancePhase * 0.53f) % 1f;
            TongueOut = !Alert && blep < 0.18f ? MathF.Sin(blep / 0.18f * MathF.PI) : 0f;
            if (TongueOut > 0f)
                MouthOpen = MathF.Max(MouthOpen, 0.18f * TongueOut);
            // Default look: a bit sleepy and unimpressed, eyes half under the brows.
            EyeOpen *= 0.8f;
            if (_happy)
            {
                EyeOpen = 0.3f; // smug, satisfied squint
                HeadRoll = 0.2f;
                TongueOut = 1f;
                MouthOpen = MathF.Max(MouthOpen, 0.2f);
            }
            if (_gone)
                return;
            float tilt = MathF.Sin(Age * 0.8f + _glancePhase * 1.7f);
            // Curious tilt, plus a derpy lean whenever the tongue is out.
            HeadRoll = _happy ? 0.2f : Alert ? 0f : tilt * tilt * tilt * 0.32f + 0.22f * TongueOut;
            if (Alert)
                EyeOpen = 1.2f; // wide-eyed
            // Now and then a big, silly yawn that shows off the tusks.
            float yawn = (Age * 0.2f + _glancePhase * 0.31f) % 1f;
            if (!Alert && yawn < 0.14f)
            {
                float y = MathF.Sin(yawn / 0.14f * MathF.PI);
                MouthOpen = MathF.Max(MouthOpen, y);
                EyeOpen = 1f - 0.85f * y;
                HeadRoll *= 1f - y;
                HeadYaw = 0f;
                HeadPitch = -0.4f * y;
                return;
            }
            if (Alert)
            {
                // Alert: head up, scanning fast.
                HeadYaw = MathF.Sin(Age * 5.5f + _glancePhase) * 0.7f;
                HeadPitch = -0.3f + MathF.Sin(Age * 9f) * 0.05f;
            }
            else
            {
                // Foraging: slow looks around and quick nibbles.
                HeadYaw = MathF.Sin(Age * 1.7f + _glancePhase) * 0.55f;
                float nibble = MathF.Max(0f, MathF.Sin(Age * 2.6f + _glancePhase * 2f));
                HeadPitch = nibble * nibble * nibble * nibble * 0.45f - 0.05f;
            }
        }

        protected override void Step(float dt)
        {
            if (!_called)
            {
                _called = true;
                Call(SoundBank.HyraxCalls, 0.75f);
                Run.Effect(EffectKind.BurrowDirt, Position);
            }
            if (!_gone)
                Brain.Tick(dt);
            AnimateFace();
            if (_popTween != null)
            {
                _popTween.Step(dt);
                if (_popTween.Finished)
                {
                    _popTween = null;
                    _landTime = Age;
                }
            }
            AnimateSquash();
            if (!_gone && _popTween == null)
            {
                // Alive and foraging: breathe, glance around, look nervous when hunted.
                float speed = Alert ? 3.2f : 1.4f;
                YawOffset = MathF.Sin(Age * speed + _glancePhase) * (Alert ? 0.3f : 0.18f);
                BodyOffsetY = MathF.Abs(MathF.Sin(Age * (Alert ? 14f : 6f))) * (Alert ? 0.06f : 0.03f);
            }
            _exitTween?.Step(dt);
        }

        /// <summary>Darts back into its rocks, safe (time's up, or the team blew the whistle).</summary>
        internal void GoSafe()
        {
            if (Resolve())
            {
                Brain.ChangeTo(SSafe);
                int points = Run.Score.HyraxSaved();
                Run.Raise(FeedbackKind.Saved, Position + Vec3.Up * 1.2f, points);
                Call(SoundBank.HyraxHappy, 0.8f);
                Run.Effect(EffectKind.SavedSparkles, Position + Vec3.Up * 0.8f);
                Run.Effect(EffectKind.BurrowDirt, Position);
                HeadPitch = -0.2f;
                _happy = true;
                // A happy little hop (stretched tall), then a squishy dive into the burrow.
                float from = BodyOffsetY;
                _exitTween = new Tween(0.42f, t =>
                {
                    float hop = 4f * t * (1f - t) * 0.6f;
                    BodyOffsetY = from + (-1f - from) * (t * t * t) + hop;
                    _exitSquash = 1f + 0.3f * MathF.Sin(t * MathF.PI) - 0.25f * MathF.Max(0f, 1f - t * 6f);
                }, () => Removed = true);
            }
        }

        internal void Capture()
        {
            if (!Resolve())
                return;
            Brain.ChangeTo(SCaught);
            Run.Score.HyraxCaptured();
            Run.Raise(FeedbackKind.Captured, Position + Vec3.Up * 1.2f, 0);
            Call(SoundBank.HyraxScream, 1f);
            Run.Effect(EffectKind.CaptureDust, Position + Vec3.Up * 0.4f);
            _popTween = null;
            _exitTween = new Tween(0.25f, t =>
            {
                BodyScale = 1f + (0.01f - 1f) * t;
                YawOffset += 0.6f;
                _exitSquash = 1f + 0.6f * t; // yanked away, stretched like taffy
            }, () => Removed = true);
        }

        internal override void OnShot(Vec3 hitPoint, float aim)
        {
            if (!Resolve())
                return;
            Brain.ChangeTo(SSpooked);
            int points = Run.Score.HyraxSpooked();
            Run.Raise(FeedbackKind.Spooked, Position + Vec3.Up * 1.2f, points);
            Call(SoundBank.HyraxSnort, 1f);
            Run.Effect(EffectKind.SpookPuff, Position + Vec3.Up * 0.7f);
            PunchScale(0.3f);
            _popTween = null;
            float from = BodyOffsetY;
            _exitTween = new Tween(0.3f, t =>
            {
                YawOffset = MathF.Sin(t * 40f) * 0.5f * (1f - t);
                BodyOffsetY = from + (-1f - from) * t * t;
                _exitSquash = 0.62f + 0.38f * t; // flattened by the fright, then gone
            }, () => Removed = true);
        }

        void AnimateSquash()
        {
            if (_gone)
            {
                Squash = _exitSquash;
                return;
            }
            if (_popTween != null)
            {
                // Shooting up out of the hole: long and thin.
                Squash = 1f + 0.35f * MathF.Sin(Ease.Clamp01(Age / 0.16f) * MathF.PI);
                return;
            }
            // Landing wobble like jelly, then gentle breathing.
            float sinceLand = _landTime < 0f ? 10f : Age - _landTime;
            float wobble = -0.24f * MathF.Exp(-7f * sinceLand) * MathF.Cos(sinceLand * 22f);
            float breathe = 0.025f * MathF.Sin(Age * 3.2f + _glancePhase);
            float shiver = Alert ? 0.04f * MathF.Sin(Age * 47f) : 0f;
            float yawn = (Age * 0.2f + _glancePhase * 0.31f) % 1f;
            float stretch = !Alert && yawn < 0.14f ? 0.1f * MathF.Sin(yawn / 0.14f * MathF.PI) : 0f;
            Squash = 1f + wobble + breathe + shiver + stretch;
        }

        bool Resolve()
        {
            if (_gone)
                return false;
            _gone = true;
            HitEnabled = false;
            Resolved?.Invoke();
            return true;
        }
    }

    /// <summary>
    /// A predator that hunts a hyrax. Its decisions come from a behaviour tree, fed by its
    /// sensors (vision cone, near-miss feel); ground predators walk an A* path around rocks,
    /// birds in a flock steer with boids rules. Tag it and it flees. Some break off and rush
    /// the screen instead: tag them before RushTimeLimit runs out or the team loses a life.
    /// </summary>
    public sealed class Predator : Actor
    {
        public enum Mode { Stalking, Rushing, Fleeing }

        const float CatchDistance = 0.5f;
        const float RepathInterval = 0.5f;
        const float DodgeTime = 0.38f, DodgeCooldown = 1.1f;
        public const float WalkerRadius = 0.45f;

        public override ActorKind Kind => ActorKind.Predator;
        public override HitShape Hit => Stats.Hit;
        public PredatorStats Stats { get; }
        public Mode State { get; private set; } = Mode.Stalking;
        public bool WillRush { get; }
        /// <summary>0..1 progress of a rush toward the screen (for a growing warning).</summary>
        public float RushProgress { get; private set; }

        // ---- AI, readable by views for the debug overlay ----
        /// <summary>Behaviour tree leaf that ran last step ("Chase", "Dodge", "Search"...).</summary>
        public string Brain { get; private set; } = "Spawn";
        /// <summary>Current velocity (boids use their neighbours' velocities).</summary>
        public Vec3 Velocity { get; private set; }
        /// <summary>The A* path a ground predator is following.</summary>
        public PathFollower Path { get; } = new PathFollower();
        public VisionSensor Vision { get; } = new VisionSensor(26f, 65f);
        /// <summary>The flock this bird hunts with, or null.</summary>
        public Flock Flock { get; }
        public bool Dodging => _dodgeLeft > 0f;
        public Vec3 DodgeDirection { get; private set; }
        public Hyrax Prey => _prey;

        static readonly Action<Predator, string> Mark = (p, leaf) => p.Brain = leaf;
        /// <summary>
        /// The decision tree, shared by every predator (checked top to bottom each step):
        ///   Evade    - a pellet just whizzed past: dodge sideways (if the dice say so)
        ///   Give up  - the prey is safe in its rocks: retreat
        ///   Rush     - close enough and bold: lunge at the players
        ///   Chase    - prey in sight: path-follow (ground) or flock/seek (birds) to it
        ///   Search   - lost sight: go to where it was last seen
        /// </summary>
        static readonly BtNode<Predator> Tree = new BtSelector<Predator>("Root",
            new BtSequence<Predator>("Evade",
                new BtCondition<Predator>("Near miss?", p => p.SenseNearMiss()),
                new BtAction<Predator>("Dodge", (p, dt) => p.Dodge(dt), Mark)),
            new BtSequence<Predator>("Give up",
                new BtCondition<Predator>("Prey safe?", p => p._prey.Removed || !p._prey.IsVulnerable),
                new BtAction<Predator>("Retreat", (p, dt) => { p.Flee(); return BtStatus.Success; }, Mark)),
            new BtSequence<Predator>("Rush",
                new BtCondition<Predator>("Close and bold?", p => p.WillRush && p.DistanceToStrike <= p._rushTriggerDistance),
                new BtAction<Predator>("Rush", (p, dt) => { p.StartRush(); return BtStatus.Success; }, Mark)),
            new BtSequence<Predator>("Chase",
                new BtCondition<Predator>("Sees prey?", p => p.SeesPrey()),
                new BtAction<Predator>("Chase", (p, dt) => p.Chase(dt), Mark)),
            new BtAction<Predator>("Search", (p, dt) => p.Search(dt), Mark));

        readonly Hyrax _prey;
        readonly float _rushTriggerDistance;
        readonly float _fullScale;
        Vec3 _rushFrom, _lastSeen;
        float _rushElapsed, _gait, _repathIn, _dodgeLeft, _dodgeCooldown;
        bool _called;
        Tween _fleeTween;

        internal Predator(Run run, Species species, Vec3 position, Hyrax prey, bool willRush,
            PredatorStats stats = null, Flock flock = null, float scale = 1f)
            : base(run, species, position)
        {
            Stats = stats ?? SpeciesCatalog.Predator(species);
            Flock = flock;
            _fullScale = scale;
            _prey = prey;
            WillRush = willRush && Stats.CanRush;
            // Rushers break off halfway to their prey.
            _rushTriggerDistance = Vec3.Distance(position, StrikePoint) * 0.5f;
            _lastSeen = prey.Position;
            FaceToward(StrikePoint);
            prey.Resolved += OnPreyResolved;
            prey.Threatened = true;
            // Pop in instead of appearing at full size.
            _baseScale = 0.2f * scale;
        }

        Vec3 StrikePoint => _prey.Position + Vec3.Up * Stats.StrikeHeight;
        float DistanceToStrike => Vec3.Distance(Position, StrikePoint);

        protected override void Step(float dt)
        {
            if (!_called)
            {
                _called = true;
                Run.Sound(Run.PickSpeciesCall(Species), Position, Flock != null ? 0.55f : 0.8f);
                if (!Stats.Flies)
                    Run.Effect(EffectKind.DustPuff, Position);
            }
            if (State != Mode.Fleeing && _baseScale < _fullScale)
                _baseScale = MathF.Min(_fullScale, _baseScale + dt * 6f);
            _dodgeCooldown = MathF.Max(0f, _dodgeCooldown - dt);
            switch (State)
            {
                case Mode.Stalking: Tree.Tick(this, dt); break;
                case Mode.Rushing: Rush(dt); break;
                case Mode.Fleeing: _fleeTween?.Step(dt); break;
            }
            Animate(dt);
        }

        // ---------------- Sensors ----------------

        bool SeesPrey()
        {
            if (!Vision.CanSee(Position, Facing, _prey.Position))
                return false;
            _lastSeen = _prey.Position;
            return true;
        }

        /// <summary>True while dodging, or when a pellet just passed close by and the dice say evade.</summary>
        bool SenseNearMiss()
        {
            if (_dodgeLeft > 0f)
                return true;
            if (_dodgeCooldown > 0f || Stats.Flies && Flock == null)
                return false; // lone eagles are committed to the dive
            float margin = (Hit.IsBox ? MathF.Max(Hit.Size.X, Hit.Size.Y) : Hit.Radius * 2f) + 0.9f;
            foreach (var shot in Run.RecentShots)
            {
                if (shot.Hit == this || !NearMissSensor.Felt(shot, HitCenter, margin))
                    continue;
                if (!Run.Roll(Run.Stage.EvadeChance))
                {
                    _dodgeCooldown = DodgeCooldown; // brave this time
                    return false;
                }
                Vec3 across = Vec3.Cross(Vec3.Up, shot.Direction.Flat.Normalized);
                // Jump away from the side the pellet passed on.
                Vec3 closest = shot.Origin + shot.Direction * Vec3.Dot(HitCenter - shot.Origin, shot.Direction);
                float side = Vec3.Dot(HitCenter - closest, across) >= 0f ? 1f : -1f;
                DodgeDirection = across * side;
                _dodgeLeft = DodgeTime;
                Run.Raise(FeedbackKind.Dodged, HitCenter + Vec3.Up * 0.8f, 0);
                Run.Sound("miss", Position, 0.5f, true, 1.4f);
                return true;
            }
            return false;
        }

        // ---------------- Behaviour tree actions ----------------

        BtStatus Dodge(float dt)
        {
            _dodgeLeft -= dt;
            Position += DodgeDirection * Stats.Speed * 1.8f * dt;
            Velocity = DodgeDirection * Stats.Speed * 1.8f;
            VisualOffsetY = MathF.Sin(Ease.Clamp01(1f - _dodgeLeft / DodgeTime) * MathF.PI) * 0.6f;
            if (_dodgeLeft > 0f)
                return BtStatus.Running;
            _dodgeCooldown = DodgeCooldown;
            _repathIn = 0f; // the old path is stale now
            return BtStatus.Success;
        }

        BtStatus Chase(float dt)
        {
            Vec3 goal = StrikePoint;
            Vec3 before = Position;
            if (Stats.Flies)
                Fly(goal, dt);
            else
                Walk(goal, dt);
            Velocity = (Position - before) / dt;
            if (Vec3.Distance(Position, goal) <= CatchDistance)
            {
                _prey.Capture();
                Flee();
            }
            return BtStatus.Running;
        }

        BtStatus Search(float dt)
        {
            // Head to where the prey was last seen, sniffing around (turning) on the way.
            Vec3 target = _lastSeen + Vec3.Up * Stats.StrikeHeight;
            Position = Vec3.MoveToward(Position, target, Stats.Speed * 0.6f * dt);
            Facing = new Vec3(MathF.Sin(Age * 3f), 0f, MathF.Cos(Age * 3f)) * 0.5f + (target - Position).Flat.Normalized;
            Facing = Facing.Normalized;
            return BtStatus.Running;
        }

        /// <summary>Ground predators: A* around rocks and refuges, then follow the path.</summary>
        void Walk(Vec3 goal, float dt)
        {
            _repathIn -= dt;
            if (_repathIn <= 0f || Path.Done)
            {
                _repathIn = RepathInterval;
                Path.SetPath(NavGrid.FindPath(Position, goal, Run.ObstaclesFor(_prey), WalkerRadius));
            }
            Vec3 next = Path.Follow(Position, Stats.Speed, dt, Position.Y);
            // Ease the height toward the strike point (snakes rear up, cats crouch).
            float y = Position.Y + (goal.Y - Position.Y) * MathF.Min(1f, dt * 3f);
            Position = next.WithY(y);
            FaceToward(Path.CurrentTarget(goal));
        }

        /// <summary>Birds: a lone eagle seeks straight in; a flock member steers with the boids rules.</summary>
        void Fly(Vec3 goal, float dt)
        {
            float distance = Vec3.Distance(Position, goal);
            if (Flock == null || distance < 3.5f)
            {
                // Seek (and arrive): the final dive is straight in.
                Position = Vec3.MoveToward(Position, goal, Stats.Speed * dt);
                FaceToward(goal);
                return;
            }
            Vec3 steer = Flock.Steer(this, goal, Stats.Speed);
            Vec3 velocity = Velocity + steer * (3f * dt);
            if (velocity.Length > Stats.Speed)
                velocity = velocity.Normalized * Stats.Speed;
            Position += velocity * dt;
            if (velocity.Flat.LengthSquared > 0.01f)
                Facing = velocity.Flat.Normalized;
        }

        void Animate(float dt)
        {
            if (State == Mode.Fleeing)
                return;
            float pace = State == Mode.Rushing ? 2.2f : Dodging ? 2f : 1f;
            _gait += dt * Stats.Speed * 2.4f * pace;
            switch (Species)
            {
                case Species.Eagle:
                    Spin = MathF.Sin(_gait * 2.2f) * 0.6f; // wing beat
                    VisualOffsetY = MathF.Sin(_gait * 2.2f + 1f) * 0.15f;
                    Pitch = 0.35f; // diving
                    break;
                case Species.Snake:
                    YawOffset = MathF.Sin(_gait * 1.6f) * 0.35f;
                    Pitch = State == Mode.Rushing ? -0.25f : 0f; // rears up to strike
                    break;
                default:
                    if (!Dodging)
                        VisualOffsetY = MathF.Abs(MathF.Sin(_gait)) * 0.18f; // gallop
                    Pitch = (State == Mode.Rushing ? 0.22f : 0.05f) + MathF.Sin(_gait * 2f) * 0.05f;
                    break;
            }
        }

        internal override void OnShot(Vec3 hitPoint, float aim)
        {
            if (State == Mode.Fleeing)
                return;
            bool rushing = State == Mode.Rushing;
            Run.AwardTag(this, rushing ? Stats.RushPoints : Stats.Points, aim,
                closeCall: rushing && RushProgress >= Run.CloseCallProgress, hitPoint,
                rushing ? FeedbackKind.RushStopped : FeedbackKind.Tagged);
            PunchScale();
            Flee();
        }

        void StartRush()
        {
            State = Mode.Rushing;
            _rushFrom = Position;
            _rushElapsed = 0f;
            _prey.Resolved -= OnPreyResolved;
            _prey.Threatened = false;
            Run.Score.NotifyRush();
            Run.Sound(Species == Species.Snake ? "snake_hiss" : Species == Species.Elephant ? "elephant_trumpet" : "roar",
                Position, 1f, false, Species == Species.Snake ? 1.2f : 1f);
            Run.AddShake(0.25f);
            Run.AddFovKick(1f);
        }

        void Rush(float dt)
        {
            Brain = "Rush";
            _rushElapsed += dt;
            float t = Ease.Clamp01(_rushElapsed / Stats.RushTimeLimit);
            RushProgress = t;
            Pose camera = Run.Camera;
            Vec3 goal = camera.Position + camera.Forward * 1.5f + Vec3.Down * 0.4f;
            FaceToward(goal);
            // Ease in so the lunge accelerates toward the screen.
            Position = Vec3.Lerp(_rushFrom, goal, t * t);
            if (t >= 1f)
            {
                Run.Score.TakeDamage();
                Run.Raise(FeedbackKind.Damage, camera.Position + camera.Forward * 2f, 0);
                Run.AddShake(0.9f);
                Run.HitStop(0.12f, 0.15f);
                Removed = true;
            }
        }

        /// <summary>Runs off (tagged, prey gone, or scared by the whistle).</summary>
        internal void Flee()
        {
            if (State == Mode.Fleeing)
                return;
            State = Mode.Fleeing;
            Brain = "Flee";
            HitEnabled = false;
            _prey.Resolved -= OnPreyResolved;
            _prey.Threatened = false;
            Vec3 away = (Position - Run.Camera.Position).Flat.Normalized * 6f;
            if (Stats.Flies)
                away += Vec3.Up * 6f;
            Vec3 from = Position, to = Position + away;
            float startYaw = YawOffset, startScale = _baseScale;
            _fleeTween = new Tween(0.45f, t =>
            {
                Position = Vec3.Lerp(from, to, t);
                VisualOffsetY = 4f * t * (1f - t) * 1.2f; // startled leap
                YawOffset = startYaw + t * t * 9f;        // spin away
                Pitch = -0.3f * (1f - t);
                _baseScale = startScale * (1f + (0.05f - 1f) * t * t);
            }, () => Removed = true);
        }

        void OnPreyResolved()
        {
            // The hyrax escaped or was taken by something else; nothing left to hunt.
            if (State == Mode.Stalking)
                Flee();
        }
    }

    /// <summary>A loose rock tumbling toward a hyrax. Shoot it apart before it lands.</summary>
    public sealed class FallingRock : Actor
    {
        const float ImpactRadius = 1.2f;
        const float GroundHeight = 0.5f;

        public override ActorKind Kind => ActorKind.Rock;
        public override HitShape Hit => SpeciesCatalog.RockHit;

        /// <summary>Where the rock will land; views mark it on the ground.</summary>
        public Vec3 TargetPoint { get; }
        /// <summary>0 at the drop height, 1 on impact (for a tightening ground marker).</summary>
        public float FallProgress { get; private set; }

        readonly Hyrax _prey;
        readonly float _startHeight;
        float _fallSpeed;
        bool _done, _whistled;
        Tween _breakTween;

        internal FallingRock(Run run, Vec3 position, Hyrax prey) : base(run, Species.FallingRock, position)
        {
            _prey = prey;
            prey.Threatened = true;
            _startHeight = position.Y;
            TargetPoint = position.WithY(0f);
        }

        protected override void Step(float dt)
        {
            if (_done)
            {
                _breakTween?.Step(dt);
                return;
            }
            if (!_whistled)
            {
                _whistled = true;
                Run.Sound("rock_fall", Position, 0.7f);
            }
            _fallSpeed += SpeciesCatalog.RockFallAcceleration * dt;
            Position = Position.WithY(Position.Y - _fallSpeed * dt);
            FallProgress = Ease.Clamp01((_startHeight - Position.Y) / (_startHeight - GroundHeight));
            Spin += dt * 5f;
            if (Position.Y <= GroundHeight)
                Land();
        }

        internal override void OnShot(Vec3 hitPoint, float aim)
        {
            if (_done)
                return;
            Run.AwardTag(this, SpeciesCatalog.RockPoints, aim, closeCall: FallProgress >= Run.CloseCallProgress, hitPoint, FeedbackKind.Tagged);
            PunchScale(0.6f);
            BreakApart(0.18f);
        }

        void Land()
        {
            if (!_prey.Removed && _prey.IsVulnerable && (_prey.Position - Position).Flat.Length <= ImpactRadius)
                _prey.Capture();
            Run.Raise(FeedbackKind.RockLanded, Position, 0);
            Run.Sound("rock_crash", Position, 1f);
            Run.Effect(EffectKind.RockDebris, Position);
            Run.Effect(EffectKind.DustPuff, Position.WithY(0.2f));
            Run.AddShake(0.12f);
            BreakApart(0.12f);
        }

        void BreakApart(float duration)
        {
            _done = true;
            HitEnabled = false;
            _prey.Threatened = false;
            _breakTween = new Tween(duration, t => _baseScale = 1f + (0.01f - 1f) * t, () => Removed = true);
        }
    }

    /// <summary>
    /// A random reward tossed across the view: golden pod (life), marula fruit (points),
    /// water gourd (bottomless ammo) or alarm whistle (power-up for the inventory).
    /// Shoot it to collect. Which one appears is rolled with weighted probabilities.
    /// </summary>
    public sealed class Pickup : Actor
    {
        const float Gravity = 6f;

        public override ActorKind Kind => ActorKind.Bonus;
        public override HitShape Hit => SpeciesCatalog.PodHit;
        public PickupKind Reward { get; }

        readonly Vec3 _start, _velocity;
        bool _done;
        Tween _popTween;

        internal Pickup(Run run, PickupKind reward, Vec3 start, Vec3 velocity) : base(run, SpeciesCatalog.ToSpecies(reward), start)
        {
            Reward = reward;
            _start = start;
            _velocity = velocity;
            Facing = velocity.Flat.LengthSquared > 0.0001f ? velocity.Flat.Normalized : Vec3.Forward;
        }

        protected override void Step(float dt)
        {
            if (_done)
            {
                _popTween?.Step(dt);
                return;
            }
            Position = _start + _velocity * Age + Vec3.Up * (-0.5f * Gravity * Age * Age);
            YawOffset += dt * 7f;
            Pitch = MathF.Sin(Age * 6f) * 0.5f;
            VisualOffsetY = 0f;
            if (Age > 0.5f && Position.Y < -0.6f)
                Removed = true;
        }

        internal override void OnShot(Vec3 hitPoint, float aim)
        {
            if (_done)
                return;
            _done = true;
            HitEnabled = false;
            Run.CollectPickup(this, hitPoint);
            PunchScale(0.9f);
            _popTween = new Tween(0.22f, t => _baseScale = 1f + 0.8f * t - 1.79f * t * t, () => Removed = true);
        }
    }
}
