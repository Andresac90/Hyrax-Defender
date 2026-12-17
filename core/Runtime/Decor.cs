using System;
using System.Collections.Generic;

namespace HyraxDefender.Core
{
    /// <summary>
    /// A plain triangle mesh with per-vertex colours, built by the core so both engines
    /// draw exactly the same scenery. Core space; triangles wind clockwise seen from
    /// outside in core space (Unity's front faces; Godot's z flip and opposite front-face
    /// rule cancel out, so it uses them as they are too).
    /// </summary>
    public sealed class MeshData
    {
        public readonly List<Vec3> Positions = new List<Vec3>();
        public readonly List<Vec3> Normals = new List<Vec3>();
        public readonly List<Rgb> Colors = new List<Rgb>();
        public readonly List<int> Indices = new List<int>();

        public int VertexCount => Positions.Count;

        /// <summary>
        /// A squashed low-poly ball, flat-shaded like every other prop in the game: each facet
        /// gets its own vertices, normal and colour (sampled at the facet's middle).
        /// </summary>
        public void Ball(Vec3 center, Vec3 radius, int segments, int rings, Func<Vec3, Rgb> color)
        {
            var grid = new Vec3[rings + 1, segments + 1];
            for (int r = 0; r <= rings; r++)
            {
                float v = MathF.PI * r / rings;
                for (int s = 0; s <= segments; s++)
                {
                    float u = 2f * MathF.PI * s / segments;
                    grid[r, s] = new Vec3(MathF.Sin(v) * MathF.Cos(u), MathF.Cos(v), MathF.Sin(v) * MathF.Sin(u));
                }
            }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segments; s++)
                {
                    Vec3 a = grid[r, s], b = grid[r, s + 1], c = grid[r + 1, s], d = grid[r + 1, s + 1];
                    if (r > 0)
                        Facet(center, radius, a, b, c, color);
                    if (r < rings - 1)
                        Facet(center, radius, c, b, d, color);
                }
        }

        void Facet(Vec3 center, Vec3 radius, Vec3 na, Vec3 nb, Vec3 nc, Func<Vec3, Rgb> color)
        {
            Vec3 Scale(Vec3 n) => center + new Vec3(n.X * radius.X, n.Y * radius.Y, n.Z * radius.Z);
            Vec3 pa = Scale(na), pb = Scale(nb), pc = Scale(nc);
            Vec3 normal = Vec3.Cross(pb - pa, pc - pa);
            if (normal.LengthSquared < 1e-12f)
                return;
            Vec3 middle = (pa + pb + pc) / 3f;
            if (Vec3.Dot(normal, middle - center) < 0f)
                normal = normal * -1f;
            normal = normal.Normalized;
            Rgb shade = color(((na + nb + nc) / 3f).Normalized);
            int start = Positions.Count;
            foreach (var p in new[] { pa, pb, pc })
            {
                Positions.Add(p);
                Normals.Add(normal);
                Colors.Add(shade);
            }
            Triangle(start, start + 1, start + 2, center);
        }

        /// <summary>A thin pointed blade (three-sided cone) from base to tip.</summary>
        public void Blade(Vec3 baseCenter, Vec3 tip, float width, Rgb rootColor, Rgb tipColor)
        {
            int start = Positions.Count;
            for (int i = 0; i < 3; i++)
            {
                float a = i * MathF.PI * 2f / 3f;
                var offset = new Vec3(MathF.Cos(a) * width, 0f, MathF.Sin(a) * width);
                Positions.Add(baseCenter + offset);
                Normals.Add(offset.Normalized);
                Colors.Add(rootColor);
            }
            Positions.Add(tip);
            Normals.Add(Vec3.Up);
            Colors.Add(tipColor);
            Vec3 middle = (baseCenter + tip) * 0.5f;
            for (int i = 0; i < 3; i++)
                Triangle(start + i, start + (i + 1) % 3, start + 3, middle);
        }

