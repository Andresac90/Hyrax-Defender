using System;
using System.Collections.Generic;

namespace HyraxDefender.Core
{
    /// <summary>Position and orientation on the rail or of the camera.</summary>
    public readonly struct Pose
    {
        public readonly Vec3 Position, Forward, Up;
        public Pose(Vec3 position, Vec3 forward, Vec3 up) { Position = position; Forward = forward; Up = up; }
        public Vec3 Right => Vec3.Cross(Up, Forward);
    }

    /// <summary>
    /// The camera track: cubic Bézier segments, baked into short straight pieces so the
    /// camera moves at constant speed.
    /// </summary>
    public sealed class Rail
    {
        public readonly struct Point
        {
            public readonly Vec3 Position, InHandle, OutHandle;
            public Point(Vec3 position, Vec3 inHandle, Vec3 outHandle)
            {
                Position = position; InHandle = inHandle; OutHandle = outHandle;
            }
        }

        /// <summary>The level track, about 400 m long.</summary>
        public static Rail Default() => new Rail(new[]
        {
            new Point(new Vec3(0f, 1.7f, 0f), Vec3.Zero, new Vec3(0f, 0f, 25f)),
            new Point(new Vec3(10f, 1.7f, 90f), new Vec3(0f, 0f, -25f), new Vec3(0f, 0f, 25f)),
            new Point(new Vec3(-6f, 2.4f, 190f), new Vec3(0f, 0f, -25f), new Vec3(0f, 0f, 25f)),
            new Point(new Vec3(8f, 2f, 290f), new Vec3(0f, 0f, -25f), new Vec3(0f, 0f, 25f)),
            new Point(new Vec3(0f, 1.7f, 400f), new Vec3(0f, 0f, -25f), Vec3.Zero),
        });

        public readonly IReadOnlyList<Point> Points;
        readonly List<Vec3> _baked = new List<Vec3>();
        readonly List<float> _distances = new List<float>();

        public Rail(IReadOnlyList<Point> points, float bakeInterval = 0.2f)
        {
            Points = points;
            _baked.Add(points[0].Position);
            _distances.Add(0f);
            float step = Math.Max(bakeInterval, 0.01f);
            for (int p = 0; p < points.Count - 1; p++)
            {
                Vec3 p0 = points[p].Position;
                Vec3 p1 = p0 + points[p].OutHandle;
                Vec3 p3 = points[p + 1].Position;
                Vec3 p2 = p3 + points[p + 1].InHandle;
                float estimate = Vec3.Distance(p0, p1) + Vec3.Distance(p1, p2) + Vec3.Distance(p2, p3);
                int samples = Math.Max(2, (int)MathF.Ceiling(estimate / step));
                for (int s = 1; s <= samples; s++)
                {
                    Vec3 next = Bezier(p0, p1, p2, p3, (float)s / samples);
                    _distances.Add(_distances[_distances.Count - 1] + Vec3.Distance(_baked[_baked.Count - 1], next));
                    _baked.Add(next);
                }
            }
        }

        public float Length => _distances[_distances.Count - 1];

        /// <summary>Position and heading <paramref name="distance"/> metres along the rail.</summary>
        public Pose Sample(float distance)
        {
            distance = Math.Clamp(distance, 0f, Length);
            int i = _distances.BinarySearch(distance);
            if (i < 0)
                i = ~i;
            i = Math.Clamp(i, 1, _baked.Count - 1);
            float span = _distances[i] - _distances[i - 1];
            float t = span > 0f ? (distance - _distances[i - 1]) / span : 0f;
            Vec3 position = Vec3.Lerp(_baked[i - 1], _baked[i], t);
            Vec3 forward = (_baked[i] - _baked[i - 1]).Normalized;
            Vec3 right = Vec3.Cross(Vec3.Up, forward).Normalized;
            Vec3 up = Vec3.Cross(forward, right);
            return new Pose(position, forward, up);
        }

        public Pose SampleRatio(float ratio) => Sample(Ease.Clamp01(ratio) * Length);

        static Vec3 Bezier(Vec3 a, Vec3 b, Vec3 c, Vec3 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }
    }

    public static class CameraRig
    {
        /// <summary>Downward tilt of the camera from the rail heading, in degrees.</summary>
        public const float PitchDegrees = 6.876f;
        /// <summary>Vertical field of view, in degrees.</summary>
        public const float FieldOfView = 70f;

        public static Pose FromRail(Pose rail)
        {
            float pitch = PitchDegrees * MathF.PI / 180f;
            float c = MathF.Cos(pitch), s = MathF.Sin(pitch);
            Vec3 forward = rail.Forward * c - rail.Up * s;
            Vec3 up = rail.Up * c + rail.Forward * s;
            return new Pose(rail.Position, forward, up);
        }
    }
}
