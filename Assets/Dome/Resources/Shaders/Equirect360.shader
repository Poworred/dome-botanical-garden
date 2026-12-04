// 360° 单目全景（等距柱状）：按视线方向从全景图取色，画在包住头部的大球内侧。
// 菩萨的全景约定：正中一列是方位 0（E 墙，局部 +Z），往右是 +X；最上面一行是头顶。
// _FloorDim：屏下沿（仰角 −6.7°）以下的亮度，1 = 照原样（菩萨的 --floor 1），0 = 全黑。
Shader "Mushroom/Equirect360"
{
    Properties
    {
        _MainTex ("Equirect", 2D) = "black" {}
        _FloorDim ("Below screen edge brightness", Range(0, 1)) = 1
        _Exposure ("Exposure", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _FloorDim, _Exposure;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dirOS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dirOS = v.positionOS.xyz;   // 球心在头部：局部坐标就是方向（球的旋转决定全景朝向）
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.dirOS);
                float az = atan2(d.x, d.z);                          // 0 = 局部 +Z（E 墙），右手边为正
                float el = asin(clamp(d.y, -1.0, 1.0));
                float2 uv = float2(0.5 + az / (2.0 * PI), 0.5 + el / PI);
                // 横向接缝处用连续的 u 求梯度，避免 atan2 跳变那一列出现一条细线
                float2 duvx = ddx(uv), duvy = ddy(uv);
                duvx.x -= round(duvx.x); duvy.x -= round(duvy.x);
                half3 c = SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, uv, duvx, duvy).rgb;
                float edge = radians(-6.7);
                c *= lerp(_FloorDim, 1.0, smoothstep(edge - 0.03, edge, el));
                return half4(c * _Exposure, 1.0);
            }
            ENDHLSL
        }
    }
}
