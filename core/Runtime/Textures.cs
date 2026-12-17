using System;

namespace HyraxDefender.Core
{
    /// <summary>
    /// Procedural textures, generated once and shared by both engines (so the ground,
    /// rocks and particles look the same everywhere). Pixels are RGBA8, sRGB, rows from
    /// the top, and every texture tiles.
    /// </summary>
    public static class Textures
    {
        /// <summary>Ground: clean, soft patches of the stage colour (a painted look, no noise).</summary>
        public static byte[] Ground(StageDef stage, int size = 256)
        {
            var pixels = new byte[size * size * 4];
            Rgb baseColor = stage.GroundColor;
            Rgb dark = baseColor * 0.88f;
            Rgb light = Rgb.Lerp(baseColor, new Rgb(1f, 0.95f, 0.82f), 0.18f);
            uint seed = (uint)stage.RngSeed;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size, v = (float)y / size;
                    float patches = Fbm(u, v, 3, 3, seed);
                    Rgb c = Rgb.Lerp(dark, baseColor, Smooth(0.35f, 0.5f, patches));
                    c = Rgb.Lerp(c, light, Smooth(0.6f, 0.7f, patches));
                    Put(pixels, size, x, y, c, 1f);
                }
            }
            return pixels;
        }

        /// <summary>Rock: the stage's prop colour with soft, wide strata (reads well with flat shading).</summary>
        public static byte[] Rock(StageDef stage, int size = 128)
        {
            var pixels = new byte[size * size * 4];
            Rgb tint = stage.PropColor;
            uint seed = (uint)stage.RngSeed + 101;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size, v = (float)y / size;
                    float strata = Smooth(0.45f, 0.55f, 0.5f + 0.5f * MathF.Sin((v * 3f + Fbm(u, v, 2, 2, seed) * 0.6f) * MathF.PI * 2f));
                    Put(pixels, size, x, y, tint * (0.94f + 0.1f * strata), 1f);
                }
            }
            return pixels;
        }

        /// <summary>White soft round particle (alpha falls off from the centre).</summary>
        public static byte[] SoftDot(int size = 64)
        {
            var pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float r = MathF.Sqrt(dx * dx + dy * dy);
                    float a = Smooth(1f, 0f, r);
                    Put(pixels, size, x, y, new Rgb(1f, 1f, 1f), a * a);
                }
            return pixels;
        }

        /// <summary>Puff of dust: a lumpy soft blob.</summary>
        public static byte[] Puff(int size = 64)
        {
            var pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float dx = u * 2f - 1f, dy = v * 2f - 1f;
                    float r = MathF.Sqrt(dx * dx + dy * dy) + (Fbm(u, v, 4, 3, 77) - 0.5f) * 0.5f;
                    float a = Smooth(0.95f, 0.2f, r) * 0.8f;
                    Put(pixels, size, x, y, new Rgb(1f, 1f, 1f) * (0.85f + 0.15f * Fbm(u, v, 8, 2, 78)), a);
                }
            return pixels;
        }

        /// <summary>Four-pointed twinkle star with a glowing core.</summary>
        public static byte[] Star(int size = 64)
        {
            var pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = MathF.Abs((x + 0.5f) / size * 2f - 1f), dy = MathF.Abs((y + 0.5f) / size * 2f - 1f);
                    float rays = MathF.Max(Smooth(0.12f, 0f, dx) * Smooth(1f, 0f, dy), Smooth(0.12f, 0f, dy) * Smooth(1f, 0f, dx));
                    float core = Smooth(0.45f, 0f, MathF.Sqrt(dx * dx + dy * dy));
                    Put(pixels, size, x, y, new Rgb(1f, 1f, 1f), MathF.Min(1f, rays + core * core));
                }
            return pixels;
        }

        // ---------------- noise helpers ----------------

        static void Put(byte[] pixels, int size, int x, int y, Rgb c, float alpha)
        {
            int i = (y * size + x) * 4;
            pixels[i] = ToByte(c.R);
            pixels[i + 1] = ToByte(c.G);
            pixels[i + 2] = ToByte(c.B);
            pixels[i + 3] = ToByte(alpha);
        }

        static byte ToByte(float v) => (byte)Math.Clamp((int)(v * 255f + 0.5f), 0, 255);

        static float Smooth(float edge0, float edge1, float x)
        {
            float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        static float Hash(int x, int y, uint seed)
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u + seed * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }

        /// <summary>Tileable value noise at a whole number of cells per tile.</summary>
        static float ValueNoise(float u, float v, int cells, uint seed)
        {
            float x = u * cells, y = v * cells;
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            int Wrap(int i) => ((i % cells) + cells) % cells;
            float a = Hash(Wrap(x0), Wrap(y0), seed), b = Hash(Wrap(x0 + 1), Wrap(y0), seed);
            float c = Hash(Wrap(x0), Wrap(y0 + 1), seed), d = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        static float Fbm(float u, float v, int cells, int octaves, uint seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += ValueNoise(u, v, cells << o, seed + (uint)o * 13u) * amp;
                norm += amp;
                amp *= 0.5f;
            }
            return sum / norm;
        }
    }
}
