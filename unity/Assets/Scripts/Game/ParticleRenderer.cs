using System.Collections.Generic;
using HyraxDefender.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace HyraxDefender
{
    /// <summary>
    /// Draws the core's particle bursts (sparks, dust, feathers, debris, stars), like
    /// godot/scripts/game/ParticleRenderer.cs. The core simulates every particle; this
    /// rebuilds one mesh per burst each frame: camera-facing quads, or toon cubes for debris.
    /// </summary>
    public class ParticleRenderer : MonoBehaviour
    {
        sealed class Live
        {
            public ParticleBurst Burst;
            public Mesh Mesh;
            public Material Material;
            public bool Chunk;
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<Color> Colors = new List<Color>();
            public readonly List<int> Triangles = new List<int>();
        }

        static readonly Vector3[] CubeCorners =
        {
            new Vector3(-1, -1, -1), new Vector3(1, -1, -1), new Vector3(1, 1, -1), new Vector3(-1, 1, -1),
            new Vector3(-1, -1, 1), new Vector3(1, -1, 1), new Vector3(1, 1, 1), new Vector3(-1, 1, 1),
        };
        static readonly int[][] CubeFaces =
        {
            new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 4, 7, 3 },
            new[] { 1, 2, 6, 5 }, new[] { 3, 7, 6, 2 }, new[] { 0, 1, 5, 4 },
        };

        readonly List<Live> _live = new List<Live>();
        readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
        ulong _seed = 1;
        Camera _camera;

        public void Spawn(EffectEvent effect, float scale = 1f)
        {
            var spec = Effects.Get(effect.Kind);
            var live = new Live
            {
                Burst = new ParticleBurst(spec, effect.Point, _seed++ * 7919UL, scale),
                Mesh = new Mesh(),
                Material = MaterialFor(spec),
                Chunk = spec.Look == ParticleLook.Chunk,
            };
            live.Mesh.MarkDynamic();
            _live.Add(live);
        }

        void LateUpdate()
        {
            if (_camera == null)
                _camera = Camera.main;
            if (_camera == null)
                return;
            Vector3 right = _camera.transform.right, up = _camera.transform.up;
            for (int i = _live.Count - 1; i >= 0; i--)
            {
                var live = _live[i];
                if (!live.Burst.Step(Time.deltaTime))
                {
                    Destroy(live.Mesh);
                    _live.RemoveAt(i);
                    continue;
                }
                Build(live, right, up);
                Graphics.RenderMesh(new RenderParams(live.Material)
                {
                    shadowCastingMode = live.Chunk ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = live.Chunk,
                    worldBounds = new Bounds(live.Burst.Origin.ToUnity(), Vector3.one * 60f),
                }, live.Mesh, 0, Matrix4x4.identity);
            }
        }

        static void Build(Live live, Vector3 right, Vector3 up)
        {
            var burst = live.Burst;
            live.Vertices.Clear(); live.Normals.Clear(); live.Uvs.Clear(); live.Colors.Clear(); live.Triangles.Clear();
            bool feather = burst.Spec.Look == ParticleLook.Feather;
            for (int i = 0; i < burst.Count; i++)
            {
                if (!burst.Alive(i))
                    continue;
                float size = burst.SizeOf(i);
                Vector3 center = burst.Position[i].ToUnity();
                Rgb c = burst.ColorOf(i);
                var color = new Color(c.R, c.G, c.B, burst.AlphaOf(i));
                if (live.Chunk)
                {
                    var rotation = Quaternion.AngleAxis(burst.RotationOf(i) * Mathf.Rad2Deg, burst.SpinAxis(i).ToUnity().normalized);
                    var half = new Vector3(size, size * 0.7f, size * 0.85f) * 0.5f;
                    foreach (var face in CubeFaces)
                    {
                        int start = live.Vertices.Count;
                        Vector3 a = Vector3.Scale(CubeCorners[face[0]], half), b = Vector3.Scale(CubeCorners[face[1]], half),
                                d = Vector3.Scale(CubeCorners[face[3]], half);
                        Vector3 normal = rotation * Vector3.Cross(b - a, d - a).normalized;
                        foreach (int corner in face)
                        {
                            live.Vertices.Add(center + rotation * Vector3.Scale(CubeCorners[corner], half));
                            live.Normals.Add(-normal);
                            live.Uvs.Add(Vector2.zero);
                            live.Colors.Add(color);
                        }
                        live.Triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
                    }
                }
                else
                {
                    float angle = burst.RotationOf(i);
                    float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
                    Vector3 r = (right * cos + up * sin) * size * 0.5f * (feather ? 0.35f : 1f);
                    Vector3 u = (up * cos - right * sin) * size * 0.5f;
                    int start = live.Vertices.Count;
                    live.Vertices.Add(center - r - u); live.Uvs.Add(new Vector2(0, 0));
                    live.Vertices.Add(center + r - u); live.Uvs.Add(new Vector2(1, 0));
                    live.Vertices.Add(center + r + u); live.Uvs.Add(new Vector2(1, 1));
                    live.Vertices.Add(center - r + u); live.Uvs.Add(new Vector2(0, 1));
                    for (int k = 0; k < 4; k++)
                    {
                        live.Colors.Add(color);
                        live.Normals.Add(Vector3.up);
                    }
                    live.Triangles.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
                }
            }
            var mesh = live.Mesh;
            mesh.Clear();
            mesh.SetVertices(live.Vertices);
            mesh.SetNormals(live.Normals);
            mesh.SetUVs(0, live.Uvs);
            mesh.SetColors(live.Colors);
            mesh.SetTriangles(live.Triangles, 0);
        }

        Material MaterialFor(EffectSpec spec)
        {
            string key = spec.Look + (spec.Glow ? "+glow" : "");
            if (_materials.TryGetValue(key, out var material))
                return material;
            if (spec.Look == ParticleLook.Chunk)
            {
                material = Toon.Material(Color.white, vertexColor: true, flat: true, rim: 0.2f);
            }
            else
            {
                byte[] pixels = spec.Look switch
                {
                    ParticleLook.Puff => Textures.Puff(),
                    ParticleLook.Star => Textures.Star(),
                    _ => Textures.SoftDot(),
                };
                material = new Material(Shader.Find("Hyrax Defender/Particle"));
                material.SetTexture("_BaseMap", Toon.Texture(pixels, 64, false));
                if (spec.Glow)
                {
                    material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    material.SetFloat("_DstBlend", (float)BlendMode.One);
                    material.SetFloat("_Boost", 2.2f);
                }
            }
            _materials[key] = material;
            return material;
        }
    }
}
