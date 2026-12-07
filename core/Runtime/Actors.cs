using System;

namespace HyraxDefender.Core
{
    /// <summary>
    /// Anything in play: a hyrax, a predator or a falling rock. The core moves and
    /// animates it; a view only copies these values onto its model every frame.
    /// </summary>
    public abstract class Actor
    {
        public int Id { get; internal set; }
        public Species Species { get; }
        public abstract ActorKind Kind { get; }
        public abstract HitShape Hit { get; }

        public Vec3 Position { get; protected set; }
        /// <summary>Horizontal unit vector the actor faces.</summary>
        public Vec3 Facing { get; protected set; } = Vec3.Forward;
        /// <summary>Uniform scale of the whole actor.</summary>
        public float Scale { get; protected set; } = 1f;
        /// <summary>Hyrax only: height of the body above or below its burrow.</summary>
        public float BodyOffsetY { get; protected set; }
        /// <summary>Hyrax only: body scale (shrinks when captured).</summary>
        public float BodyScale { get; protected set; } = 1f;
        /// <summary>Rock only: tumble angle around the local x axis, in radians.</summary>
        public float Spin { get; protected set; }
        /// <summary>Shown above threats so they stand out; off once the threat is dealt with.</summary>
        public bool ShowsThreatMarker => Kind != ActorKind.Hyrax && HitEnabled;

        public bool HitEnabled { get; protected set; } = true;
        /// <summary>Set when the actor has left play. The view removes its model.</summary>
        public bool Removed { get; protected set; }

        protected readonly Run Run;

        protected Actor(Run run, Species species, Vec3 position)
        {
            Run = run;
            Species = species;
            Position = position;
        }

        internal abstract void Step(float dt);
        internal abstract void OnShot();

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

    /// <summary>Linear tween over time, driven by the core's fixed step.</summary>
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
    /// A rock hyrax that pops out to forage, then darts back to safety.
    /// Never shoot it: a stray flash-pellet spooks it and breaks the combo.
    /// </summary>
    public sealed class Hyrax : Actor
    {
        public override ActorKind Kind => ActorKind.Hyrax;
        public override HitShape Hit => SpeciesCatalog.HyraxHit;

        /// <summary>Raised once when the hyrax leaves play (escaped, captured or spooked).</summary>
        internal event Action Resolved;

        readonly float _exposureTime;
        float _age;
        bool _gone;
        Tween _popTween, _exitTween;

        internal Hyrax(Run run, Vec3 position, Vec3 facing, float exposureTime)
            : base(run, Species.Hyrax, position)
        {
            Facing = facing;
            _exposureTime = exposureTime;
            BodyOffsetY = -1f;
            _popTween = new Tween(0.25f, t => BodyOffsetY = -1f + Ease.BackOut(t));
        }

        public bool IsVulnerable => !_gone;

        internal override void Step(float dt)
        {
            _popTween?.Step(dt);
            _exitTween?.Step(dt);
            _age += dt;
            if (!_gone && _age >= _exposureTime && Resolve())
            {
                Run.Score.HyraxSaved();
                DuckAway();
            }
        }

        internal void Capture()
        {
            if (!Resolve())
                return;
            Run.Score.HyraxCaptured();
            _popTween = null;
            _exitTween = new Tween(0.2f, t => BodyScale = 1f + (0.01f - 1f) * t, () => Removed = true);
        }

        internal override void OnShot()
        {
            if (!Resolve())
                return;
            Run.Score.HyraxSpooked();
            DuckAway();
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

        void DuckAway()
        {
            _popTween = null;
            float from = BodyOffsetY;
            _exitTween = new Tween(0.2f, t => BodyOffsetY = from + (-1f - from) * t, () => Removed = true);
        }
    }

    /// <summary>
    /// A predator that stalks a hyrax. Tag it and it flees. Some break off and rush the
    /// screen instead: tag them before RushTimeLimit runs out or the player loses a life.
    /// </summary>
    public sealed class Predator : Actor
    {
        public enum Mode { Stalking, Rushing, Fleeing }

        const float CatchDistance = 0.5f;

        public override ActorKind Kind => ActorKind.Predator;
        public override HitShape Hit => Stats.Hit;
        public PredatorStats Stats { get; }
        public Mode State { get; private set; } = Mode.Stalking;
        public bool WillRush { get; }

