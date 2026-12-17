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
            float width = name.StartsWith("HyraxWhisker") ? 0f : outline;
            var key = (original, width);
            if (Converted.TryGetValue(key, out var cached))
                return cached;
            Color color = original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor")
                : original.HasProperty("baseColorFactor") ? original.GetColor("baseColorFactor")
                : original.HasProperty("_Color") ? original.color : Color.white;
            Texture texture = original.HasProperty("_BaseMap") ? original.GetTexture("_BaseMap")
                : original.HasProperty("baseColorTexture") ? original.GetTexture("baseColorTexture")
                : original.HasProperty("_MainTex") ? original.mainTexture : null;
            var material = Material(color, texture, fur, outline: width, rim: fur ? 0.45f : 0.3f, softness: fur ? 0.4f : 0.15f);
            material.name = name + " (Toon)";
            Converted[key] = material;
            return material;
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
