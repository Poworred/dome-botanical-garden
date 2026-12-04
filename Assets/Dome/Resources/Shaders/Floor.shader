// 全黑漫反射地面：不做镜面倒影，只把穹顶的光“溢”到地上。
// 溢光颜色由 ShowController 按当前段给出（_FloorSpill：靠墙处的颜色，a 为强度；_FloorAmb：整片的环境光），
// 按离墙距离指数衰减，底鼓时略微一亮。墙的平面轮廓是半胶囊：中段直线 + 两头半圆。
Shader "Mushroom/Floor"
{
    Properties
    {
        _R ("Cap radius (m)", Float) = 14.28
        _L ("Straight length (m)", Float) = 11.08
        _SpillDist ("Spill falloff (m)", Float) = 2.4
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
            #include "DomeCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _R, _L, _SpillDist;
            CBUFFER_END

            float4x4 _DomeW2L;   // 世界 → 穹顶局部（场心原点，E 面在 +Z）
            float4 _FloorSpill;
            float4 _FloorAmb;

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

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 lp = mul(_DomeW2L, float4(i.posWS, 1.0)).xyz;
                float hl = _L * 0.5;
                float2 c = float2(clamp(lp.x, -hl, hl), 0.0);
                float d = max(0.0, _R - length(lp.xz - c));
                float3 col = _FloorSpill.rgb * _FloorSpill.a * exp(-d / _SpillDist) * (0.85 + 0.3 * _MKick) + _FloorAmb.rgb;
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
