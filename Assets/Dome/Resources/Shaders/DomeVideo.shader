// 把菩萨的 360° 全景“放回”穹顶屏上：穹顶网格按场地实际尺寸（离场心约 14 米），
// 屏上每一点按“从设计视点（离屏下沿 1.8 m 的场心）看过去的方向”取全景的颜色。
// 从场心看和全景完全一样；但两只眼睛看到的是 14 米外一块真实的屏，有立体深度，
// 植物落在屏的距离上，不再像单目全景那样“贴在脸上”。屏下沿以下没有网格（换成真地面）。
Shader "Mushroom/DomeVideo"
{
    Properties
    {
        _MainTex ("Equirect", 2D) = "black" {}
        _EyeH ("Design eye height above screen bottom (m)", Float) = 1.8
        _Exposure ("Exposure", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+50" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _EyeH, _Exposure;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 lp : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.lp = v.positionOS.xyz;   // 穹顶局部坐标：E 面在 +Z（全景方位 0），屏下沿 y = 0
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.lp - float3(0.0, _EyeH, 0.0));
                float az = atan2(d.x, d.z);
                float el = asin(clamp(d.y, -1.0, 1.0));
                float2 uv = float2(0.5 + az / (2.0 * PI), 0.5 + el / PI);
                float2 duvx = ddx(uv), duvy = ddy(uv);
                duvx.x -= round(duvx.x); duvy.x -= round(duvy.x);   // atan2 接缝那一列不跳 mip
                half3 c = SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, uv, duvx, duvy).rgb;
                return half4(c * _Exposure, 1.0);
            }
            ENDHLSL
        }
    }
}
