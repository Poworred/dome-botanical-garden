// 360° 视频版的地面：全黑漫反射，放在用户真实的地板高度。
// 每个地面点找到最近的屏下沿位置，取那一段屏面下部的颜色（全景的高 mip 级别，相当于大范围模糊），
// 按离墙距离指数衰减——屏幕的光“溢”到地上，屏和地面接上；再加一点整张全景的平均色做环境光。
// 墙的平面轮廓是半胶囊：中段直线 + 两头半圆（DomeGeometry）。
Shader "Mushroom/FloorVideo"
{
    Properties
    {
        _MainTex ("Equirect", 2D) = "black" {}
        _R ("Cap radius (m)", Float) = 14.28
        _L ("Straight length (m)", Float) = 11.08
        _EyeH ("Design eye height (m)", Float) = 1.8
        _SpillDist ("Spill falloff (m)", Float) = 2.4
        _Spill ("Spill strength", Float) = 0.3
        _Amb ("Ambient", Float) = 0.03
        _Mip ("Spill blur (mip)", Float) = 7
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _R, _L, _EyeH, _SpillDist, _Spill, _Amb, _Mip;
                float4x4 _DomeW2L;   // 世界 → 穹顶局部（脚本对齐后写入）
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.posWS = p.positionWS;
                return o;
            }

            float2 EquirectUV(float3 d)
            {
                return float2(0.5 + atan2(d.x, d.z) / (2.0 * PI), 0.5 + asin(clamp(d.y, -1.0, 1.0)) / PI);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 lp = mul(_DomeW2L, float4(i.posWS, 1.0)).xyz;
                float hl = _L * 0.5;
                float2 c = float2(clamp(lp.x, -hl, hl), 0.0);
                float2 v = lp.xz - c;
                float r = length(v);
                float2 dir = r > 1e-3 ? v / r : float2(0.0, 1.0);
                float d = max(0.0, _R - r);
                // 最近那段墙离地 0.6 m 处，从设计视点看过去的方向
                float3 wp = float3(c.x + dir.x * _R, 0.6, dir.y * _R);
                float3 wall = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, EquirectUV(normalize(wp - float3(0.0, _EyeH, 0.0))), _Mip).rgb;
                float3 amb = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, float2(0.5, 0.55), 11.0).rgb;
                float3 col = wall * _Spill * exp(-d / _SpillDist) + amb * _Amb;
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
