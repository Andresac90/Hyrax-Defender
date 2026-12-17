using System.Collections.Generic;
using Godot;
using HyraxDefender.Core;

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

        /// <summary>
        /// Uploads a core-built mesh (scenery). Core space has z flipped against Godot's,
        /// and Godot's front faces wind the other way from Unity's, so the two cancel out
        /// and the triangles are used as they are.
        /// </summary>
        public static ArrayMesh Mesh(MeshData data)
        {
            int count = data.VertexCount;
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var colors = new Color[count];
            for (int i = 0; i < count; i++)
            {
                vertices[i] = data.Positions[i].ToGodot();
                normals[i] = data.Normals[i].ToGodot();
                Rgb c = data.Colors[i].ToLinear();
                colors[i] = new Color(c.R, c.G, c.B);
            }
            var indices = new int[data.Indices.Count];
            for (int i = 0; i < indices.Length; i++)
                indices[i] = data.Indices[i];
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Godot.Mesh.ArrayType.Max);
            arrays[(int)Godot.Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Godot.Mesh.ArrayType.Normal] = normals;
            arrays[(int)Godot.Mesh.ArrayType.Color] = colors;
            arrays[(int)Godot.Mesh.ArrayType.Index] = indices;
            var mesh = new ArrayMesh();
            if (count > 0)
                mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }

        /// <summary>Scenery from the core, in the toon style: grass and flowers on the ground.</summary>
        public static MeshInstance3D Scenery(MeshData data, float outline, bool castShadow, float rim = 0.25f)
        {
            return new MeshInstance3D
            {
                Mesh = Mesh(data),
                MaterialOverride = Material(Colors.White, vertexColor: true, outline: outline, rim: rim, softness: 0.3f),
                CastShadow = castShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            };
        }

        static Shader _sky;

        /// <summary>
        /// Puffy cartoon clouds: bright (lit softly from within), outlined, and kept out of
        /// the distance fog so they stay white instead of turning to mud.
        /// </summary>
        public static MeshInstance3D Clouds(MeshData data, float outline)
        {
            _sky ??= new Shader { Code = ToonShader.Code.Replace("cull_back;", "cull_back, fog_disabled;") };
            var material = Material(Colors.White, vertexColor: true, rim: 0.6f, softness: 0.5f);
            material.Shader = _sky;
            material.SetShaderParameter("shadow_light", 0.95f);
            material.SetShaderParameter("emission", new Color(0.34f, 0.34f, 0.35f));
            material.SetShaderParameter("shadow_tint", new Color(0.82f, 0.86f, 0.94f));
            var edge = Outline(outline, new Color(0.5f, 0.56f, 0.66f));
            edge.Shader = new Shader { Code = OutlineShader.Code.Replace("cull_front", "cull_front, fog_disabled") };
            edge.SetShaderParameter("width", outline);
            edge.SetShaderParameter("color", new Color(0.5f, 0.56f, 0.66f));
            material.NextPass = edge;
            return new MeshInstance3D
            {
                Mesh = Mesh(data),
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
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
            bool vertexColor = fur || name == "HyraxBurrow" || name == "HyraxRefuge" || standard.VertexColorUseAsAlbedo;
            float width = name == "HyraxWhisker" || name == "HyraxTuft" ? 0f : outline;
            var key = (original, fur, width);
            if (Converted.TryGetValue(key, out var cached))
                return cached;
            var material = Material(standard.AlbedoColor, standard.AlbedoTexture, vertexColor,
                outline: width, rim: fur ? 0.45f : 0.3f, softness: fur ? 0.4f : 0.15f);
            Converted[key] = material;
            return material;
        }
    }
}
