// Hyrax Defender toon look (same model as godot/assets/shaders/toon.gdshader):
// soft two-tone light, shadows tinted cool blue-grey instead of black, a rim light,
// optional vertex colours, triplanar textures, flat facets and an inverted-hull outline.
Shader "Hyrax Defender/Toon"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (1,1,1,1)
        _BaseMap ("Texture", 2D) = "white" {}
        _UseVertexColor ("Use vertex colour", Float) = 0
        _Triplanar ("Triplanar (world)", Float) = 0
        _UVScale ("UV scale", Vector) = (1,1,1,0)
        _FlatShading ("Flat facets", Float) = 0
        _ShadowTint ("Shadow tint", Color) = (0.64, 0.68, 0.84, 1)
        _ShadowLight ("Shadow light", Float) = 0.5
        _BandSoftness ("Band softness", Float) = 0.15
        _RimStrength ("Rim", Float) = 0.35
        _EmissionColor ("Emission", Color) = (0,0,0,1)
        _OutlineWidth ("Outline width", Float) = 0
        _OutlineColor ("Outline colour", Color) = (0.17, 0.1, 0.07, 1)
        _NoFog ("Ignore fog (sky)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _BaseMap_ST;
            float _UseVertexColor;
            float _Triplanar;
            float4 _UVScale;
            float _FlatShading;
            float4 _ShadowTint;
            float _ShadowLight;
            float _BandSoftness;
            float _RimStrength;
            float4 _EmissionColor;
            float _OutlineWidth;
            float4 _OutlineColor;
            float _NoFog;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 color : COLOR;
                float fog : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.color = v.color;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            float3 Band(Light light, float3 n, float3 viewDir)
            {
                float ndl = dot(n, light.direction);
                float lit = smoothstep(0.0, _BandSoftness, ndl) * smoothstep(0.2, 0.6, light.shadowAttenuation * light.distanceAttenuation);
                float3 shade = lerp(_ShadowTint.rgb * _ShadowLight, 1.0.xxx, lit);
                float rim = pow(1.0 - saturate(dot(n, viewDir)), 3.0) * _RimStrength * lit;
                return light.color * (shade + rim);
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                float3 n = normalize(i.normalWS);
                if (_FlatShading > 0.5)
                {
                    n = normalize(cross(ddy(i.positionWS), ddx(i.positionWS)));
                    if (dot(n, viewDir) < 0) n = -n;
                }

                float4 tex;
                if (_Triplanar > 0.5)
                {
                    float3 w = pow(abs(n), 4.0);
                    w /= (w.x + w.y + w.z);
                    float3 p = i.positionWS * _UVScale.xyz;
                    tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.zy) * w.x
                        + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.xz) * w.y
                        + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.xy) * w.z;
                }
                else
                {
                    tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv * _UVScale.xy);
                }
                float3 albedo = _BaseColor.rgb * tex.rgb;
                if (_UseVertexColor > 0.5)
                    albedo *= i.color.rgb;

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light main = GetMainLight(shadowCoord);
                float3 lighting = Band(main, n, viewDir);
                #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                for (uint li = 0; li < count; li++)
                {
                    Light extra = GetAdditionalLight(li, i.positionWS);
                    lighting += Band(extra, n, viewDir);
                }
                #endif
                float3 ambient = SampleSH(n);
                float3 color = albedo * (lighting + ambient) + _EmissionColor.rgb;
                if (_NoFog < 0.5)
                    color = MixFog(color, i.fog);
                return float4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float fog : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float scale = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
                float3 pos = v.positionOS.xyz + v.normalOS * _OutlineWidth / max(scale, 0.001);
                o.positionCS = _OutlineWidth > 0 ? TransformObjectToHClip(pos) : float4(0, 0, 0, 0);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                return float4(_NoFog > 0.5 ? _OutlineColor.rgb : MixFog(_OutlineColor.rgb, i.fog), 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Universal Render Pipeline/Lit"
}
