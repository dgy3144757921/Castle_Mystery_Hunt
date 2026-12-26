Shader "Chime/Astral Glass"
{
    Properties
    {
        [MainColor] _BaseColor ("Core", Color) = (0.10, 0.52, 0.70, 1)
        [HDR] _RimColor ("Edge", Color) = (0.40, 1.35, 1.8, 1)
        [MainTexture] _BaseMap ("Inclusion", 2D) = "white" {}
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _RimColor;
            CBUFFER_END
            struct Input
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolators
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Interpolators Vert(Input i)
            {
                Interpolators o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }
            half4 Frag(Interpolators i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 reflection = reflect(-v, n);
                float rim = 1 - saturate(dot(n, v));
                float2 uv = TransformWorldToViewDir(n).xy * 0.505 + 0.5;
                uv.y += 0.025 * sin(_Time.y * 0.65 + uv.x * 6.28);
                half3 interior = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
                half spec = saturate(dot(reflection, normalize(float3(0.52, 0.85, -0.31))));
                half3 c = _BaseColor.rgb * (0.22 + 0.16 * sin(_Time.y)) + interior * half3(0.32,0.93,1.34);
                c += _RimColor.rgb * (pow(rim, 3) + 0.13 * pow(1-rim, 8));
                c += 1.6 * pow(spec, 41) + 2.5 * pow(spec, 127);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
