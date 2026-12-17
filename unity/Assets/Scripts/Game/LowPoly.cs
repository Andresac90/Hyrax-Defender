using System.Collections.Generic;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// Few-sided meshes for chunky low-poly rocks, matching Godot's SphereMesh and
    /// CylinderMesh with the same segment counts (radius 0.5, height 1, centred).
    /// Every triangle has its own vertices, so facets shade flat.
    /// </summary>
    public static class LowPoly
    {
        public static Mesh Sphere(int segments, int rings)
        {
            var grid = new Vector3[rings + 1, segments + 1];
            for (int r = 0; r <= rings; r++)
            {
                float v = Mathf.PI * r / rings;
                for (int s = 0; s <= segments; s++)
                {
                    float u = 2f * Mathf.PI * s / segments;
                    grid[r, s] = new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u)) * 0.5f;
                }
            }
            var triangles = new List<Vector3>();
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segments; s++)
                {
                    Vector3 a = grid[r, s], b = grid[r, s + 1], c = grid[r + 1, s + 1], d = grid[r + 1, s];
                    if (r > 0)
                        triangles.AddRange(new[] { a, b, d });
                    if (r < rings - 1)
                        triangles.AddRange(new[] { b, c, d });
                }
            return Build(triangles, "LowPolySphere");
        }

        public static Mesh Prism(int sides, float top, float bottom)
        {
            var triangles = new List<Vector3>();
            for (int s = 0; s < sides; s++)
            {
                float a0 = 2f * Mathf.PI * s / sides, a1 = 2f * Mathf.PI * (s + 1) / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 t0 = d0 * top + Vector3.up * 0.5f, t1 = d1 * top + Vector3.up * 0.5f;
                Vector3 b0 = d0 * bottom - Vector3.up * 0.5f, b1 = d1 * bottom - Vector3.up * 0.5f;
                triangles.AddRange(new[] { t0, t1, b1, t0, b1, b0 });
                triangles.AddRange(new[] { Vector3.up * 0.5f, t1, t0 });
                triangles.AddRange(new[] { -Vector3.up * 0.5f, b0, b1 });
            }
            return Build(triangles, "LowPolyPrism");
        }

        static Mesh Build(List<Vector3> triangles, string name)
        {
            // Wind every triangle outward (away from the centre line) so culling and outlines agree.
            for (int i = 0; i < triangles.Count; i += 3)
            {
                Vector3 a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(normal, (a + b + c) / 3f) < 0f)
                {
                    triangles[i + 1] = c;
                    triangles[i + 2] = b;
                }
            }
            var indices = new int[triangles.Count];
            for (int i = 0; i < indices.Length; i++)
                indices[i] = i;
            var mesh = new Mesh { name = name };
            mesh.SetVertices(triangles);
            mesh.SetTriangles(indices, 0);
            // Smooth normals keep the outline hull closed; the toon shader draws flat facets itself.
            var normals = new Vector3[triangles.Count];
            for (int i = 0; i < normals.Length; i++)
                normals[i] = triangles[i].normalized;
            mesh.SetNormals(normals);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
