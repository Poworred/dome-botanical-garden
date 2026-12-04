// 穹顶屏上的演出画面（天空 + 顶部图案），按菩萨 demo 的段落逐段实时算。
// ShowController 每帧给出：当前段 _SkyB、上一段 _SkyA、交叉淡化 _SkyMix、本段已过时间 _PhaseT、转场闪白、最近几次底鼓。
// 所有图案都按场心视点（离屏下沿 1.8 m）的方向或画布坐标算：站在场心看是正的。
// 段号：0 黑场 1 草地 2 风雨 3 酸性 4 白光环 5 六边形 6 焦散 7 流光线 8 品红太阳 9 光轨 10 星系 11 晨光
Shader "Mushroom/DomeShow"
{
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
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "DomeCommon.hlsl"

            float _SkyA, _SkyB, _SkyMix, _PhaseT, _Flash, _SkyGain;
            float4 _FlashCol;
            float4 _KickT;   // 最近 4 次底鼓距今秒数（没有则 99）
            float _KickIdx;  // 最近一次底鼓的序号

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
                float3 lp : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.lp = v.positionOS.xyz;
                return o;
            }

            struct SkyIn
            {
                float3 d;   // 场心视点看过去的方向（穹顶局部，E 面 +Z）
                float e;    // 仰角正弦
                float2 q;   // 立体投影：天顶 0，视平线半径 1
                float X;    // 沿屏下沿的米数（0–111.85，首尾相接）
                float S;    // 从平顶中线沿屏往下的米数（0–19.65）
            };

            float3 Grad3(float e, float3 cH, float3 cM, float3 cZ, float eM)
            {
                float3 a = lerp(cH, cM, smoothstep(0.0, eM, e));
                return lerp(a, cZ, smoothstep(eM, 1.0, e));
            }

            float Stars(float3 d, float k, float size, float density, float tw)
            {
                float3 p = d * k;
                float3 c = floor(p);
                float3 f = frac(p) - 0.5;
                float3 h = Hash33b(c);
                float3 o = (h - 0.5) * 0.5;
                float r = length(f - o);
                float on = step(1.0 - density, h.x);
                float twk = lerp(1.0, 0.55 + 0.45 * sin(_MTime * (1.5 + 5.0 * h.z) + h.y * 50.0), tw);
                return on * (0.35 + 0.65 * h.y) * twk * (1.0 - smoothstep(size * 0.3, size, r));
            }

            float Chord(float3 a, float3 b) { return sqrt(max(0.0, 2.0 - 2.0 * dot(a, b))); }

            // 0 黑场：稀疏星点
            float3 SkyVoid(SkyIn s)
            {
                return Stars(s.d, 90.0, 0.22, 0.25, 0.6) * float3(0.7, 0.75, 0.9) * 0.55 + S3(1, 1, 2);
            }

            // 1 草地：场馆先亮成灰白，再转成亮绿天
            float3 SkyMeadow(SkyIn s)
            {
                float g = smoothstep(1.2, 3.6, _MTime);
                float3 white = Grad3(s.e, S3(214, 210, 216), S3(196, 196, 204), S3(176, 178, 188), 0.5);
                float3 green = Grad3(s.e, S3(214, 214, 204), S3(122, 204, 62), S3(62, 182, 20), 0.42);
                float3 c = lerp(white, green, g);
                c *= 0.92 + 0.16 * Fbm2(s.q * 2.2 + float2(_MTime * 0.01, 0.0));
                float dr = s.S - FLATM;
                c *= 1.0 - 0.08 * exp(-dr * dr / 0.05);
                return c;
            }

            // 2 风雨：靛蓝天 + 斜雨，军鼓/拍手打闪；后段雨变成高速流光
            float3 SkyStorm(SkyIn s)
            {
                float3 c = Grad3(s.e, S3(160, 150, 206), S3(70, 70, 182), S3(28, 28, 128), 0.4);
                float boost = smoothstep(17.0, 19.0, _PhaseT);
                const float cols = 640.0;
                const float cw = PERIM / cols;
                float u = s.X + s.S * 0.3;
                float ci = floor(u / cw);
                float h = Hash11(ci * 0.37 + 1.3);
                float h2 = Hash11(ci * 1.91 + 7.7);
                float cu = (frac(u / cw) - 0.5) * cw;
                float speed = lerp(9.0, 26.0, boost) + 6.0 * h;
                float L = lerp(1.4, 4.5, boost) + 2.0 * h2;
                float f = frac((s.S - _MTime * speed) / (L * 2.2) + h * 17.0);
                float dash = smoothstep(0.0, 0.06, f) * (1.0 - smoothstep(0.1, 0.45, f));
                float fw = fwidth(u) + 1e-4;
                float lin = 1.0 - smoothstep(0.01, 0.01 + fw * 1.2, abs(cu));
                float rain = lin * dash * step(0.4, h2) * smoothstep(2.5, 5.5, s.S);
                c += rain * float3(0.6, 0.65, 1.0) * lerp(0.8, 1.8, boost);
                c += _MSnare * _MSnare * float3(0.9, 0.9, 1.25) * 0.85;
                return c;
            }

            float3 RingDir(float idx)
            {
                float a = Hash11(idx * 1.7 + 0.3) * 6.2831853;
                float el = 0.25 + Hash11(idx * 3.1 + 1.1) * 0.9;
                return float3(sin(a) * cos(el), sin(el), cos(a) * cos(el));
            }

            // 3 酸性：黑天繁星 + 荧光绿环（每次底鼓在天上一处炸开一圈）+ 两处同心靶环
            float3 SkyAcid(SkyIn s)
            {
                float3 c = S3(1, 3, 1);
                c += Stars(s.d, 75.0, 0.22, 0.45, 0.7) * float3(0.8, 1.0, 0.8) * (0.6 + 0.8 * _MHat);
                [unroll] for (int j = 0; j < 4; j++)
                {
                    float since = _KickT[j];
                    if (since < 3.0)
                    {
                        float3 e = RingDir(_KickIdx - j);
                        float a = Chord(s.d, e);
                        float R = 0.04 + since * 0.5;
                        float w = 0.008 + since * 0.012;
                        float x1 = (a - R) / w, x2 = (a - R * 0.62) / (w * 0.8);
                        float ring = exp(-x1 * x1) + 0.5 * exp(-x2 * x2);
                        c += ring * exp(-since * 1.3) * float3(0.4, 2.6, 0.25) * 1.4;
                    }
                }
                [unroll] for (int k = 0; k < 2; k++)
                {
                    float3 e = RingDir(100.0 + k * 7.0);
                    float a = Chord(s.d, e);
                    float ra = a * 18.0 - _MTime * 0.8;
                    float t3 = abs(frac(ra) - 0.5);
                    float fw = fwidth(ra) + 1e-4;
                    float rings = (1.0 - smoothstep(0.0, 0.08 + fw, t3)) * (1.0 - smoothstep(0.12, 0.25, a));
                    c += rings * float3(0.3, 2.0, 0.2) * (0.5 + 1.0 * _MBassNote);
                }
                return c;
            }

            // 4 白光环：平顶边一圈白光 + 沿墙往下的放射肋线（底鼓闪、踩镲追光）
            float3 SkyLattice(SkyIn s)
            {
                float3 c = Grad3(s.e, S3(30, 33, 36), S3(18, 20, 22), S3(10, 11, 12), 0.5);
                c += Stars(s.d, 85.0, 0.2, 0.3, 0.5) * 0.35;
                float dr = s.S - FLATM;
                float fw = fwidth(s.S) + 1e-4;
                float ring = 1.0 - smoothstep(0.1, 0.1 + fw * 1.5, abs(dr));
                float glow = exp(-dr * dr / 0.5);
                float kick = 1.0 + 1.5 * _MKick;
                c += ring * float3(3.2, 3.2, 3.4) * kick + glow * float3(0.35, 0.37, 0.4) * kick;
                const float sp = PERIM / 48.0;
                float xr = abs(frac(s.X / sp) - 0.5) * sp;
                float fwx = fwidth(s.X) + 1e-4;
                float rib = 1.0 - smoothstep(0.035, 0.035 + fwx * 1.5, xr);
                float along = smoothstep(FLATM - 0.05, FLATM + 0.3, s.S) * (1.0 - smoothstep(7.0, 13.5, s.S));
                float chase = 0.55 + 0.45 * cos(6.2831853 * (s.X / PERIM * 3.0 - _MTime * 0.5));
                c += rib * along * chase * float3(2.2, 2.2, 2.4) * (0.8 + 0.6 * _MHat);
                return c;
            }

            float HexEdge(float2 p, out float2 id)
            {
                const float2 r = float2(1.0, 1.7320508);
                const float2 h = r * 0.5;
                float2 a = (p - r * floor(p / r)) - h;
                float2 pb = p - h;
                float2 b = (pb - r * floor(pb / r)) - h;
                float2 gv = dot(a, a) < dot(b, b) ? a : b;
                id = p - gv;
                float2 ag = abs(gv);
                float dist = max(dot(ag, normalize(r)), ag.x);
                return 0.5 - dist;
            }

            // 5 六边形：紫蓝天 + 六边形网格，按拍随机点亮格子
            float3 SkyHex(SkyIn s)
            {
                float3 c = Grad3(s.e, S3(84, 56, 200), S3(56, 38, 176), S3(40, 26, 150), 0.45);
                c += Stars(s.d, 80.0, 0.2, 0.35, 0.6) * 0.5;
                float2 p = s.q * 8.0;
                float2 id;
                float ed = HexEdge(p, id);
                float fw = fwidth(p.x) + fwidth(p.y) + 1e-4;
                float lin = 1.0 - smoothstep(0.02, 0.02 + fw, ed);
                float beat = floor(_MTime / 0.46620);
                float lit = step(0.9, Hash12(id * 1.37 + beat * 0.37)) * (0.4 + 1.2 * _MHat);
                c += lin * float3(0.35, 0.4, 1.4) * (0.55 + 0.6 * _MKick);
                c += lit * smoothstep(0.02, 0.12, ed) * float3(0.25, 0.3, 1.2) * 0.6;
                return c;
            }

            // 水面焦散（迭代扭曲）
            float Caustic(float2 p, float t)
            {
                float2 i = p;
                float c = 1.0;
                const float inten = 0.005;
                [unroll] for (int n = 0; n < 4; n++)
                {
                    float tt = t * (1.0 - (3.5 / float(n + 1)));
                    i = p + float2(cos(tt - i.x) + sin(tt + i.y), sin(tt - i.y) + cos(tt + i.x));
                    c += 1.0 / length(float2(p.x / (sin(i.x + tt) / inten), p.y / (cos(i.y + tt) / inten)));
                }
                c /= 4.0;
                c = 1.17 - pow(abs(c), 1.4);
                return pow(abs(c), 8.0);
            }

            // 6 焦散：顶上一大片水面光纹 + 沿墙落下的光柱
            float3 SkyCaustic(SkyIn s)
            {
                float3 c = Grad3(s.e, S3(3, 22, 18), S3(6, 40, 34), S3(10, 58, 50), 0.45);
                float r = length(s.q);
                float pmask = 1.0 - smoothstep(0.25, 0.85, r);
                if (pmask > 0.001)
                {
                    // 原来亮度 ×1.7、不封顶，头显里整片过曝成白；改成纹路本身 0.2–0.6，只有交汇的亮点才进泛光
                    float k = min(Caustic(s.q * 5.5 + 30.0, _MTime * 0.45), 2.0);
                    c += k * pmask * float3(0.1, 0.55, 0.45) * (0.8 + 0.5 * _MKick);
                    c += pmask * float3(0.01, 0.07, 0.06);
                }
                float2 hz = normalize(s.d.xz + 1e-5);
                float sh = Noise2(hz * 9.0 + float2(_MTime * 0.25, 3.0));
                float shafts = sh * sh * sh * smoothstep(3.5, 6.0, s.S) * (1.0 - smoothstep(9.0, 16.0, s.S));
                c += shafts * float3(0.1, 0.6, 0.5) * 0.7;
                return c;
            }

            // 7 流光线：黑天上的流动等值线，开头金色、随后转银白；段尾收拢成同心圆
            float3 SkyFlow(SkyIn s)
            {
                float3 c = Grad3(s.e, S3(14, 14, 14), S3(8, 8, 8), S3(5, 5, 5), 0.5);
                float2 q = s.q * 2.4;
                float conv = smoothstep(11.5, 14.5, _PhaseT);
                // 扭曲场用三角函数（便宜），等值线只用两层噪声：原来三次 Fbm（9 次噪声）在头显上只有 62–70 帧
                float tt = _MTime;
                float2 w = float2(sin(q.y * 1.7 + tt * 0.30) + sin(q.x * 0.9 - tt * 0.20),
                                  cos(q.x * 1.3 - tt * 0.25) + sin(q.y * 1.1 + tt * 0.17)) * 0.6;
                float n = (Noise2(q * 1.1 + w) + 0.5 * Noise2(q * 2.3 + w * 1.3 + 7.0)) * 3.4;
                n = lerp(n, length(s.q) * 9.0 - tt * 0.6, conv);
                float f = abs(frac(n) - 0.5);
                float fw = fwidth(n) + 1e-4;
                float lin = 1.0 - smoothstep(0.0, fw * 1.6 + 0.012, f);
                float3 lc = lerp(float3(2.2, 1.4, 0.35), float3(1.7, 1.7, 1.8), smoothstep(0.8, 3.0, _PhaseT));
                c += lin * lc * (0.75 + 0.6 * _MSnare);
                c += Stars(s.d, 90.0, 0.2, 0.25, 0.5) * 0.3;
                return c;
            }

            // 8 品红太阳：一颗缓慢移动的亮核 + 十四道旋转的激光
            float3 SkySun(SkyIn s)
            {
                float3 c = Grad3(s.e, S3(60, 6, 30), S3(36, 4, 22), S3(22, 2, 16), 0.4);
                float az = 0.35 + 0.9 * sin(_PhaseT * 0.07);
                float el = 0.55 + 0.25 * sin(_PhaseT * 0.11 + 1.0);
                float3 sd = float3(sin(az) * cos(el), sin(el), cos(az) * cos(el));
                float cd = dot(s.d, sd);
                float a = Chord(s.d, sd);
                float3 bx = normalize(cross(sd, float3(0.0, 1.0, 0.0)));
                float3 by = cross(bx, sd);
                float ang = atan2(dot(s.d, by), dot(s.d, bx));
                const float n = 14.0;
                float rr = abs(frac(ang / 6.2831853 * n + _PhaseT * 0.03) - 0.5) / n * 6.2831853;
                float wd = rr * a;
                float fw = fwidth(wd) + 1e-4;
                float ray = (1.0 - smoothstep(0.0025, 0.0025 + fw * 1.5, wd)) * smoothstep(0.03, 0.08, a) * exp(-a * 0.9) * step(-0.3, cd);
                float halo = exp(-a * a / 0.0012) * 7.0 + exp(-a * a / 0.02) * 1.0;
                float kick = 1.0 + 1.6 * _MKick;
                c += ray * float3(2.4, 0.18, 0.7) * kick * 1.4;
                c += halo * float3(1.8, 1.2, 1.6) * kick;
                c += Stars(s.d, 80.0, 0.2, 0.3, 0.5) * 0.3;
                return c;
            }

            // 9 光轨：暗场里几道沿大圆飞行、拖着长尾的白光
            float3 SkyTrails(SkyIn s)
            {
                float3 c = Grad3(s.e, S3(12, 13, 15), S3(6, 7, 8), S3(3, 3, 4), 0.5);
                const float sp = PERIM / 24.0;
                float xr = abs(frac(s.X / sp) - 0.5) * sp;
                float fwx = fwidth(s.X) + 1e-4;
                c += (1.0 - smoothstep(0.02, 0.02 + fwx * 1.5, xr)) * smoothstep(FLATM, FLATM + 1.0, s.S) * 0.025;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float3 h = Hash33b(float3(k * 7.1 + 1.0, 3.3, 9.7));
                    float3 nrm = normalize(h - 0.5 + float3(0.0, 0.6, 0.0));
                    float3 ax = normalize(cross(nrm, float3(0.3, 0.1, 1.0)));
                    float3 ay = cross(nrm, ax);
                    float dist = abs(dot(s.d, nrm));
                    float fw = fwidth(dist) + 1e-4;
                    if (dist < 0.08)   // 离这道光轨远的像素不算方位角
                    {
                        float lin = (1.0 - smoothstep(0.002, 0.002 + fw * 1.5, dist)) + 0.3 * exp(-dist * dist / 0.0004);
                        float ang = atan2(dot(s.d, ay), dot(s.d, ax));
                        float sgn = h.z > 0.5 ? 1.0 : -1.0;
                        float head = sgn * _PhaseT * (0.9 + 0.5 * h.y) + h.x * 6.2831853;
                        float dl = frac(sgn * (head - ang) / 6.2831853);
                        c += lin * exp(-dl * 7.0) * float3(2.2, 2.6, 2.8);
                    }
                }
                return c;
            }

            // 10 星系：天顶一团旋臂星系 + 密星 + 粉色星尘
            float3 SkyGalaxy(SkyIn s)
            {
                float3 c = S3(2, 2, 6);
                c += Stars(s.d, 70.0, 0.22, 0.5, 0.6) * float3(0.9, 0.9, 1.0) * (0.8 + 0.6 * _MHat);
                c += Stars(s.d, 140.0, 0.25, 0.4, 0.0) * float3(1.0, 0.6, 0.9) * 0.6;
                // 星系中心放在正前方（E 面）仰角 38°，平视往上就能看到；盘面压扁成椭圆，像斜着看的旋涡星系
                const float3 gz = float3(0.0, 0.6157, 0.7880);
                const float3 gx = float3(1.0, 0.0, 0.0);
                const float3 gy = float3(0.0, 0.7880, -0.6157);
                float dz = dot(s.d, gz);
                if (dz > 0.35)   // 只在星系附近算（原来全屏算 Fbm，头显上只有 63–73 帧）
                {
                    float2 q = float2(dot(s.d, gx), dot(s.d, gy) * 1.7) / dz;
                    float r = length(q);
                    float th = atan2(q.y, q.x);
                    float lr = log(r + 0.02) * 2.6;
                    float arms = cos(2.0 * (th - lr + _PhaseT * 0.05));
                    float fine = cos(6.0 * (th - lr * 1.1 + _PhaseT * 0.05));
                    float dust = Noise2(q * 7.0 + 3.0) * 0.65 + Noise2(q * 17.0 + 11.0) * 0.35;
                    float a = saturate(0.5 + 0.5 * arms);
                    float a2 = a * a;
                    float arm = a2 * a2 * a * exp(-r * 1.6) * (0.55 + 0.8 * dust) * (0.85 + 0.15 * fine);
                    float lane = saturate(1.0 - 0.6 * a2 * exp(-r * 1.2) * (1.0 - dust));
                    c *= lane;
                    c += arm * float3(0.6, 0.78, 1.3) * 2.0;
                    c += arm * dust * dust * float3(1.3, 0.3, 0.85) * 1.4;
                    c += exp(-r * r / 0.0025) * float3(4.0, 3.4, 2.2) + exp(-r / 0.07) * float3(1.4, 1.1, 0.6);
                }
                return c;
            }

            // 11 晨光：粉 → 天蓝 → 粉紫的渐变 + 天顶放射的柔光
            float3 SkyDawn(SkyIn s)
            {
                float3 c = Grad3(s.e, S3(240, 196, 200), S3(150, 182, 232), S3(206, 170, 216), 0.35);
                float r = length(s.q);
                float ang = atan2(s.q.y, s.q.x);
                float rays = pow(saturate(0.5 + 0.5 * cos(ang * 22.0 + 1.5 * sin(ang * 5.0 + _MTime * 0.2))), 6.0);
                c += rays * smoothstep(0.05, 0.5, r) * (1.0 - smoothstep(0.6, 1.0, r)) * float3(0.25, 0.22, 0.2);
                c *= 0.94 + 0.12 * Fbm2(s.q * 2.0 + float2(_MTime * 0.008, 0.0));
                c += exp(-r * r / 0.02) * float3(0.6, 0.55, 0.5);
                return c;
            }

            float3 Sky(float id, SkyIn s)
            {
                if (id < 0.5) return SkyVoid(s);
                if (id < 1.5) return SkyMeadow(s);
                if (id < 2.5) return SkyStorm(s);
                if (id < 3.5) return SkyAcid(s);
                if (id < 4.5) return SkyLattice(s);
                if (id < 5.5) return SkyHex(s);
                if (id < 6.5) return SkyCaustic(s);
                if (id < 7.5) return SkyFlow(s);
                if (id < 8.5) return SkySun(s);
                if (id < 9.5) return SkyTrails(s);
                if (id < 10.5) return SkyGalaxy(s);
                return SkyDawn(s);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                SkyIn s;
                s.d = normalize(i.lp - float3(0.0, EYEM, 0.0));
                s.e = s.d.y;
                s.q = s.d.xz / (1.0 + max(s.d.y, -0.9));
                s.X = i.uv.x * PERIM;
                s.S = (1.0 - i.uv.y) * SPANM;
                float3 c;
                if (_SkyMix >= 0.999) c = Sky(_SkyB, s);
                else if (_SkyMix <= 0.001) c = Sky(_SkyA, s);
                else c = lerp(Sky(_SkyA, s), Sky(_SkyB, s), _SkyMix);
                c += _FlashCol.rgb * _Flash;
                return half4(clamp(c * _SkyGain, 0.0, 48.0), 1.0);
            }
            ENDHLSL
        }
    }
}
