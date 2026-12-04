#ifndef DOME_COMMON_INCLUDED
#define DOME_COMMON_INCLUDED

// 音乐驱动的全局变量（MushroomAudio 每帧写入）
float _MKick;      // 底鼓包络
float _MSnare;     // 军鼓/拍手包络
float _MHat;       // 踩镲包络
float _MBass;      // 贝斯响度
float _MBassNote;  // 贝斯音符包络
float _MKeys;      // 键盘音符包络
float _MEnergy;    // 混音能量
float _MBeat;      // 拍内相位
float _MBar;       // 小节内相位
float _MTime;      // 歌曲时间（秒）

// 场地常数（DomeGeometry）：屏下沿一圈 111.85 m；画布纵向 19.65 m（平顶中线 → 屏下沿）；平顶边在 3.82 m；视平线离屏下沿 1.8 m
#define PERIM 111.8505
#define SPANM 19.6530
#define FLATM 3.8200
#define EYEM 1.8

float3 Hash33(float3 p)
{
    p = float3(dot(p, float3(127.1, 311.7, 74.7)),
               dot(p, float3(269.5, 183.3, 246.1)),
               dot(p, float3(113.5, 271.9, 124.6)));
    return frac(sin(p) * 43758.5453123);
}

// 无三角函数的哈希（Dave Hoskins）
float Hash11(float p) { p = frac(p * 0.1031); p *= p + 33.33; p *= p + p; return frac(p); }
float Hash12(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}
float3 Hash33b(float3 p3)
{
    p3 = frac(p3 * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yxz + 33.33);
    return frac((p3.xxy + p3.yxx) * p3.zyx);
}

float Noise2(float2 p)
{
    float2 i = floor(p), f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash12(i), Hash12(i + float2(1, 0)), u.x),
                lerp(Hash12(i + float2(0, 1)), Hash12(i + float2(1, 1)), u.x), u.y);
}

float Fbm2(float2 p)
{
    float s = 0.0, a = 0.5;
    [unroll] for (int k = 0; k < 3; k++) { s += a * Noise2(p); p = p * 2.03 + 17.1; a *= 0.5; }
    return s / 0.875;
}

// 3D 细胞噪声：返回 (F1, F2, 细胞编号哈希)
float3 Worley3(float3 p)
{
    float3 ip = floor(p);
    float3 fp = frac(p);
    float f1 = 8.0, f2 = 8.0, id = 0.0;
    [unroll] for (int z = -1; z <= 1; z++)
    [unroll] for (int y = -1; y <= 1; y++)
    [unroll] for (int x = -1; x <= 1; x++)
    {
        float3 g = float3(x, y, z);
        float3 h = Hash33(ip + g);
        float3 d = g + h - fp;
        float dd = dot(d, d);
        if (dd < f1) { f2 = f1; f1 = dd; id = h.x; }
        else if (dd < f2) { f2 = dd; }
    }
    return float3(sqrt(f1), sqrt(f2), id);
}

float3 HueShift(float h)
{
    float3 k = float3(0.0, 0.333, 0.667);
    return saturate(abs(frac(h + k) * 6.0 - 3.0) - 1.0);
}

// sRGB 0–255 → 线性
float3 S3(float r, float g, float b) { return pow(float3(r, g, b) / 255.0, 2.2); }

#endif