        readonly Hyrax _prey;
        readonly float _rushTriggerDistance;
        Vec3 _rushFrom;
        float _rushElapsed;
        Tween _fleeTween;

        internal Predator(Run run, Species species, Vec3 position, Hyrax prey, bool willRush)
            : base(run, species, position)
        {
            Stats = SpeciesCatalog.Predator(species);
            _prey = prey;
            WillRush = willRush && Stats.CanRush;
            // Rushers break off halfway to their prey.
            _rushTriggerDistance = Vec3.Distance(position, StrikePoint) * 0.5f;
            FaceToward(StrikePoint);
            prey.Resolved += OnPreyResolved;
        }

        Vec3 StrikePoint => _prey.Position + Vec3.Up * Stats.StrikeHeight;

        internal override void Step(float dt)
        {
            switch (State)
            {
                case Mode.Stalking: Stalk(dt); break;
                case Mode.Rushing: Rush(dt); break;
                case Mode.Fleeing: _fleeTween?.Step(dt); break;
            }
        }

        internal override void OnShot()
        {
            if (State == Mode.Fleeing)
                return;
            Run.Score.Tag(State == Mode.Rushing ? Stats.RushPoints : Stats.Points);
            Flee();
        }

        void Stalk(float dt)
        {
            if (_prey.Removed)
            {
                Flee();
                return;
            }
            Vec3 goal = StrikePoint;
            FaceToward(goal);
            Position = Vec3.MoveToward(Position, goal, Stats.Speed * dt);
            float distance = Vec3.Distance(Position, goal);
            if (WillRush && distance <= _rushTriggerDistance)
            {
                StartRush();
            }
            else if (distance <= CatchDistance)
            {
                _prey.Capture();
                Flee();
            }
        }

        void StartRush()
        {
            State = Mode.Rushing;
            _rushFrom = Position;
            _rushElapsed = 0f;
            _prey.Resolved -= OnPreyResolved;
            Run.Score.NotifyRush();
        }

        void Rush(float dt)
        {
            _rushElapsed += dt;
            float t = Ease.Clamp01(_rushElapsed / Stats.RushTimeLimit);
            Pose camera = Run.Camera;
            Vec3 goal = camera.Position + camera.Forward * 1.5f + Vec3.Down * 0.4f;
            FaceToward(goal);
            // Ease in so the lunge accelerates toward the screen.
            Position = Vec3.Lerp(_rushFrom, goal, t * t);
            if (t >= 1f)
            {
                Run.Score.TakeDamage();
                Removed = true;
            }
        }

        void Flee()
        {
            if (State == Mode.Fleeing)
                return;
            State = Mode.Fleeing;
            HitEnabled = false;
            _prey.Resolved -= OnPreyResolved;
            Vec3 away = (Position - Run.Camera.Position).Flat.Normalized * 6f;
            if (Stats.Flies)
                away += Vec3.Up * 6f;
            Vec3 from = Position, to = Position + away;
            _fleeTween = new Tween(0.6f, t =>
            {
                Position = Vec3.Lerp(from, to, t);
                Scale = 1f + (0.05f - 1f) * t;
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

        readonly Hyrax _prey;
        float _fallSpeed;
        bool _done;
        Tween _breakTween;

        internal FallingRock(Run run, Vec3 position, Hyrax prey) : base(run, Species.FallingRock, position)
        {
            _prey = prey;
        }

        internal override void Step(float dt)
        {
            if (_done)
            {
                _breakTween?.Step(dt);
                return;
            }
            _fallSpeed += SpeciesCatalog.RockFallAcceleration * dt;
            Position = Position.WithY(Position.Y - _fallSpeed * dt);
            Spin += dt * 4f;
            if (Position.Y <= GroundHeight)
                Land();
        }

        internal override void OnShot()
        {
            if (_done)
                return;
            Run.Score.Tag(SpeciesCatalog.RockPoints);
            BreakApart();
        }

        void Land()
        {
            if (!_prey.Removed && _prey.IsVulnerable && (_prey.Position - Position).Flat.Length <= ImpactRadius)
                _prey.Capture();
            BreakApart();
        }

        void BreakApart()
        {
            _done = true;
            HitEnabled = false;
            _breakTween = new Tween(0.15f, t => Scale = 1f + (0.01f - 1f) * t, () => Removed = true);
        }
    }
}
