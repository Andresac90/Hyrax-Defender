using System;

namespace HyraxDefender.Core
{
    /// <summary>
    /// One particle burst, simulated here so it moves the same in every engine. Views
    /// step it each frame and draw each live particle at Position with SizeOf, ColorOf,
    /// AlphaOf and RotationOf (billboards) or SpinAxis/RotationOf (chunks).
    /// Purely cosmetic: it never touches the run.
    /// </summary>
    public sealed class ParticleBurst
    {
        public readonly EffectSpec Spec;
        public readonly int Count;
        public readonly Vec3[] Position;
        public readonly Vec3 Origin;
        readonly Vec3[] _velocity;
        readonly Vec3[] _axis;
        readonly float[] _life, _size, _spin, _spinSpeed, _tint;
        public float Age { get; private set; }

        public ParticleBurst(EffectSpec spec, Vec3 origin, ulong seed, float scale = 1f)
        {
            Spec = spec;
            Origin = origin;
            Count = spec.Count;
            var rng = new Rng(seed);
            Position = new Vec3[Count];
            _velocity = new Vec3[Count];
            _axis = new Vec3[Count];
            _life = new float[Count];
            _size = new float[Count];
            _spin = new float[Count];
            _spinSpeed = new float[Count];
            _tint = new float[Count];
            for (int i = 0; i < Count; i++)
            {
                // Random direction, squashed toward "up" as Spread falls.
                Vec3 dir = new Vec3(rng.Range(-1f, 1f), rng.Range(-1f, 1f), rng.Range(-1f, 1f));
                if (dir.LengthSquared < 0.0001f)
                    dir = Vec3.Up;
                dir = dir.Normalized;
                dir = new Vec3(dir.X * spec.Spread, MathF.Abs(dir.Y) * (1f - spec.Spread) + dir.Y * spec.Spread, dir.Z * spec.Spread);
                if (dir.LengthSquared < 0.0001f)
                    dir = Vec3.Up;
                Position[i] = origin + dir.Normalized * 0.1f * scale;
                _velocity[i] = (dir.Normalized * rng.Range(spec.SpeedMin, spec.SpeedMax) + Vec3.Up * spec.Upward) * scale;
                _life[i] = rng.Range(spec.LifeMin, spec.LifeMax);
                _size[i] = rng.Range(spec.SizeMin, spec.SizeMax) * scale;
                _spin[i] = rng.Range(0f, 6.283f);
                _spinSpeed[i] = spec.Spin ? rng.Range(-9f, 9f) : 0f;
                _tint[i] = rng.NextFloat();
                _axis[i] = new Vec3(rng.Range(-1f, 1f), rng.Range(-1f, 1f), rng.Range(-1f, 1f)).Normalized;
            }
        }

        /// <summary>Advances the burst; false once every particle has died.</summary>
        public bool Step(float dt)
        {
            Age += dt;
            float drag = MathF.Max(0f, 1f - Spec.Drag * dt);
            bool any = false;
            for (int i = 0; i < Count; i++)
            {
                if (Age >= _life[i])
                    continue;
                any = true;
                _velocity[i] = _velocity[i] * drag + Vec3.Up * (-Spec.Gravity * dt);
                Position[i] = Position[i] + _velocity[i] * dt;
                if (Spec.Look == ParticleLook.Chunk && Position[i].Y < 0.03f && _velocity[i].Y < 0f)
                {
                    // Chunks bounce on the ground and settle.
                    Position[i] = Position[i].WithY(0.03f);
                    _velocity[i] = new Vec3(_velocity[i].X * 0.5f, -_velocity[i].Y * 0.35f, _velocity[i].Z * 0.5f);
                    _spinSpeed[i] *= 0.5f;
                }
            }
            return any;
        }

        public bool Alive(int i) => Age < _life[i];
        public float LifeFraction(int i) => Math.Clamp(Age / _life[i], 0f, 1f);

        public float SizeOf(int i)
        {
            float t = LifeFraction(i);
            float grow = Spec.Look == ParticleLook.Puff || Spec.EndSize > 1f
                ? 1f + (Spec.EndSize - 1f) * (1f - (1f - t) * (1f - t))
                : 1f + (Spec.EndSize - 1f) * t * t;
            // Quick pop-in so nothing appears at full size.
            float pop = MathF.Min(1f, Age / 0.04f);
            return _size[i] * grow * pop;
        }

        public Rgb ColorOf(int i) => Rgb.Lerp(Spec.ColorA, Spec.ColorB, _tint[i]);

        public float AlphaOf(int i)
        {
            float t = LifeFraction(i);
            float fadeOut = t > 0.6f ? 1f - (t - 0.6f) / 0.4f : 1f;
            return Spec.Look == ParticleLook.Puff ? fadeOut * 0.45f : fadeOut;
        }

        public float RotationOf(int i) => _spin[i] + _spinSpeed[i] * Age;
        public Vec3 SpinAxis(int i) => _axis[i];
        /// <summary>Velocity, for stretching sparks along their motion.</summary>
        public Vec3 VelocityOf(int i) => _velocity[i];
    }
}
