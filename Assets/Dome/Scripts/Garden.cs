using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mushroom.Dome
{
    /// <summary>
    /// 屏上花园：照菩萨 demo 里的花种（星形花、蒲公英、蘑菇、浆果、薰衣草、百合、蕨、郁金香、谷穗、铃花、草）用代码生成，
    /// 贴着穹顶屏面“画”上去——每个顶点按 (沿屏下沿的米数, 沿屏面往上的米数, 往场内的米数) 落到屏面上，
    /// 整株离屏只有 0.05–1.6 m，跟着屏面的弧度弯。从场心看就是屏上的画面，不是立在屋里的 3D 模型。
    /// 生长、摇摆、各段配色都在 Plant.shader 里按歌曲时间算；这里只在启动时生成一次网格（按方位分 16 块，便于视锥剔除）。
    /// 生长顺序：草从正前方（E 面）往两边、往身后一波波长出来；花按键盘分轨的音符依次长出（1.8–13.8 秒）。
    /// </summary>
    public class Garden : MonoBehaviour
    {
        public const float GrowDur = 1.5f;
        const int Sectors = 16;

        enum Kind { Grass, Star, Dandelion, Mushroom, Berry, Lavender, Lily, Fern, Tulip, Grain, Bell }

        class Buf
        {
            public readonly List<Vector3> P = new(), N = new();
            public readonly List<Color> C = new();
            public readonly List<Vector4> T = new(), U0 = new(), U1 = new(), U2 = new();
            public readonly List<int> I = new();
        }

        System.Random _r;
        Buf _m;
        float _px, _depth, _id, _grow, _flex, _pal, _plantH;
        Vector3 _base;

        public int Plants { get; private set; }
        public int Vertices { get; private set; }
        public int Triangles { get; private set; }

        Color _stem0, _stem1, _leaf0, _leaf1, _grass0, _grass1, _center0, _center1, _seed0, _seed1;
        Color _mstem0, _mstem1, _gill0, _gill1, _spot, _fern0, _fern1, _grain0, _grain1;
        Color[] _grassTips;
        (Color a, Color b)[] _starCols, _capCols, _berryCols, _lavCols, _lilyCols, _tulipCols, _bellCols;

        float R(float a, float b) => a + (float)_r.NextDouble() * (b - a);
        int RI(int a, int b) => _r.Next(a, b);
        T Pick<T>(T[] a) => a[_r.Next(a.Length)];
        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c.linear; }

        void InitColors()
        {
            _stem0 = Hex("#2e7d32"); _stem1 = Hex("#66bb6a");
            _leaf0 = Hex("#1b5e20"); _leaf1 = Hex("#7cb342");
            _grass0 = Hex("#0f3d17"); _grass1 = Hex("#4caf50");
            _grassTips = new[] { Hex("#9ccc65"), Hex("#7cb342"), Hex("#aed581"), Hex("#66bb6a") };
            _center0 = Hex("#ffd54f"); _center1 = Hex("#ff6f00");
            _seed0 = Hex("#d8dcf0"); _seed1 = Hex("#ffffff");
            _mstem0 = Hex("#e8d5b5"); _mstem1 = Hex("#f6ecdc");
            _gill0 = Hex("#f0d9c5"); _gill1 = Hex("#c9a88c");
            _spot = Hex("#fff8f0");
            _fern0 = Hex("#1b5e20"); _fern1 = Hex("#81c784");
            _grain0 = Hex("#c77800"); _grain1 = Hex("#ffd54f");
            _starCols = new[] { (Hex("#0f8f86"), Hex("#6ff7e3")), (Hex("#0d7fa8"), Hex("#7fe7ff")), (Hex("#1fa37a"), Hex("#9cf5c8")) };
            _capCols = new[] { (Hex("#ad1457"), Hex("#ff80ab")), (Hex("#c62828"), Hex("#ff8a65")), (Hex("#7b1fa2"), Hex("#e1a0ff")) };
            _berryCols = new[] { (Hex("#1a237e"), Hex("#536dfe")), (Hex("#283593"), Hex("#7986cb")), (Hex("#311b92"), Hex("#7c4dff")) };
            _lavCols = new[] { (Hex("#4527a0"), Hex("#9575cd")), (Hex("#303f9f"), Hex("#7986cb")) };
            _lilyCols = new[] { (Hex("#fff3e0"), Hex("#ec407a")), (Hex("#fff8e1"), Hex("#f06292")), (Hex("#fff3e0"), Hex("#ff7043")) };
            _tulipCols = new[] { (Hex("#b71c1c"), Hex("#ff5252")), (Hex("#e65100"), Hex("#ffb74d")), (Hex("#f9a825"), Hex("#fff176")) };
            _bellCols = new[] { (Hex("#283593"), Hex("#82b1ff")), (Hex("#1565c0"), Hex("#80deea")) };
        }

        static float Flex(Kind k) => k switch
        {
            Kind.Grass => 1f, Kind.Star => 0.6f, Kind.Dandelion => 0.8f, Kind.Mushroom => 0.12f, Kind.Berry => 0.7f,
            Kind.Lavender => 0.9f, Kind.Lily => 0.7f, Kind.Fern => 0.8f, Kind.Tulip => 0.5f, Kind.Grain => 1f, _ => 0.6f,
        };

        public void Build(float[] keyNotes)
        {
            _r = new System.Random(20261127);
            InitColors();
            var bufs = new Buf[Sectors];
            for (int i = 0; i < Sectors; i++) bufs[i] = new Buf();

            var notes = new List<float>();
            if (keyNotes != null)
                foreach (var t in keyNotes)
                    if (t >= 1.8f && t <= 13.8f) notes.Add(t);
            if (notes.Count < 8)
            {
                notes.Clear();
                for (float t = 1.8f; t < 13.8f; t += 0.23f) notes.Add(t);
            }

            var list = new List<(float x, Kind k)>();
            const int grassN = 150;
            for (int i = 0; i < grassN; i++) list.Add(((i + R(0f, 1f)) / grassN * DomeGeometry.CanvasW, Kind.Grass));
            void Add(Kind k, int n) { for (int i = 0; i < n; i++) list.Add((R(0f, DomeGeometry.CanvasW), k)); }
            Add(Kind.Star, 55); Add(Kind.Dandelion, 34); Add(Kind.Mushroom, 40); Add(Kind.Berry, 40);
            Add(Kind.Lavender, 55); Add(Kind.Lily, 28); Add(Kind.Fern, 40); Add(Kind.Tulip, 45);
            Add(Kind.Grain, 32); Add(Kind.Bell, 30);

            // 生长顺序：E 面正中先长，往两边、往身后推开；高的花晚一点
            var az = new float[list.Count];
            var order = new List<(int i, float key)>();
            for (int i = 0; i < list.Count; i++)
            {
                var p = DomeGeometry.CanvasToWorld(list[i].x, DomeGeometry.CanvasH);
                az[i] = Mathf.Abs(Mathf.Atan2(p.x, p.z)) / Mathf.PI;
                if (list[i].k != Kind.Grass)
                {
                    float tall = list[i].k is Kind.Star or Kind.Lily or Kind.Dandelion ? 0.15f : 0f;
                    order.Add((i, 0.55f * az[i] + 0.45f * R(0f, 1f) + tall));
                }
            }
            order.Sort((a, b) => a.key.CompareTo(b.key));
            var grow = new float[list.Count];
            for (int r = 0; r < order.Count; r++)
                grow[order[r].i] = notes[Mathf.Min(notes.Count - 1, r * notes.Count / order.Count)] + R(0f, 0.12f);
            for (int i = 0; i < list.Count; i++)
                if (list[i].k == Kind.Grass) grow[i] = 0.9f + 2.6f * az[i] + R(0f, 0.5f);

            for (int i = 0; i < list.Count; i++)
            {
                var (x, k) = list[i];
                _m = bufs[Mathf.Clamp((int)(x / DomeGeometry.CanvasW * Sectors), 0, Sectors - 1)];
                float depth = k == Kind.Grass ? R(0.05f, 0.5f) : k == Kind.Mushroom ? R(0.4f, 1.6f) : R(0.25f, 1.4f);
                Begin(x, depth, grow[i], Flex(k));
                switch (k)
                {
                    case Kind.Grass: Grass(); break;
                    case Kind.Star: Star(); break;
                    case Kind.Dandelion: Dandelion(); break;
                    case Kind.Mushroom: MushroomCluster(); break;
                    case Kind.Berry: Berry(); break;
                    case Kind.Lavender: Lavender(); break;
                    case Kind.Lily: Lily(); break;
                    case Kind.Fern: Fern(); break;
                    case Kind.Tulip: Tulip(); break;
                    case Kind.Grain: Grain(); break;
                    default: Bell(); break;
                }
            }
            Plants = list.Count;

            var shader = Resources.Load<Shader>("Shaders/Plant");
            if (shader == null) { Debug.LogError("[Garden] missing Shaders/Plant"); return; }
            var mat = new Material(shader);
            for (int s = 0; s < Sectors; s++)
            {
                var b = bufs[s];
                if (b.P.Count == 0) continue;
                var mesh = new Mesh { name = "Garden" + s, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(b.P);
                mesh.SetNormals(b.N);
                mesh.SetColors(b.C);
                mesh.SetTangents(b.T);
                mesh.SetUVs(0, b.U0);
                mesh.SetUVs(1, b.U1);
                mesh.SetUVs(2, b.U2);
                mesh.SetTriangles(b.I, 0);
                mesh.RecalculateBounds();
                var bb = mesh.bounds;
                bb.Expand(2f);
                mesh.bounds = bb;
                var go = new GameObject("GardenSector" + s);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                Vertices += b.P.Count;
                Triangles += b.I.Count / 3;
            }
            Debug.Log($"[Garden] plants={Plants} verts={Vertices} tris={Triangles}");
        }

        // ---------- 坐标：局部 (x 沿屏下沿, y 沿屏面往上, z 往场内)，单位米 ----------

        void Begin(float x, float depth, float grow, float flex)
        {
            _px = x; _depth = depth; _grow = grow; _flex = flex;
            _id = R(0f, 1f);
            _pal = RI(0, 3);
            _plantH = 4f;
            _base = Map(Vector3.zero, out _, out _, out _);
        }

        Vector3 Map(Vector3 l, out Vector3 t, out Vector3 u, out Vector3 n)
        {
            float x = _px + l.x * DomeGeometry.PxPerM;
            float s = Mathf.Clamp(l.y, 0f, 13f);
            float y = DomeGeometry.CanvasH - s * DomeGeometry.PxPerM;
            DomeGeometry.SurfaceFrame(x, y, out var p, out t, out u, out n);
            return p + n * (_depth + l.z) + Vector3.up * Mathf.Min(l.y, 0f);
        }

        int V(Vector3 l, Vector3 ln, Color c, float u, float v, float flat, float mat)
        {
            var p = Map(l, out var t, out var up, out var n);
            var nw = t * ln.x + up * ln.y + n * ln.z;
            _m.P.Add(p);
            _m.N.Add(nw.sqrMagnitude > 1e-10f ? nw.normalized : n);
            _m.C.Add(c);
            _m.T.Add(new Vector4(t.x, t.y, t.z, _pal));
            _m.U0.Add(new Vector4(u, v, flat, mat));
            float hm = Mathf.Max(0f, l.y);
            _m.U1.Add(new Vector4(Mathf.Clamp01(hm / Mathf.Max(0.1f, _plantH)), _id, _grow, hm));
            _m.U2.Add(new Vector4(_base.x, _base.y, _base.z, _flex));
            return _m.P.Count - 1;
        }

        void Tri(int a, int b, int c) { _m.I.Add(a); _m.I.Add(b); _m.I.Add(c); }
        void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

        // ---------- 基本形 ----------

        void Tube(Vector3[] path, float r0, float r1, int sides, Color c0, Color c1, float mat)
        {
            int n = path.Length, start = _m.P.Count;
            for (int i = 0; i < n; i++)
            {
                float f = i / (float)(n - 1);
                var fwd = (i < n - 1 ? path[i + 1] - path[i] : path[i] - path[i - 1]).normalized;
                var side = Vector3.Cross(fwd, Vector3.forward);
                if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
                side.Normalize();
                var up2 = Vector3.Cross(side, fwd);
                float r = Mathf.Lerp(r0, r1, f);
                var c = Color.Lerp(c0, c1, f);
                c.a = 0f;
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    var dir = side * Mathf.Cos(a) + up2 * Mathf.Sin(a);
                    V(path[i] + dir * r, dir, c, Mathf.Cos(a), f, 0f, mat);
                }
            }
            for (int i = 0; i < n - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a = start + i * (sides + 1) + s, b = a + 1, c = a + sides + 1, d = c + 1;
                    Quad(a, c, d, b);
                }
        }

        // 扁平条带（叶、花瓣、种子丝）：沿中线 pts，每点半宽 hw，面朝 face
        void Strip(Vector3[] pts, float[] hw, Vector3 face, Color c0, Color c1, float mat, float glow = 0f)
        {
            int n = pts.Length, start = _m.P.Count;
            for (int i = 0; i < n; i++)
            {
                float f = n > 1 ? i / (float)(n - 1) : 0f;
                var fwd = i < n - 1 ? pts[i + 1] - pts[i] : pts[i] - pts[i - 1];
                var side = Vector3.Cross(face, fwd);
                if (side.sqrMagnitude < 1e-8f) side = Vector3.Cross(Vector3.up, fwd);
                if (side.sqrMagnitude < 1e-8f) side = Vector3.right;
                side.Normalize();
                var c = Color.Lerp(c0, c1, f);
                c.a = glow;
                V(pts[i] - side * hw[i], face, c, -1f, f, 1f, mat);
                V(pts[i] + side * hw[i], face, c, 1f, f, 1f, mat);
            }
            for (int i = 0; i < n - 1; i++)
            {
                int a = start + 2 * i;
                Quad(a, a + 2, a + 3, a + 1);
            }
        }

        // 椭球（或其中一段纬度）：ay 为极轴；颜色从 lat0 处的 cBot 过渡到 lat1 处的 cTop
        void Ellipsoid(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, Vector3 r, int lat, int lon, float lat0, float lat1,
                       Color cTop, Color cBot, float mat, float glow)
        {
            int start = _m.P.Count;
            for (int i = 0; i <= lat; i++)
            {
                float f = i / (float)lat;
                float th = Mathf.Lerp(lat0, lat1, f);
                float cy = Mathf.Sin(th), cr = Mathf.Cos(th);
                var col = Color.Lerp(cBot, cTop, f);
                col.a = glow;
                for (int j = 0; j <= lon; j++)
                {
                    float ph = j / (float)lon * Mathf.PI * 2f;
                    var unit = new Vector3(cr * Mathf.Cos(ph), cy, cr * Mathf.Sin(ph));
                    var lp = c + ax * (unit.x * r.x) + ay * (unit.y * r.y) + az * (unit.z * r.z);
                    var ln = (ax * (unit.x / r.x) + ay * (unit.y / r.y) + az * (unit.z / r.z)).normalized;
                    V(lp, ln, col, 0f, f, 0f, mat);
                }
            }
            for (int i = 0; i < lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    int a = start + i * (lon + 1) + j, b = a + 1, d = a + lon + 1, e = d + 1;
                    Quad(a, d, e, b);
                }
        }

        void Disk(Vector3 c, Vector3 nrm, float r, int segs, Color cIn, Color cOut, float mat, float glow)
        {
            var a = Vector3.Cross(nrm, Vector3.up);
            if (a.sqrMagnitude < 1e-4f) a = Vector3.right;
            a.Normalize();
            var b = Vector3.Cross(nrm, a);
            var ci = cIn; ci.a = glow;
            var co = cOut; co.a = glow;
            int center = V(c, nrm, ci, 0f, 0f, 1f, mat);
            int first = _m.P.Count;
            for (int s = 0; s <= segs; s++)
            {
                float t = s / (float)segs * Mathf.PI * 2f;
                V(c + (a * Mathf.Cos(t) + b * Mathf.Sin(t)) * r, nrm, co, 1f, 1f, 1f, mat);
            }
            for (int s = 0; s < segs; s++) Tri(center, first + s, first + s + 1);
        }

        static Vector3[] Curve(Vector3 a, Vector3 b, float bow, int n)
        {
            var mid = (a + b) * 0.5f + new Vector3(bow, 0f, Mathf.Abs(bow) * 0.3f);
            var pts = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                pts[i] = (1 - t) * (1 - t) * a + 2 * (1 - t) * t * mid + t * t * b;
            }
            return pts;
        }

        static Vector3 Along(Vector3[] p, float f)
        {
            float x = Mathf.Clamp01(f) * (p.Length - 1);
            int i = Mathf.Min((int)x, p.Length - 2);
            return Vector3.Lerp(p[i], p[i + 1], x - i);
        }

        void Leaves(Vector3[] stem, int n, float L, float w)
        {
            for (int i = 0; i < n; i++)
            {
                var p = Along(stem, R(0.12f, 0.5f));
                float sg = i % 2 == 0 ? 1f : -1f;
                var dir = new Vector3(sg * R(0.6f, 1f), R(0.3f, 0.9f), R(0f, 0.4f)).normalized;
                float l = L * R(0.7f, 1.2f);
                var bend = Vector3.down * l * 0.25f;
                var pts = new[] { p, p + dir * l * 0.35f, p + dir * l * 0.7f + bend * 0.5f, p + dir * l + bend };
                float ww = w * l / L;
                Strip(pts, new[] { ww * 0.15f, ww, ww * 0.7f, 0f }, new Vector3(0f, 0.3f, 1f).normalized, _leaf0, _leaf1, 0f);
            }
        }

        void Petals(Vector3 c, Vector3 F, float len, int n, float widthFrac, float rot, Color c0, Color c1, float mat, float cup)
        {
            var a = Vector3.Cross(F, Vector3.up).normalized;
            var b = Vector3.Cross(F, a);
            float w = len * Mathf.PI / n * widthFrac * 1.6f;
            for (int i = 0; i < n; i++)
            {
                float ang = (i + rot) / n * Mathf.PI * 2f;
                var dir = a * Mathf.Cos(ang) + b * Mathf.Sin(ang);
                var pts = new[]
                {
                    c, c + dir * len * 0.3f + F * len * cup * 0.15f,
                    c + dir * len * 0.7f + F * len * cup * 0.55f, c + dir * len + F * len * cup,
                };
                Strip(pts, new[] { w * 0.15f, w * 0.9f, w * 0.65f, 0f }, F, c0, c1, mat);
            }
        }

        void Trumpet(Vector3 p, Vector3 dir, float L, Color c0, Color c1)
        {
            var a = Vector3.Cross(dir, Vector3.up);
            if (a.sqrMagnitude < 1e-4f) a = Vector3.right;
            a.Normalize();
            var b = Vector3.Cross(dir, a);
            for (int i = 0; i < 5; i++)
            {
                float ang = i / 5f * Mathf.PI * 2f;
                var rad = a * Mathf.Cos(ang) + b * Mathf.Sin(ang);
                var pts = new[] { p, p + dir * L * 0.45f + rad * L * 0.12f, p + dir * L * 0.85f + rad * L * 0.35f, p + dir * L + rad * L * 0.62f };
                Strip(pts, new[] { L * 0.05f, L * 0.13f, L * 0.2f, L * 0.02f }, rad, c0, c1, 1f);
            }
        }

        // ---------- 植物 ----------

        void Grass()
        {
            _plantH = 2f;
            int n = RI(22, 34);
            var tip = Pick(_grassTips);
            for (int k = 0; k < n; k++)
            {
                float x = R(-0.8f, 0.8f), z = R(0f, 0.9f);
                float h = R(0.5f, 1.9f) * (1f - 0.3f * z);
                float lean = R(-0.4f, 0.4f) * h;
                float w = R(0.03f, 0.065f);
                var pts = new Vector3[4];
                var hw = new float[4];
                for (int i = 0; i < 4; i++)
                {
                    float f = i / 3f;
                    pts[i] = new Vector3(x + lean * f * f, -0.08f + (h + 0.08f) * f, z + 0.12f * h * f * f);
                    hw[i] = w * (1f - 0.9f * f);
                }
                Strip(pts, hw, new Vector3(R(-0.3f, 0.3f), 0.1f, 1f).normalized, _grass0, Color.Lerp(_grass1, tip, R(0f, 1f)), 0f);
            }
        }

        void Star()
        {
            float H = R(3.5f, 7.5f);
            float Rh = R(0.55f, 1.3f);
            _plantH = H + Rh;
            var top = new Vector3(R(-0.6f, 0.6f), H, R(0.1f, 0.5f));
            var stem = Curve(Vector3.zero, top, R(-0.5f, 0.5f), 9);
            Tube(stem, 0.065f, 0.035f, 6, _stem0, _stem1, 0f);
            Leaves(stem, 2, 0.95f, 0.17f);
            var F = new Vector3(0f, -0.18f, 1f).normalized;
            int np = RI(14, 22);
            var pc = Pick(_starCols);
            Petals(top + F * 0.04f, F, Rh, np, 0.55f, 0f, pc.a, pc.b, 1f, 0.14f);
            Petals(top + F * 0.11f, F, Rh * 0.62f, np, 0.6f, 0.5f, Color.Lerp(pc.a, pc.b, 0.4f), Color.Lerp(pc.b, Color.white, 0.25f), 1f, 0.2f);
            Disk(top + F * 0.18f, F, Rh * 0.2f, 14, _center0, _center1, 4f, 0.9f);
        }

        void Dandelion()
        {
            float H = R(3f, 6.5f);
            float Rh = R(0.45f, 0.85f);
            _plantH = H + Rh;
            var top = new Vector3(R(-0.6f, 0.6f), H, R(0.1f, 0.6f));
            Tube(Curve(Vector3.zero, top, R(-0.5f, 0.5f), 8), 0.035f, 0.024f, 5, _stem0, _stem1, 0f);
            var F = new Vector3(0f, -0.18f, 1f).normalized;
            Ellipsoid(top, Vector3.right, Vector3.up, Vector3.forward, Vector3.one * Rh * 0.12f, 3, 6, -Mathf.PI / 2, Mathf.PI / 2, _seed1, _seed0, 3f, 0.4f);
            int n = RI(70, 110);
            for (int i = 0; i < n; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / n;
                float rr = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                float th = i * 2.399963f;
                var dir = new Vector3(Mathf.Cos(th) * rr, y, Mathf.Sin(th) * rr);
                float L = Rh * R(0.85f, 1.05f);
                Strip(new[] { top + dir * Rh * 0.12f, top + dir * L }, new[] { 0.012f, 0.007f }, F, _seed0, _seed1, 3f, 0.45f);
                Disk(top + dir * L, F, R(0.035f, 0.06f), 6, _seed1, _seed0, 3f, 0.8f);
            }
        }

        void MushroomCluster()
        {
            _plantH = 5f;
            int n = RI(1, 4);
            var cap = Pick(_capCols);
            for (int k = 0; k < n; k++)
            {
                float s = k == 0 ? 1f : R(0.45f, 0.75f);
                float Hs = R(1.4f, 3.6f) * s;
                float Rc = R(0.7f, 1.8f) * s;
                float capH = R(0.45f, 0.7f);
                var b = k == 0 ? new Vector3(0f, 0f, 0.2f) : new Vector3(R(-1.5f, 1.5f), 0f, R(0.3f, 0.9f));
                var top = b + new Vector3(R(-0.3f, 0.3f), Hs, R(0f, 0.3f));
                Tube(Curve(b, top, R(-0.25f, 0.25f), 6), Rc * 0.2f, Rc * 0.13f, 10, _mstem0, _mstem1, 0f);
                var ay = new Vector3(R(-0.15f, 0.15f), 1f, 0.25f).normalized;
                var ax = Vector3.Cross(ay, Vector3.forward).normalized;
                var az = Vector3.Cross(ax, ay);
                var r3 = new Vector3(Rc, Rc * capH, Rc);
                Ellipsoid(top, ax, ay, az, r3, 7, 16, 0f, Mathf.PI / 2, cap.a, cap.b, 2f, 0f);
                Disk(top - ay * 0.02f, -ay, Rc * 0.97f, 16, _gill0, _gill1, 0f, 0f);
                int ns = RI(5, 12);
                for (int i = 0; i < ns; i++)
                {
                    float th = R(0.25f, 1.2f), ph = R(0.3f, 2.85f);
                    var unit = new Vector3(Mathf.Cos(th) * Mathf.Cos(ph), Mathf.Sin(th), Mathf.Cos(th) * Mathf.Sin(ph));
                    var lp = top + ax * (unit.x * r3.x) + ay * (unit.y * r3.y) + az * (unit.z * r3.z);
                    var ln = (ax * (unit.x / r3.x) + ay * (unit.y / r3.y) + az * (unit.z / r3.z)).normalized;
                    Disk(lp + ln * 0.012f, ln, Rc * R(0.06f, 0.12f), 8, _spot, _spot, 2f, 0.25f);
                }
            }
        }

        void Berry()
        {
            float H = R(2.5f, 5.5f);
            _plantH = H + 1f;
            var top = new Vector3(R(-0.5f, 0.5f), H, R(0.1f, 0.5f));
            var stem = Curve(Vector3.zero, top, R(-0.5f, 0.5f), 8);
            Tube(stem, 0.04f, 0.025f, 5, _stem0, _stem1, 0f);
            Leaves(stem, 2, 0.7f, 0.13f);
            var bc = Pick(_berryCols);
            int nb = RI(3, 6);
            for (int k = 0; k < nb; k++)
            {
                var p0 = Along(stem, R(0.55f, 0.97f));
                var dir = new Vector3(R(-1f, 1f), R(0.2f, 0.9f), R(0f, 0.6f)).normalized;
                var p1 = p0 + dir * R(0.35f, 0.9f);
                Tube(new[] { p0, (p0 + p1) * 0.5f + Vector3.up * 0.05f, p1 }, 0.02f, 0.012f, 4, _stem0, _stem1, 0f);
                int nn = RI(4, 8);
                for (int j = 0; j < nn; j++)
                {
                    var bp = p1 + new Vector3(R(-0.2f, 0.2f), R(-0.28f, 0.1f), R(-0.05f, 0.2f));
                    float br = R(0.07f, 0.14f);
                    Ellipsoid(bp, Vector3.right, Vector3.up, Vector3.forward, Vector3.one * br, 3, 6, -Mathf.PI / 2, Mathf.PI / 2, bc.b, bc.a, 2f, 0.1f);
                }
            }
        }

        void Lavender()
        {
            _plantH = 5.5f;
            int stems = RI(2, 4);
            var lc = Pick(_lavCols);
            for (int s = 0; s < stems; s++)
            {
                float H = R(2.4f, 5f);
                var b = new Vector3(R(-0.35f, 0.35f), 0f, R(0.1f, 0.5f));
                var top = b + new Vector3(R(-0.7f, 0.7f), H, R(0f, 0.3f));
                var stem = Curve(b, top, R(-0.3f, 0.3f), 7);
                Tube(stem, 0.03f, 0.02f, 4, _stem0, _stem1, 0f);
                int nf = RI(16, 24);
                for (int i = 0; i < nf; i++)
                {
                    float f = 0.55f + 0.45f * i / nf;
                    var p = Along(stem, f);
                    float ang = i * 2.4f, rad = 0.07f * (1.25f - f);
                    var off = new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad * 0.5f + 0.03f);
                    float fr = R(0.05f, 0.08f) * (1.3f - 0.5f * f);
                    Ellipsoid(p + off, Vector3.right, Vector3.up, Vector3.forward, new Vector3(fr, fr * 1.7f, fr), 2, 4, -Mathf.PI / 2, Mathf.PI / 2, lc.b, lc.a, 1f, 0.15f);
                }
            }
        }

        void Lily()
        {
            float H = R(3.5f, 6.5f);
            _plantH = H + 1f;
            var top = new Vector3(R(-1.2f, 1.2f), H, R(0.2f, 0.7f));
            var stem = Curve(Vector3.zero, top, R(-0.6f, 0.6f), 9);
            Tube(stem, 0.045f, 0.03f, 5, _stem0, _stem1, 0f);
            Leaves(stem, 4, 1.1f, 0.12f);
            var lc = Pick(_lilyCols);
            int nt = RI(2, 5);
            for (int k = 0; k < nt; k++)
            {
                var p = Along(stem, R(0.75f, 1f));
                var dir = new Vector3(R(-1f, 1f), R(-0.6f, 0.3f), R(0.3f, 1f)).normalized;
                Trumpet(p, dir, R(0.5f, 0.95f), lc.a, lc.b);
            }
        }

        void Fern()
        {
            float H = R(2.5f, 5.5f);
            _plantH = H + 0.5f;
            var top = new Vector3(R(-1.5f, 1.5f), H, R(0.2f, 0.8f));
            var rach = Curve(Vector3.zero, top, R(-0.9f, 0.9f), 14);
            Tube(rach, 0.03f, 0.012f, 4, _fern0, _fern1, 0f);
            var face = new Vector3(0f, 0.2f, 1f).normalized;
            for (int i = 2; i < rach.Length - 1; i++)
            {
                float f = i / (float)(rach.Length - 1);
                var p = rach[i];
                var fwd = (rach[i + 1] - rach[i]).normalized;
                var side = Vector3.Cross(Vector3.forward, fwd).normalized;
                float L = Mathf.Lerp(0.65f, 0.12f, f);
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    var dl = (side * sg * 0.9f + fwd * 0.45f).normalized;
                    Strip(new[] { p, p + dl * L * 0.5f + Vector3.forward * 0.03f, p + dl * L }, new[] { L * 0.06f, L * 0.16f, 0f }, face, _fern0, _fern1, 0f);
                }
            }
        }

        void Tulip()
        {
            float H = R(1.4f, 3.2f);
            float s = R(0.22f, 0.4f);
            _plantH = H + 2f * s;
            var top = new Vector3(R(-0.3f, 0.3f), H, R(0.1f, 0.4f));
            var stem = Curve(Vector3.zero, top, R(-0.2f, 0.2f), 6);
            Tube(stem, 0.04f, 0.03f, 5, _stem0, _stem1, 0f);
            Leaves(stem, 2, 0.9f, 0.2f);
            var tc = Pick(_tulipCols);
            for (int i = 0; i < 3; i++)
            {
                float ang = i / 3f * Mathf.PI * 2f + 0.5f;
                var off = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * s * 0.35f;
                Ellipsoid(top + Vector3.up * s * 0.9f + off, Vector3.right, Vector3.up, Vector3.forward, new Vector3(s * 0.55f, s, s * 0.55f), 5, 8, -Mathf.PI / 2, Mathf.PI / 2, tc.b, tc.a, 1f, 0.05f);
            }
        }

        void Grain()
        {
            _plantH = 5.5f;
            int n = RI(2, 5);
            for (int k = 0; k < n; k++)
            {
                float H = R(2.5f, 5.2f);
                var b = new Vector3(R(-0.4f, 0.4f), 0f, R(0.1f, 0.5f));
                var top = b + new Vector3(R(-0.8f, 0.8f), H, R(0f, 0.4f));
                var stem = Curve(b, top, R(-0.4f, 0.4f), 8);
                Tube(stem, 0.025f, 0.015f, 4, _stem0, _grain0, 0f);
                float sx = Mathf.Sign(top.x - b.x + 0.01f);
                int ng = RI(10, 18);
                for (int i = 0; i < ng; i++)
                {
                    float f = i / (float)ng;
                    // 穗头往一侧垂下的弧
                    var p = top + new Vector3(sx * 0.7f * f, 0.25f * Mathf.Sin(f * Mathf.PI) - 0.55f * f * f, 0.15f * f);
                    p += new Vector3(R(-0.04f, 0.04f), R(-0.04f, 0.04f), R(0f, 0.04f));
                    Ellipsoid(p, Vector3.right, Vector3.up, Vector3.forward, new Vector3(0.045f, 0.09f, 0.045f), 2, 4, -Mathf.PI / 2, Mathf.PI / 2, _grain1, _grain0, 1f, 0.2f);
                }
            }
        }

        void Bell()
        {
            float H = R(1.3f, 3f);
            float L = R(0.35f, 0.7f);
            _plantH = H + L * 1.2f;
            var top = new Vector3(R(-0.3f, 0.3f), H, R(0.1f, 0.4f));
            var stem = Curve(Vector3.zero, top, R(-0.25f, 0.25f), 6);
            Tube(stem, 0.035f, 0.028f, 5, _stem0, _stem1, 0f);
            Leaves(stem, 2, 0.8f, 0.16f);
            var bc = Pick(_bellCols);
            for (int i = 0; i < 5; i++)
            {
                float ang = i / 5f * Mathf.PI * 2f;
                var rad = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang) * 0.6f + 0.25f).normalized;
                var pts = new[] { top, top + rad * L * 0.35f + Vector3.up * L * 0.3f, top + rad * L * 0.45f + Vector3.up * L * 0.8f, top + rad * L * 0.3f + Vector3.up * L * 1.15f };
                Strip(pts, new[] { L * 0.08f, L * 0.3f, L * 0.28f, 0f }, rad, bc.a, bc.b, 1f);
            }
        }
    }
}
