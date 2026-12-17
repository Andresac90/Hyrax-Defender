using HyraxDefender.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HyraxDefender
{
    /// <summary>
    /// Lights a scene from the stage's look (core StageDef), using what URP does well:
    /// soft cascaded sun shadows, a cool fill light, a procedural sky with a sun disc,
    /// tri-colour ambient, distance fog and a post stack (ACES, bloom, colour grading,
    /// vignette, SSAO from the renderer). Mirrors Level.ApplyStageLook in the Godot build.
    /// </summary>
    public static class StageLook
    {
        public static void Apply(StageDef stage, Light sun, Camera camera, float fogScale = 1f)
        {
            Vector3 sunDirection = stage.SunDirection.ToUnity();
            sun.transform.rotation = Quaternion.LookRotation(sunDirection, Mathf.Abs(sunDirection.y) > 0.99f ? Vector3.forward : Vector3.up);
            sun.color = stage.SunColor.ToUnity();
            sun.intensity = stage.SunEnergy * 1.15f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.shadowBias = 0.03f;
            sun.shadowNormalBias = 0.3f;
            RenderSettings.sun = sun;

            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = stage.FillColor.ToUnity();
            fill.intensity = stage.FillEnergy;
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.LookRotation(new Vector3(-sunDirection.x, -0.45f, -sunDirection.z).normalized);

            // Loaded from Resources so the built-in sky shader ships in player builds.
            var sky = new Material(Resources.Load<Material>("Materials/Sky"));
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_SunSizeConvergence", 6f);
            sky.SetFloat("_AtmosphereThickness", 0.75f);
            sky.SetColor("_SkyTint", Color.Lerp(stage.SkyTop.ToUnity(), Color.white, 0.35f));
            sky.SetColor("_GroundColor", stage.SkyHorizon.ToUnity());
            sky.SetFloat("_Exposure", 1.15f);
            RenderSettings.skybox = sky;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = stage.SkyTop.ToUnity() * stage.AmbientEnergy;
            RenderSettings.ambientEquatorColor = stage.SkyHorizon.ToUnity() * stage.AmbientEnergy;
            RenderSettings.ambientGroundColor = stage.SkyGround.ToUnity() * stage.AmbientEnergy;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(stage.FogColor.ToUnity(), stage.SkyHorizon.ToUnity(), 0.5f);
            RenderSettings.fogDensity = stage.FogDensity * 2.2f * fogScale;

            if (camera != null)
            {
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.allowHDR = true;
                var data = camera.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.renderShadows = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
            }
            AddPostStack();
        }

        static void AddPostStack()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.65f);
            var grade = profile.Add<ColorAdjustments>(true);
            grade.postExposure.Override(0.35f);
            grade.contrast.Override(8f);
            grade.saturation.Override(18f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.45f);
            var lift = profile.Add<LiftGammaGain>(true);
            lift.lift.Override(new Vector4(0.98f, 0.99f, 1.03f, 0.02f)); // a touch of cool blue in the darks, like the toon shadows

            var volume = new GameObject("StageVolume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.sharedProfile = profile;
        }
    }
}
