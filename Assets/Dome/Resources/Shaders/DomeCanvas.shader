// 穹顶画布：从 Texture2DArray 图集取色（画布横向切成若干片，每片两侧带重叠），
// 用连续的画布坐标求梯度，避免切片边界处出现接缝线。
Shader "Mushroom/DomeCanvas"
{
    Properties
    {
        _Atlas ("Canvas atlas (Texture2DArray)", 2DArray) = "" {}
        _HalfW ("Canvas width (atlas px)", Float) = 19632
        _SliceW ("Slice width", Float) = 3272
        _TileW ("Tile width incl. overlap", Float) = 3280
        _Overlap ("Overlap", Float) = 4
        _Slices ("Slices", Float) = 6
        _Brightness ("Brightness", Float) = 1
        _Saturation ("Saturation", Float) = 1
        _MipBias ("Blur (mip bias, reflection)", Float) = 0
        _FloorY ("Floor Y (reflection)", Float) = 0
        _FadeDepth ("Fade depth below floor (0 = off)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry-10" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma require 2darray
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "DomeCommon.hlsl"

            TEXTURE2D_ARRAY(_Atlas);
            SAMPLER(sampler_Atlas);

            CBUFFER_START(UnityPerMaterial)
                float _HalfW, _SliceW, _TileW, _Overlap, _Slices, _Brightness, _Saturation, _MipBias, _FloorY, _FadeDepth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float worldY : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                o.uv = v.uv;
                o.worldY = ws.y;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float px = frac(i.uv.x) * _HalfW;                 // 画布横坐标（图集像素）
                float slice = clamp(floor(px / _SliceW), 0, _Slices - 1);
                float lx = px - slice * _SliceW + _Overlap;
                float2 tuv = float2(lx / _TileW, i.uv.y);
                // 梯度用连续坐标算，切片交界不跳
                float2 g = float2(i.uv.x * _HalfW / _TileW, i.uv.y);
                float blur = exp2(_MipBias);
                float2 dx = ddx(g) * blur, dy = ddy(g) * blur;
                half3 c = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Atlas, sampler_Atlas, tuv, slice, dx, dy).rgb;
                half l = dot(c, half3(0.2126, 0.7152, 0.0722));
                c = lerp(l.xxx, c, _Saturation) * _Brightness;
                if (_FadeDepth > 0) c *= exp(-max(0, _FloorY - i.worldY) / _FadeDepth);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