        void Triangle(int a, int b, int c, Vec3 inside)
        {
            Vec3 pa = Positions[a], pb = Positions[b], pc = Positions[c];
            Vec3 normal = Vec3.Cross(pb - pa, pc - pa);
            if (normal.LengthSquared < 1e-12f)
                return; // the poles of a ball
            Vec3 outward = (pa + pb + pc) / 3f - inside;
            if (Vec3.Dot(normal, outward) >= 0f)
                Indices.AddRange(new[] { a, b, c });
            else
                Indices.AddRange(new[] { a, c, b });
        }
    }

    /// <summary>
    /// The low-poly dressing on top of the gameplay props: tufts of grass, flower patches,
    /// round bushes and puffy clouds. Its own random stream, so it never changes a run.
    /// </summary>
    public static class Decor
    {
        static readonly Rgb[] Petals =
        {
            // Desert wildflowers: yellows, creams and a little orange.
            new Rgb(1f, 0.84f, 0.28f), new Rgb(0.97f, 0.94f, 0.84f), new Rgb(1f, 0.62f, 0.24f),
            new Rgb(0.98f, 0.9f, 0.5f),
        };

        /// <summary>Grass, flowers and bushes along both sides of the rail.</summary>
        public static MeshData Ground(StageDef stage, Rail rail)
        {
            var rng = new Rng((ulong)(stage.RngSeed * 977 + 31));
            var mesh = new MeshData();
            Rgb grass = Rgb.Lerp(stage.PropColor, new Rgb(0.45f, 0.72f, 0.32f), 0.75f);
            Rgb grassTip = Rgb.Lerp(grass, new Rgb(0.92f, 0.95f, 0.55f), 0.45f);
            Rgb grassRoot = grass * 0.7f;
            for (float offset = 0f; offset < rail.Length; offset += 1.4f)
            {
                Pose frame = rail.Sample(offset);
                foreach (float side in new[] { -1f, 1f })
                {
                    float distance = 3.5f + 30f * rng.NextFloat() * rng.NextFloat(); // denser near the track
                    Vec3 at = (frame.Position + frame.Right * side * distance + frame.Forward * rng.Range(-1f, 1f)).WithY(0f);
                    float roll = rng.NextFloat();
                    if (roll < 0.6f)
                        Tuft(mesh, rng, at, grassRoot, grassTip, rng.Range(1.4f, 2.4f));
                    else if (roll < 0.74f)
                        Flowers(mesh, rng, at, grassRoot, grassTip, 1.2f);
                    else
                        Bush(mesh, rng, at, grass);
                }
            }
            return mesh;
        }

        /// <summary>A little meadow around one spot (the title screen uses this).</summary>
        public static MeshData Patch(StageDef stage, Vec3 center, float radius, int count, ulong seed)
        {
            var rng = new Rng(seed);
            var mesh = new MeshData();
            Rgb grass = Rgb.Lerp(stage.PropColor, new Rgb(0.45f, 0.72f, 0.32f), 0.75f);
            Rgb grassTip = Rgb.Lerp(grass, new Rgb(0.92f, 0.95f, 0.55f), 0.45f);
            for (int i = 0; i < count; i++)
            {
                float a = rng.NextFloat() * MathF.PI * 2f, d = MathF.Sqrt(rng.NextFloat()) * radius;
                Vec3 at = center + new Vec3(MathF.Cos(a) * d, 0f, MathF.Sin(a) * d);
                if (rng.NextFloat() < 0.75f)
                    Tuft(mesh, rng, at, grass * 0.7f, grassTip, rng.Range(0.6f, 1.1f));
                else
                    Flowers(mesh, rng, at, grass * 0.7f, grassTip);
            }
            return mesh;
        }

        static void Tuft(MeshData mesh, Rng rng, Vec3 at, Rgb root, Rgb tip, float size)
        {
            int blades = 4 + rng.Index(4);
            for (int i = 0; i < blades; i++)
            {
                float a = rng.NextFloat() * MathF.PI * 2f;
                var lean = new Vec3(MathF.Cos(a), 0f, MathF.Sin(a));
                Vec3 basePoint = at + lean * rng.Range(0f, 0.12f) * size;
                Vec3 tipPoint = basePoint + lean * rng.Range(0.08f, 0.22f) * size + Vec3.Up * rng.Range(0.28f, 0.5f) * size;
                mesh.Blade(basePoint, tipPoint, 0.035f * size, root, tip);
            }
        }

        static void Flowers(MeshData mesh, Rng rng, Vec3 at, Rgb root, Rgb tip, float scale = 1f)
        {
            Rgb petal = Petals[rng.Index(Petals.Length)];
            int count = 3 + rng.Index(4);
            for (int i = 0; i < count; i++)
            {
                Vec3 p = at + new Vec3(rng.Range(-0.7f, 0.7f), 0f, rng.Range(-0.7f, 0.7f)) * scale;
                float h = rng.Range(0.22f, 0.4f) * scale;
                mesh.Blade(p, p + Vec3.Up * h, 0.022f * scale, root, tip);
                Vec3 head = p + Vec3.Up * h;
                float size = rng.Range(0.09f, 0.13f) * scale;
                for (int k = 0; k < 5; k++)
                {
                    float a = k * MathF.PI * 2f / 5f;
                    var dir = new Vec3(MathF.Cos(a), 0f, MathF.Sin(a));
                    mesh.Ball(head + dir * size, new Vec3(size * 0.75f, size * 0.3f, size * 0.75f), 5, 3, n => petal);
                }
                mesh.Ball(head + Vec3.Up * 0.02f, new Vec3(size * 0.6f, size * 0.45f, size * 0.6f), 6, 3, n => new Rgb(0.95f, 0.62f, 0.2f));
            }
            Tuft(mesh, rng, at, root, tip, 0.8f * scale);
        }

        static void Bush(MeshData mesh, Rng rng, Vec3 at, Rgb green)
        {
            float size = rng.Range(0.8f, 1.8f);
            int blobs = 3 + rng.Index(3);
            Rgb dark = green * 0.72f, light = Rgb.Lerp(green, new Rgb(0.85f, 0.95f, 0.5f), 0.35f);
            for (int i = 0; i < blobs; i++)
            {
                Vec3 c = at + new Vec3(rng.Range(-0.6f, 0.6f) * size, rng.Range(0.35f, 0.6f) * size, rng.Range(-0.6f, 0.6f) * size);
                float r = rng.Range(0.45f, 0.7f) * size;
                mesh.Ball(c, new Vec3(r, r * 0.85f, r), 8, 5, n => Rgb.Lerp(dark, light, n.Y * 0.5f + 0.5f));
            }
            if (rng.NextFloat() < 0.5f) // berries!
                for (int i = 0; i < 4; i++)
                {
                    Vec3 c = at + new Vec3(rng.Range(-0.5f, 0.5f) * size, rng.Range(0.6f, 0.9f) * size, rng.Range(-0.5f, 0.5f) * size);
                    mesh.Ball(c, Vec3.One * 0.08f * size, 5, 3, n => new Rgb(0.95f, 0.3f, 0.35f));
                }
        }

        /// <summary>Big puffy cartoon clouds around the stage, white on top, cool grey-blue underneath.</summary>
        public static MeshData Clouds(StageDef stage, Rail rail) =>
            Clouds(stage, rail.SampleRatio(0.5f).Position.WithY(0f), 110f, 190f, 1f);

        public static MeshData Clouds(StageDef stage, Vec3 middle, float near, float far, float scale)
        {
            var rng = new Rng((ulong)(stage.RngSeed * 131 + 7));
            var mesh = new MeshData();
            Rgb top = new Rgb(1f, 1f, 1f), bottom = Rgb.Lerp(stage.SkyTop, new Rgb(0.88f, 0.9f, 0.93f), 0.75f);
            int clouds = 14;
            for (int i = 0; i < clouds; i++)
            {
                float a = (i + rng.Range(-0.3f, 0.3f)) / clouds * MathF.PI * 2f;
                float distance = rng.Range(near, far) * 0.75f;
                Vec3 center = middle + new Vec3(MathF.Cos(a) * distance, rng.Range(28f, 48f) * scale, MathF.Sin(a) * distance);
                float size = rng.Range(8f, 15f) * scale;
                int puffs = 4 + rng.Index(4);
                for (int k = 0; k < puffs; k++)
                {
                    float x = (k - (puffs - 1) * 0.5f) * size * 0.75f;
                    float r = size * (k == puffs / 2 ? 1.1f : rng.Range(0.6f, 0.9f));
                    var c = center + new Vec3(x, r * 0.25f, rng.Range(-0.3f, 0.3f) * size);
                    mesh.Ball(c, new Vec3(r, r * 0.8f, r), 9, 6, n => Rgb.Lerp(bottom, top, Ease.Clamp01(n.Y * 0.9f + 0.55f)));
                }
            }
            return mesh;
        }
    }
}
