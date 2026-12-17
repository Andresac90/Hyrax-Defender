using System.Collections.Generic;
using Godot;
using HyraxDefender.Core;

namespace HyraxDefender
{
    /// <summary>
    /// Draws the core's particle bursts (sparks, dust, feathers, debris, stars). The core
    /// simulates every particle; this only turns them into MultiMesh instances: camera-facing
    /// quads for most looks, small lit tumbling cubes for debris.
    /// </summary>
    public partial class ParticleRenderer : Node3D
    {
        sealed class Live
        {
            public ParticleBurst Burst;
            public MultiMeshInstance3D Instance;
        }

        readonly List<Live> _live = new List<Live>();
        readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
        Mesh _quad, _cube;
        ulong _seed = 1;

        public override void _Ready()
        {
            _quad = new QuadMesh { Size = Vector2.One };
            _cube = new BoxMesh { Size = Vector3.One };
        }

        public void Spawn(EffectEvent effect, float scale = 1f)
        {
            var spec = Effects.Get(effect.Kind);
            var burst = new ParticleBurst(spec, effect.Point, _seed++ * 7919UL, scale);
            bool chunk = spec.Look == ParticleLook.Chunk;
            var multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = chunk ? _cube : _quad,
            };
            multimesh.InstanceCount = burst.Count;
            var instance = new MultiMeshInstance3D
            {
                Multimesh = multimesh,
                MaterialOverride = MaterialFor(spec),
                CastShadow = chunk ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
                ExtraCullMargin = 20f,
            };
            AddChild(instance);
            var live = new Live { Burst = burst, Instance = instance };
            _live.Add(live);
            Draw(live, GetViewport().GetCamera3D());
        }

        public override void _Process(double delta)
        {
            var camera = GetViewport().GetCamera3D();
            for (int i = _live.Count - 1; i >= 0; i--)
            {
                var live = _live[i];
                if (!live.Burst.Step((float)delta))
                {
                    live.Instance.QueueFree();
                    _live.RemoveAt(i);
                    continue;
                }
                Draw(live, camera);
            }
        }

        static void Draw(Live live, Camera3D camera)
        {
            var burst = live.Burst;
            var multimesh = live.Instance.Multimesh;
            Basis facing = camera?.GlobalBasis ?? Basis.Identity;
            bool chunk = burst.Spec.Look == ParticleLook.Chunk;
            bool feather = burst.Spec.Look == ParticleLook.Feather;
            for (int i = 0; i < burst.Count; i++)
            {
                if (!burst.Alive(i))
                {
                    multimesh.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero));
                    continue;
                }
                float size = burst.SizeOf(i);
                Basis basis;
                if (chunk)
                {
                    Vector3 axis = burst.SpinAxis(i).ToGodot().Normalized();
                    basis = new Basis(axis, burst.RotationOf(i)).Scaled(new Vector3(size, size * 0.7f, size * 0.85f));
                }
                else
                {
                    var spin = new Basis(Vector3.Back, burst.RotationOf(i));
                    basis = (facing * spin).Scaled(feather ? new Vector3(size * 0.35f, size, size) : Vector3.One * size);
                }
                multimesh.SetInstanceTransform(i, new Transform3D(basis, burst.Position[i].ToGodot()));
                Rgb c = burst.ColorOf(i);
                multimesh.SetInstanceColor(i, new Color(c.R, c.G, c.B, burst.AlphaOf(i)));
            }
        }

        Material MaterialFor(EffectSpec spec)
        {
            string key = spec.Look + (spec.Glow ? "+glow" : "");
            if (_materials.TryGetValue(key, out var material))
                return material;
            if (spec.Look == ParticleLook.Chunk)
            {
                material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1f };
            }
            else
            {
                byte[] pixels = spec.Look switch
                {
                    ParticleLook.Puff => Textures.Puff(),
                    ParticleLook.Star => Textures.Star(),
                    _ => Textures.SoftDot(),
                };
                var image = Image.CreateFromData(64, 64, false, Image.Format.Rgba8, pixels);
                image.GenerateMipmaps();
                var standard = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    VertexColorUseAsAlbedo = true,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    AlbedoTexture = ImageTexture.CreateFromImage(image),
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                    NoDepthTest = false,
                    DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                };
                if (spec.Glow)
                {
                    standard.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
                    standard.AlbedoColor = new Color(2.2f, 2.2f, 2.2f); // HDR, so glow picks it up
                }
                material = standard;
            }
            _materials[key] = material;
            return material;
        }
    }
}
