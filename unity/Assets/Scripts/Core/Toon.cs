using System.Collections.Generic;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// The game's art style: turns models (imported or built in code) into the toon look,
    /// with soft two-tone shading, violet shadows, a rim light and dark outlines.
    /// Same rules as godot/scripts/core/Toon.cs.
    /// </summary>
    public static class Toon
    {
        static Shader _shader;
        static Shader Shader => _shader ??= Shader.Find("Hyrax Defender/Toon");
        static readonly Dictionary<(Material, float), Material> Converted = new Dictionary<(Material, float), Material>();

        public static Material Material(Color albedo, Texture texture = null, bool vertexColor = false, bool triplanar = false,
            Vector3? uvScale = null, float outline = 0f, float rim = 0.35f, bool flat = false, float softness = 0.15f)
        {
            var material = new Material(Shader);
            material.SetColor("_BaseColor", albedo);
            if (texture != null)
                material.SetTexture("_BaseMap", texture);
            material.SetFloat("_UseVertexColor", vertexColor ? 1f : 0f);
            material.SetFloat("_Triplanar", triplanar ? 1f : 0f);
            Vector3 scale = uvScale ?? Vector3.one;
            material.SetVector("_UVScale", new Vector4(scale.x, scale.y, scale.z, 0f));
            material.SetFloat("_OutlineWidth", outline);
            material.SetFloat("_RimStrength", rim);
            material.SetFloat("_FlatShading", flat ? 1f : 0f);
            material.SetFloat("_BandSoftness", softness);
            return material;
        }

        /// <summary>Converts every renderer under an object. Eyes and glints keep their shine and get no outline.</summary>
        public static void Apply(GameObject root, float outline = 0.014f)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer)
                    continue;
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    var converted = Convert(materials[i], outline);
                    if (converted != null)
                    {
                        materials[i] = converted;
                        changed = true;
                    }
                }
                if (changed)
                    renderer.sharedMaterials = materials;
            }
        }

        static Material Convert(Material original, float outline)
        {
            if (original == null || original.shader == Shader)
                return null;
            string name = original.name.Replace(" (Instance)", "");
            if (name.StartsWith("HyraxEyeGlint"))
                return null;
            if (name.StartsWith("HyraxEye"))
            {
                original.SetFloat("_Smoothness", 0.65f);
                return null;
            }
            // Unlit markers (threat markers, flashes) stay as they are.
            if (original.shader != null && original.shader.name.Contains("Unlit"))
                return null;
            bool fur = name.StartsWith("HyraxFur");
            bool vertexColor = fur || name.StartsWith("HyraxBurrow") || name.StartsWith("HyraxRefuge");
            float width = name.StartsWith("HyraxWhisker") || name.StartsWith("HyraxTuft") ? 0f : outline;
            var key = (original, width);
            if (Converted.TryGetValue(key, out var cached))
                return cached;
            Color color = original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor")
                : original.HasProperty("baseColorFactor") ? original.GetColor("baseColorFactor")
                : original.HasProperty("_Color") ? original.color : Color.white;
            Texture texture = original.HasProperty("_BaseMap") ? original.GetTexture("_BaseMap")
                : original.HasProperty("baseColorTexture") ? original.GetTexture("baseColorTexture")
                : original.HasProperty("_MainTex") ? original.mainTexture : null;
            var material = Material(color, texture, vertexColor, outline: width, rim: fur ? 0.45f : 0.3f, softness: fur ? 0.4f : 0.15f);
            material.name = name + " (Toon)";
            Converted[key] = material;
            return material;
        }

        /// <summary>Uploads a core-built mesh (scenery). Core space is Unity space, so it goes in as is.</summary>
        public static Mesh Mesh(HyraxDefender.Core.MeshData data)
        {
            int count = data.VertexCount;
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var colors = new Color[count];
            for (int i = 0; i < count; i++)
            {
                vertices[i] = data.Positions[i].ToUnity();
                normals[i] = data.Normals[i].ToUnity();
                var c = data.Colors[i].ToLinear();
                colors[i] = new Color(c.R, c.G, c.B);
            }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors = colors;
            mesh.SetTriangles(data.Indices, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Scenery from the core in the toon style (grass, flowers, bushes).</summary>
        public static GameObject Scenery(HyraxDefender.Core.MeshData data, Transform parent, float outline, bool castShadow)
        {
            var go = new GameObject("Scenery");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Mesh(data);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Material(Color.white, vertexColor: true, outline: outline, rim: 0.25f, softness: 0.3f);
            renderer.shadowCastingMode = castShadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Puffy cartoon clouds: bright, softly outlined, and kept out of the fog.</summary>
        public static GameObject Clouds(HyraxDefender.Core.MeshData data, Transform parent, float outline)
        {
            var go = Scenery(data, parent, outline, false);
            go.name = "Clouds";
            var material = go.GetComponent<MeshRenderer>().sharedMaterial;
            material.SetFloat("_NoFog", 1f);
            material.SetFloat("_ShadowLight", 0.95f);
            material.SetFloat("_RimStrength", 0.6f);
            material.SetFloat("_BandSoftness", 0.5f);
            material.SetColor("_EmissionColor", new Color(0.34f, 0.34f, 0.35f));
            material.SetColor("_ShadowTint", new Color(0.82f, 0.86f, 0.94f));
            material.SetColor("_OutlineColor", new Color(0.5f, 0.56f, 0.66f));
            go.GetComponent<MeshRenderer>().receiveShadows = false;
            return go;
        }

        /// <summary>A texture from the core's procedural pixels (rows from the top).</summary>
        public static Texture2D Texture(byte[] pixels, int size, bool repeat = true)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
            // Unity rows go bottom-up; flip.
            var flipped = new byte[pixels.Length];
            int row = size * 4;
            for (int y = 0; y < size; y++)
                System.Buffer.BlockCopy(pixels, (size - 1 - y) * row, flipped, y * row, row);
            texture.SetPixelData(flipped, 0);
            texture.Apply(true);
            texture.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
            texture.anisoLevel = 4;
            return texture;
        }
    }
}
