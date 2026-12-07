// Three-color gradient sky (Godot: ProceduralSkyMaterial top / horizon / ground colors).
Shader "Hyrax Defender/Gradient Sky"
{
    Properties
    {
        _TopColor ("Sky Top", Color) = (0.32, 0.55, 0.85, 1)
        _HorizonColor ("Horizon", Color) = (0.86, 0.79, 0.66, 1)
        _BottomColor ("Ground Bottom", Color) = (0.35, 0.28, 0.2, 1)
        _SkyCurve ("Sky Curve", Range(0.05, 2)) = 0.15
        _GroundCurve ("Ground Curve", Range(0.01, 2)) = 0.02
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _TopColor;
            float4 _HorizonColor;
            float4 _BottomColor;
            float _SkyCurve;
            float _GroundCurve;

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float y = normalize(i.dir).y;
                float3 sky = lerp(_HorizonColor.rgb, _TopColor.rgb, pow(saturate(y), _SkyCurve));
                float3 ground = lerp(_HorizonColor.rgb, _BottomColor.rgb, pow(saturate(-y), _GroundCurve));
                return float4(y >= 0 ? sky : ground, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
