// 屏上花园的植物：Garden.cs 生成的网格贴着穹顶屏面。
// 顶点里带：植物根部位置、生长开始时间、植物编号、调色槽、离根高度、摇摆系数。
// 生长：从根部按 EaseOutBack 放大出来；摇摆：沿屏面切向，离根越高摆得越多，幅度跟混音能量走。
// 外观：ShowController 按段混合后写入的一组全局参数（自然色 / 调色板 / 单色 / 压暗 / 描边 / 自发光）。
Shader "Mushroom/Plant"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "DomeCommon.hlsl"

            float _PNat, _PLit, _PPal, _PMonoW, _PDark, _PRimPow, _PRimPal, _PEmit, _PSway, _PWind, _PBright, _PCaustic, _PLightning;
            float4 _PAmb, _PKey, _PPalA, _PPalB, _PPalC, _PMono, _PRim;
            float _GrowDur;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;   // xyz 沿屏面切向（摇摆方向），w 调色槽
                float4 color : COLOR;         // rgb 自然色（线性），a 自发光倾向
                float4 uv0 : TEXCOORD0;       // 横向 -1..1，纵向 0..1，是否扁平，材质类
                float4 uv1 : TEXCOORD1;       // 归一化高度，植物编号，生长开始时间，离根高度（米）
                float4 uv2 : TEXCOORD2;       // 根部位置，摇摆系数
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 nrmWS : TEXCOORD1;
                float3 tanWS : TEXCOORD2;
                float4 color : TEXCOORD3;
                float4 uv0 : TEXCOORD4;
                float4 misc : TEXCOORD5;   // 编号，调色槽，生长进度，归一化高度
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float EaseOutBack(float x)
            {
                const float c1 = 1.70158;
                const float c3 = c1 + 1.0;
                float y = x - 1.0;
                return 1.0 + c3 * y * y * y + c1 * y * y;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = v.positionOS.xyz;
                float3 base = v.uv2.xyz;
                float id = v.uv1.y;
                float g = saturate((_MTime - v.uv1.z) / _GrowDur);
                float s = g > 0.0 ? EaseOutBack(g) : 0.0;
                s *= 1.0 + 0.03 * _MKick;
                p = base + (p - base) * s;
                float hm = v.uv1.w * s;
                float ph = id * 6.2831853 + (base.x + base.z) * 0.23;
                float wave = sin(_MTime * _PWind + ph) + 0.35 * sin(_MTime * _PWind * 2.3 + ph * 1.7);
                float amp = _PSway * v.uv2.w * (0.55 + 0.9 * _MEnergy) * hm * hm / (2.0 + hm);
                p += v.tangentOS.xyz * wave * amp;
                float3 ws = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(ws);
                o.posWS = ws;
                o.nrmWS = TransformObjectToWorldNormal(v.normalOS);
                o.tanWS = TransformObjectToWorldDir(v.tangentOS.xyz);
                o.color = v.color;
                o.uv0 = v.uv0;
                o.misc = float4(id, v.tangentOS.w, g, v.uv1.x);
                return o;
            }

            float3 Pal(float slot) { return slot < 0.5 ? _PPalA.rgb : (slot < 1.5 ? _PPalB.rgb : _PPalC.rgb); }

            float CausticLight(float3 p, float t)
            {
                float2 q = p.xz * 0.9 + p.y * 0.35;
                float a = sin(q.x * 1.7 + sin(q.y * 1.3 + t) * 1.6 + t * 0.7);
                float b = sin(q.y * 1.9 + sin(q.x * 1.1 - t * 0.8) * 1.4 - t * 0.5);
                return pow(saturate(1.0 - abs(a * b)), 10.0);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 V = normalize(GetCameraPositionWS() - i.posWS);
                // 开了 MSAA 后，细小三角形边缘的像素会把顶点属性外推到三角形之外：
                // 法线可能接近零、颜色可能变负（负数开方 = NaN，泛光会把它放大成一团白光），这里一律先兜住
                float3 N = i.nrmWS;
                N = dot(N, N) > 1e-8 ? normalize(N) : V;
                if (dot(N, V) < 0.0) N = -N;
                float3 T = i.tanWS;
                T = dot(T, T) > 1e-8 ? normalize(T) : float3(1.0, 0.0, 0.0);
                float3 L = normalize(float3(0.0, 0.8, 0.0) + V * 0.55 + T * 0.25);
                float mat = i.uv0.w;
                float flat = i.uv0.z;
                float3 base = max(i.color.rgb, 0.0);
                float glow = saturate(i.color.a);
                float diff = saturate(dot(N, L) * 0.6 + 0.4);
                float gloss = (mat > 1.5 && mat < 2.5) ? 1.0 : 0.0;
                float spec = pow(saturate(dot(N, normalize(L + V))), 32.0) * gloss;
                float nv = saturate(dot(N, V));
                float fres = pow(1.0 - nv, _PRimPow);
                float edge = smoothstep(0.5, 1.0, abs(i.uv0.x));
                float rimT = flat > 0.5 ? max(edge, fres * 0.4) : fres;
                float lum = max(dot(base, float3(0.2126, 0.7152, 0.0722)), 0.0);
                float3 pal = Pal(i.misc.y);
                float3 nat = base * (_PAmb.rgb + _PKey.rgb * diff * _PLit) + spec * _PKey.rgb * 0.7;
                float3 fill = nat * _PNat
                            + pal * _PPal * (0.3 + 1.1 * sqrt(lum)) * (0.6 + 0.4 * diff)
                            + _PMono.rgb * _PMonoW * (0.15 + 1.3 * sqrt(lum)) * diff;
                fill *= 1.0 - _PDark;
                float3 rimC = lerp(_PRim.rgb, pal * (0.5 + 0.5 * length(_PRim.rgb)), _PRimPal);
                float3 col = fill + rimT * rimC;
                col += glow * _PEmit * lerp(base * 1.5, pal, saturate(_PPal)) * (0.7 + 0.7 * _MKick);
                float gp = saturate(i.misc.z);
                col += gp * (1.0 - gp) * 4.0 * float3(0.5, 1.0, 0.6) * 0.25;
                col += _PLightning * _MSnare * _MSnare * (0.4 + rimT) * float3(1.2, 1.2, 1.6);
                if (_PCaustic > 0.01)
                    col += _PCaustic * CausticLight(i.posWS, _MTime * 0.9) * float3(0.2, 1.3, 1.0) * (0.4 + 0.6 * diff);
                return half4(clamp(col * _PBright, 0.0, 32.0), 1.0);
            }
            ENDHLSL
        }
    }
}
