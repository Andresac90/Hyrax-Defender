using System;

namespace HyraxDefender.Core
{
    /// <summary>
    /// PCG32 random numbers. Same seed, same sequence, in every engine and on every
    /// platform, which is what makes the encounter pattern of a stage identical in
    /// Godot and Unity.
    /// </summary>
    public sealed class Rng
    {
        const ulong Multiplier = 6364136223846793005UL;
        ulong _state;
        readonly ulong _increment;

        public Rng(ulong seed, ulong stream = 54UL)
        {
            _increment = (stream << 1) | 1UL;
            _state = 0UL;
            NextUInt();
            _state += seed;
            NextUInt();
        }

        public uint NextUInt()
        {
            ulong old = _state;
            _state = unchecked(old * Multiplier + _increment);
            uint xorShifted = (uint)(((old >> 18) ^ old) >> 27);
            int rotation = (int)(old >> 59);
            return (xorShifted >> rotation) | (xorShifted << ((-rotation) & 31));
        }

        /// <summary>Uniform float in [0, 1).</summary>
        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

        public float Range(float min, float max) => min + NextFloat() * (max - min);

        /// <summary>Uniform integer in [0, count).</summary>
        public int Index(int count) => count <= 0 ? 0 : (int)(NextUInt() % (uint)count);

        /// <summary>Index picked with probability proportional to its weight; -1 if all weights are 0.</summary>
        public int Weighted(params float[] weights)
        {
            float total = 0f;
            foreach (float w in weights)
                total += Math.Max(w, 0f);
            if (total <= 0f)
                return -1;
            float roll = NextFloat() * total;
            for (int i = 0; i < weights.Length; i++)
            {
                float w = Math.Max(weights[i], 0f);
                if (roll < w)
                    return i;
                roll -= w;
            }
            for (int i = weights.Length - 1; i >= 0; i--)
                if (weights[i] > 0f)
                    return i;
            return -1;
        }
    }

    public static class Ease
    {
        /// <summary>Overshoots slightly, then settles (Godot TRANS_BACK + EASE_OUT).</summary>
        public static float BackOut(float t)
        {
            const float s = 1.70158f;
            t -= 1f;
            return t * t * ((s + 1f) * t + s) + 1f;
        }

        public static float Clamp01(float t) => t < 0f ? 0f : t > 1f ? 1f : t;
    }
}
