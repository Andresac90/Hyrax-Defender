using System.Collections.Generic;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// The camera rail: a chain of cubic Bezier segments, sampled by distance
    /// (Godot: Path3D + Curve3D). Points and handles are in this object's local space.
    /// Drawn in the Scene view as a yellow line.
    /// </summary>
    public class RailPath : MonoBehaviour
    {
        [System.Serializable]
        public struct Point
        {
            public Vector3 position;
            [Tooltip("Handle toward the previous point, relative to position.")]
            public Vector3 inHandle;
            [Tooltip("Handle toward the next point, relative to position.")]
            public Vector3 outHandle;
        }

        public List<Point> points = new List<Point>();
        [Tooltip("Distance between baked samples, in meters.")]
        public float bakeInterval = 0.2f;

        readonly List<Vector3> _baked = new List<Vector3>();
        readonly List<float> _distances = new List<float>();

        public float Length
        {
            get
            {
                EnsureBaked();
                return _distances.Count > 0 ? _distances[_distances.Count - 1] : 0f;
            }
        }

        void OnValidate() => _baked.Clear();

        /// <summary>World position and facing at <paramref name="distance"/> meters along the rail.</summary>
        public void Sample(float distance, out Vector3 position, out Quaternion rotation)
        {
            EnsureBaked();
            if (_baked.Count < 2)
            {
                position = transform.position;
                rotation = transform.rotation;
                return;
            }
            distance = Mathf.Clamp(distance, 0f, Length);
            int i = _distances.BinarySearch(distance);
            if (i < 0)
                i = ~i;
            i = Mathf.Clamp(i, 1, _baked.Count - 1);
            float span = _distances[i] - _distances[i - 1];
            float t = span > 0f ? (distance - _distances[i - 1]) / span : 0f;
            Vector3 local = Vector3.Lerp(_baked[i - 1], _baked[i], t);
            Vector3 tangent = transform.TransformDirection(_baked[i] - _baked[i - 1]);
            position = transform.TransformPoint(local);
            rotation = tangent.sqrMagnitude > 0f ? Quaternion.LookRotation(tangent, Vector3.up) : transform.rotation;
        }

        /// <summary>Same as Sample, with 0 = start of the rail and 1 = end (Godot: progress_ratio).</summary>
        public void SampleRatio(float ratio, out Vector3 position, out Quaternion rotation) =>
            Sample(Mathf.Clamp01(ratio) * Length, out position, out rotation);

        void EnsureBaked()
        {
            if (_baked.Count > 0 || points.Count < 2)
                return;
            _distances.Clear();
            _baked.Add(points[0].position);
            _distances.Add(0f);
            float step = Mathf.Max(bakeInterval, 0.01f);
            for (int p = 0; p < points.Count - 1; p++)
            {
                Vector3 p0 = points[p].position;
                Vector3 p1 = p0 + points[p].outHandle;
                Vector3 p3 = points[p + 1].position;
                Vector3 p2 = p3 + points[p + 1].inHandle;
                // Rough segment length decides how finely to sample it.
                float estimate = Vector3.Distance(p0, p1) + Vector3.Distance(p1, p2) + Vector3.Distance(p2, p3);
                int samples = Mathf.Max(2, Mathf.CeilToInt(estimate / step));
                for (int s = 1; s <= samples; s++)
                {
                    Vector3 next = Bezier(p0, p1, p2, p3, (float)s / samples);
                    _distances.Add(_distances[_distances.Count - 1] + Vector3.Distance(_baked[_baked.Count - 1], next));
                    _baked.Add(next);
                }
            }
        }

        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        void OnDrawGizmos()
        {
            _baked.Clear();
            EnsureBaked();
            Gizmos.color = Color.yellow;
            for (int i = 1; i < _baked.Count; i++)
                Gizmos.DrawLine(transform.TransformPoint(_baked[i - 1]), transform.TransformPoint(_baked[i]));
            foreach (var point in points)
                Gizmos.DrawWireSphere(transform.TransformPoint(point.position), 0.5f);
        }
    }
}
