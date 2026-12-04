using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mushroom.Dome
{
    /// <summary>
    /// 菩萨场地的半胶囊 LED 穹顶（按《穹顶植物园 · 技术路线》）：
    /// 长 39.6 m（X 方向）、宽 28.6 m、高 9 m；两头是四分之一球，中间 11 m 直段是正对着的 E、J 两面；顶上是平的。
    /// 画布 39264 × 6899：横向沿屏下沿绕场一圈（−X 端 → E → +X 端 → J），纵向从平顶中线到屏下沿，约 351 像素/米。
    /// 竖墙剖面未知（等 geo.py），先用超椭圆近似：底部竖直、顶部水平接平顶；指数按画布结构拟合
    /// （平顶占 1341 行、墙占 5558 行），与文档里端球“6.2 m 处窄 14%、8.5 m 处窄 46%”的误差在几个百分点内。
    /// 坐标：E 面在 +Z（方位 0°），+X 端在 +X（90°），J 面在 −Z（180°）；原点在场心地面，屏下沿 y = baseY。
    /// </summary>
    public static class DomeGeometry
    {
        public const int CanvasW = 39264, CanvasH = 6899;
        public const int HorizonRow = 6267, FlatRow = 1341;
        // 十路表里的分段边界：−X 端 0–15744，E 15744–19632，+X 端 19632–35376，J 35376–39264
        const int CapPx = 15744, FacePx = 3888;
        public const float PxPerM = 351.04f; // 画布总宽 / 屏下沿周长（2×11 m + 2π×14.3 m）
        public const float Height = 9f;

        public static float CapR => CapPx / PxPerM / Mathf.PI;       // ≈14.28 m
        public static float FaceLen => FacePx / PxPerM;               // ≈11.08 m
        public static float FlatHalf => FlatRow / PxPerM;             // ≈3.82 m：平顶中线到平顶边
        public static float WallArc => (CanvasH - FlatRow) / PxPerM;  // ≈15.83 m：平顶边到屏下沿
        public static float EyeArc => (CanvasH - HorizonRow) / PxPerM; // 1.80 m：视平线离屏下沿

        static float _n = -1f;
        static readonly List<Vector2> _prof = new(); // 从平顶边往下：(r 到中轴距离, h 高度)
        static readonly List<float> _profS = new();

        static float ProfileR(float h, float n)
        {
            float a = CapR - FlatHalf;
            float k = Mathf.Pow(Mathf.Clamp01(h / Height), n);
            return FlatHalf + a * Mathf.Pow(Mathf.Max(0f, 1f - k), 1f / n);
        }

        static float ArcLen(float n, int steps = 2000)
        {
            float len = 0f, pr = CapR, ph = 0f;
            for (int i = 1; i <= steps; i++)
            {
                float h = Height * i / steps;
                float r = ProfileR(h, n);
                len += Mathf.Sqrt((r - pr) * (r - pr) + (h - ph) * (h - ph));
                pr = r; ph = h;
            }
            return len;
        }

        static void EnsureProfile()
        {
            if (_n > 0f) return;
            float lo = 1.5f, hi = 6f;
            for (int i = 0; i < 50; i++)
            {
                float m = 0.5f * (lo + hi);
                if (ArcLen(m) < WallArc) lo = m; else hi = m;
            }
            _n = 0.5f * (lo + hi);
            // 从平顶边（h=H）往下采样，按弧长建表
            _prof.Clear(); _profS.Clear();
            int steps = 3000;
            float s = 0f;
            Vector2 prev = new(ProfileR(Height, _n), Height);
            _prof.Add(prev); _profS.Add(0f);
            for (int i = 1; i <= steps; i++)
            {
                float h = Height * (1f - i / (float)steps);
                var p = new Vector2(ProfileR(h, _n), h);
                s += Vector2.Distance(p, prev);
                _prof.Add(p); _profS.Add(s);
                prev = p;
            }
        }

        /// <summary>墙上从平顶边往下弧长 s 处的 (r, h)</summary>
        static Vector2 Wall(float s)
        {
            EnsureProfile();
            float total = _profS[_profS.Count - 1];
            s = Mathf.Clamp(s * total / WallArc, 0f, total);
            int lo = 0, hi = _profS.Count - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (_profS[mid] <= s) lo = mid; else hi = mid;
            }
            float f = Mathf.InverseLerp(_profS[lo], _profS[hi], s);
            return Vector2.Lerp(_prof[lo], _prof[hi], f);
        }

        public static float FittedExponent { get { EnsureProfile(); return _n; } }

        /// <summary>屏下沿一圈的长度（米）</summary>
        public static float PerimeterM => CanvasW / PxPerM;

        /// <summary>墙在高度 h（离屏下沿）处到中轴的水平距离</summary>
        public static float WallR(float h) { EnsureProfile(); return ProfileR(Mathf.Clamp(h, 0f, Height), _n); }

        /// <summary>
        /// 画布 (x, y) 处的屏面局部框架：p 位置；t 沿画布 x 增大方向；u 沿屏面往上（画布 y 减小方向）；n 屏面朝场内的法线。
        /// </summary>
        public static void SurfaceFrame(float x, float y, out Vector3 p, out Vector3 t, out Vector3 u, out Vector3 n)
        {
            const float e = 8f;
            p = CanvasToWorld(x, y);
            t = (CanvasToWorld(x + e, y) - CanvasToWorld(x - e, y)).normalized;
            float y0 = Mathf.Max(0f, y - e), y1 = Mathf.Min(CanvasH, y + e);
            u = (CanvasToWorld(x, y0) - CanvasToWorld(x, y1)).normalized;
            n = Vector3.Cross(u, t).normalized;
        }

        /// <summary>画布像素 (x, y) 在穹顶上的位置（屏下沿 y = 0）</summary>
        public static Vector3 CanvasToWorld(float x, float y)
        {
            x = Mathf.Repeat(x, CanvasW);
            float half = FaceLen * 0.5f;
            Vector3 c, d;
            if (x < CapPx)
            {
                float th = x / CapPx * Mathf.PI;            // −Z → −X → +Z
                c = new Vector3(-half, 0f, 0f);
                d = new Vector3(-Mathf.Sin(th), 0f, -Mathf.Cos(th));
            }
            else if (x < CapPx + FacePx)
            {
                float t = (x - CapPx) / FacePx;             // E 面：x 从 −half 到 +half
                c = new Vector3(-half + t * FaceLen, 0f, 0f);
                d = Vector3.forward;
            }
            else if (x < 2 * CapPx + FacePx)
            {
                float th = (x - CapPx - FacePx) / CapPx * Mathf.PI; // +Z → +X → −Z
                c = new Vector3(half, 0f, 0f);
                d = new Vector3(Mathf.Sin(th), 0f, Mathf.Cos(th));
            }
            else
            {
                float t = (x - 2 * CapPx - FacePx) / FacePx; // J 面：x 从 +half 到 −half
                c = new Vector3(half - t * FaceLen, 0f, 0f);
                d = Vector3.back;
            }
            float s = y / PxPerM;
            if (s <= FlatHalf)
                return c + d * s + Vector3.up * Height;
            var w = Wall(s - FlatHalf);
            return c + d * w.x + Vector3.up * w.y;
        }

        /// <summary>生成穹顶网格。uv = (画布 x / W, 1 − 画布 y / H)。</summary>
        public static Mesh Build(int cols = 720, int flatRows = 10, int wallRows = 72)
        {
            EnsureProfile();
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var rowsY = new List<float>();
            for (int i = 0; i <= flatRows; i++) rowsY.Add(FlatRow * i / (float)flatRows);
            for (int i = 1; i <= wallRows; i++)
            {
                // 墙的行在视平线附近加密
                float t = i / (float)wallRows;
                rowsY.Add(FlatRow + (CanvasH - FlatRow) * t);
            }
            int nr = rowsY.Count;
            for (int r = 0; r < nr; r++)
                for (int c = 0; c <= cols; c++)
                {
                    float x = CanvasW * c / (float)cols;
                    verts.Add(CanvasToWorld(x, rowsY[r]));
                    uvs.Add(new Vector2(x / CanvasW, 1f - rowsY[r] / CanvasH));
                }
            var idx = new List<int>();
            int stride = cols + 1;
            for (int r = 0; r < nr - 1; r++)
                for (int c = 0; c < cols; c++)
                {
                    int a = r * stride + c, b = a + 1, d = a + stride, e = d + 1;
                    idx.Add(a); idx.Add(b); idx.Add(d);
                    idx.Add(b); idx.Add(e); idx.Add(d);
                }
            var m = new Mesh { name = "Dome", indexFormat = IndexFormat.UInt32 };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(idx, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            m.bounds = new Bounds(new Vector3(0f, Height * 0.5f, 0f), new Vector3(45f, 12f, 35f));
            return m;
        }
    }
}
