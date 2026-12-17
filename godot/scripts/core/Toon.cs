using System.Collections.Generic;
using Godot;

namespace HyraxDefender
{
    /// <summary>
    /// The game's art style: turns models (imported or built in code) into the toon look,
    /// with soft two-tone shading, violet shadows, a rim light and dark outlines.
    /// </summary>
    public static class Toon
    {
        static Shader _toon, _outline;
        static readonly Dictionary<(Material, bool, float), Material> Converted = new();

        static Shader ToonShader => _toon ??= GD.Load<Shader>("res://assets/shaders/toon.gdshader");
        static Shader OutlineShader => _outline ??= GD.Load<Shader>("res://assets/shaders/outline.gdshader");

        public static ShaderMaterial Material(Color albedo, Texture2D texture = null, bool vertexColor = false,
            bool triplanar = false, Vector3? uvScale = null, float outline = 0f, float rim = 0.35f,
            bool flat = false, float softness = 0.15f)
        {
            var material = new ShaderMaterial { Shader = ToonShader };
            material.SetShaderParameter("albedo", albedo);
            if (texture != null)
                material.SetShaderParameter("albedo_texture", texture);
            material.SetShaderParameter("use_vertex_color", vertexColor);
            material.SetShaderParameter("triplanar", triplanar);
            material.SetShaderParameter("uv_scale", uvScale ?? Vector3.One);
            material.SetShaderParameter("rim_strength", rim);
            material.SetShaderParameter("flat_shading", flat);
            material.SetShaderParameter("band_softness", softness);
            if (outline > 0f)
                material.NextPass = Outline(outline);
            return material;
        }

        public static ShaderMaterial Outline(float width, Color? color = null)
        {
            var material = new ShaderMaterial { Shader = OutlineShader };
            material.SetShaderParameter("width", width);
            material.SetShaderParameter("color", color ?? new Color(0.17f, 0.1f, 0.07f));
            return material;
        }

        /// <summary>Converts every mesh under a node. Eyes and glints keep their shine and get no outline.</summary>
        public static void Apply(Node root, float outline = 0.014f)
        {
            foreach (Node node in root.FindChildren("*", "MeshInstance3D", true, false))
            {
                var instance = (MeshInstance3D)node;
                var mesh = instance.Mesh;
                if (mesh == null)
                    continue;
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    var original = instance.GetSurfaceOverrideMaterial(s) ?? mesh.SurfaceGetMaterial(s);
                    var converted = Convert(original, outline);
                    if (converted != null)
                        instance.SetSurfaceOverrideMaterial(s, converted);
                }
            }
        }

        static Material Convert(Material original, float outline)
        {
            if (original is not StandardMaterial3D standard || standard.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded)
                return null;
            string name = standard.ResourceName ?? "";
            if (name == "HyraxEye" || name == "HyraxEyeGlint")
            {
                if (name == "HyraxEyeGlint")
                    standard.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
                else
                {
                    standard.Roughness = 0.35f;
                    standard.MetallicSpecular = 0.4f;
                }
                return null;
            }
            bool fur = name == "HyraxFur";
            float width = name == "HyraxWhisker" ? 0f : outline;
            var key = (original, fur, width);
            if (Converted.TryGetValue(key, out var cached))
                return cached;
            var material = Material(standard.AlbedoColor, standard.AlbedoTexture, fur || standard.VertexColorUseAsAlbedo,
                outline: width, rim: fur ? 0.45f : 0.3f, softness: fur ? 0.4f : 0.15f);
            Converted[key] = material;
            return material;
        }
    }
}
