using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Mushroom.Dome
{
    [Serializable]
    public class ShowPhase
    {
        public float t;          // 起点（原曲秒数，对齐小节线）
        public string name;
        public int sky;          // DomeShow.shader 的段号
        public string look;      // 植物外观预设
        public float fade;       // 从上一段交叉淡化的秒数
        public float flash;      // 转场闪光强度（0 = 不闪）
        public float[] flashColor;
    }

    [Serializable]
    public class ShowTable { public ShowPhase[] phases; }

    /// <summary>植物在一段里的外观（Plant.shader 的全局参数，颜色为线性 HDR 值）。</summary>
    public struct PlantLook
    {
        public float nat, lit, pal, monoW, dark, rimPow, rimPal, emit, sway, wind, bright, caustic, lightning;
        public Color amb, key, palA, palB, palC, mono, rim;

        public static PlantLook Lerp(in PlantLook a, in PlantLook b, float t) => new()
        {
            nat = Mathf.Lerp(a.nat, b.nat, t), lit = Mathf.Lerp(a.lit, b.lit, t), pal = Mathf.Lerp(a.pal, b.pal, t),
            monoW = Mathf.Lerp(a.monoW, b.monoW, t), dark = Mathf.Lerp(a.dark, b.dark, t), rimPow = Mathf.Lerp(a.rimPow, b.rimPow, t),
            rimPal = Mathf.Lerp(a.rimPal, b.rimPal, t), emit = Mathf.Lerp(a.emit, b.emit, t), sway = Mathf.Lerp(a.sway, b.sway, t),
            wind = Mathf.Lerp(a.wind, b.wind, t), bright = Mathf.Lerp(a.bright, b.bright, t), caustic = Mathf.Lerp(a.caustic, b.caustic, t),
            lightning = Mathf.Lerp(a.lightning, b.lightning, t),
            amb = Color.Lerp(a.amb, b.amb, t), key = Color.Lerp(a.key, b.key, t), palA = Color.Lerp(a.palA, b.palA, t),
            palB = Color.Lerp(a.palB, b.palB, t), palC = Color.Lerp(a.palC, b.palC, t), mono = Color.Lerp(a.mono, b.mono, t),
            rim = Color.Lerp(a.rim, b.rim, t),
        };

        static Vector4 V(Color c) => new(c.r, c.g, c.b, c.a);

        public void Apply()
        {
            Shader.SetGlobalFloat("_PNat", nat); Shader.SetGlobalFloat("_PLit", lit); Shader.SetGlobalFloat("_PPal", pal);
            Shader.SetGlobalFloat("_PMonoW", monoW); Shader.SetGlobalFloat("_PDark", dark); Shader.SetGlobalFloat("_PRimPow", rimPow);
            Shader.SetGlobalFloat("_PRimPal", rimPal); Shader.SetGlobalFloat("_PEmit", emit); Shader.SetGlobalFloat("_PSway", sway);
            Shader.SetGlobalFloat("_PWind", wind); Shader.SetGlobalFloat("_PBright", bright); Shader.SetGlobalFloat("_PCaustic", caustic);
            Shader.SetGlobalFloat("_PLightning", lightning);
            // 用 SetGlobalVector 传原值：SetGlobalColor 在线性色彩空间会再做一次 sRGB → 线性
            Shader.SetGlobalVector("_PAmb", V(amb)); Shader.SetGlobalVector("_PKey", V(key));
            Shader.SetGlobalVector("_PPalA", V(palA)); Shader.SetGlobalVector("_PPalB", V(palB)); Shader.SetGlobalVector("_PPalC", V(palC));
            Shader.SetGlobalVector("_PMono", V(mono)); Shader.SetGlobalVector("_PRim", V(rim));
        }
    }

    /// <summary>
    /// 演出控制：按 Resources/Show/show.json 的分段表（时间取自菩萨 demo 录屏，对齐到原曲小节线），
    /// 每帧给穹顶（DomeShow）、植物（Plant）、地面（Floor）写全局参数，段与段之间交叉淡化，转场可带一下闪光。
    /// 手柄：右摇杆左右 = 上一段/下一段；左摇杆左右 = 快退/快进 10 秒；A = 从头播；B = 暂停/继续。
    /// 按键后视野下方显示 2.5 秒“段号 段名 时间”，平时不显示。
    /// </summary>
    public class ShowController : MonoBehaviour
    {
        public static ShowController I { get; private set; }

        ShowPhase[] _ph;
        readonly Dictionary<string, PlantLook> _looks = new();
        Transform _dome;
        int _lastPhase = -1;

        // 每段地面溢光的颜色（线性），按 sky 段号
        static readonly Color[] SpillBySky =
        {
            new(0f, 0f, 0f), new(0.25f, 0.45f, 0.2f), new(0.2f, 0.2f, 0.5f), new(0.1f, 0.5f, 0.05f),
            new(0.35f, 0.35f, 0.38f), new(0.3f, 0.12f, 0.6f), new(0.05f, 0.4f, 0.3f), new(0.3f, 0.28f, 0.25f),
            new(0.5f, 0.05f, 0.15f), new(0.15f, 0.17f, 0.18f), new(0.25f, 0.15f, 0.35f), new(0.6f, 0.45f, 0.5f),
        };

        static readonly int IdSkyA = Shader.PropertyToID("_SkyA"), IdSkyB = Shader.PropertyToID("_SkyB"),
            IdSkyMix = Shader.PropertyToID("_SkyMix"), IdPhaseT = Shader.PropertyToID("_PhaseT"),
            IdFlash = Shader.PropertyToID("_Flash"), IdFlashCol = Shader.PropertyToID("_FlashCol"),
            IdSkyGain = Shader.PropertyToID("_SkyGain"), IdKickT = Shader.PropertyToID("_KickT"),
            IdKickIdx = Shader.PropertyToID("_KickIdx"), IdFloorSpill = Shader.PropertyToID("_FloorSpill"),
            IdFloorAmb = Shader.PropertyToID("_FloorAmb"), IdW2L = Shader.PropertyToID("_DomeW2L"),
            IdGrowDur = Shader.PropertyToID("_GrowDur");

        // 输入与提示
        bool _axR, _axL, _btnA, _btnB;
        TextMesh _hud;
        Material _hudMat;
        Font _font;
        float _hudUntil;
        bool _hudScaled;
        float _fpsT;
        int _fpsN;

        public void Init(Transform dome) { _dome = dome; }

        void Awake()
        {
            I = this;
            var ta = Resources.Load<TextAsset>("Show/show");
            _ph = ta != null ? JsonUtility.FromJson<ShowTable>(ta.text)?.phases : null;
            if (_ph == null || _ph.Length == 0)
            {
                Debug.LogError("[Show] missing Show/show.json, fallback to one phase");
                _ph = new[] { new ShowPhase { t = 0f, name = "MEADOW", sky = 1, look = "natural" } };
            }
            BuildLooks();
            Shader.SetGlobalFloat(IdGrowDur, Garden.GrowDur);
            Shader.SetGlobalFloat(IdSkyGain, 1f);
            Debug.Log($"[Show] {_ph.Length} phases");
        }

        static PlantLook Base() => new()
        {
            nat = 1f, lit = 1f, pal = 0f, monoW = 0f, dark = 0f, rimPow = 3f, rimPal = 0f, emit = 0.6f,
            sway = 0.12f, wind = 1.1f, bright = 1f, caustic = 0f, lightning = 0f,
            amb = new Color(0.5f, 0.55f, 0.5f), key = new Color(0.9f, 0.9f, 0.85f),
            palA = new Color(2.4f, 0.2f, 1.5f), palB = new Color(0.2f, 2.2f, 2.0f), palC = new Color(2.2f, 2.1f, 0.2f),
            mono = Color.white, rim = new Color(0.25f, 0.35f, 0.28f),
        };

        void BuildLooks()
        {
            var natural = Base();

            var storm = Base();
            storm.amb = new Color(0.3f, 0.3f, 0.6f); storm.key = new Color(0.45f, 0.45f, 0.8f);
            storm.rim = new Color(0.7f, 0.7f, 1.3f); storm.rimPow = 2.5f; storm.emit = 0.5f;
            storm.sway = 0.55f; storm.wind = 2.4f; storm.lightning = 1f;

            // 调色板保持在 1 左右：超过 1 太多，色调映射后会发白发粉，没有 demo 的饱和感；发光交给描边
            var acid = Base();
            acid.nat = 0f; acid.pal = 1f; acid.dark = 0.75f;
            acid.palA = new Color(0.3f, 1.3f, 0.1f); acid.palB = new Color(1.3f, 0.75f, 0.05f); acid.palC = new Color(0.55f, 1.4f, 0.2f);
            acid.rim = new Color(0.6f, 3.0f, 0.3f); acid.rimPow = 1.6f; acid.rimPal = 0.6f; acid.emit = 1.5f;
            acid.sway = 0.2f; acid.wind = 1.4f;

            var xray = Base();
            xray.nat = 0f; xray.monoW = 0.25f; xray.mono = new Color(1.8f, 1.8f, 1.9f); xray.dark = 0.85f;
            xray.rim = new Color(2.6f, 2.6f, 2.8f); xray.rimPow = 1.4f; xray.rimPal = 0.25f;
            xray.palA = new Color(2.2f, 0.3f, 1.8f); xray.palB = new Color(0.4f, 2.2f, 0.6f); xray.palC = new Color(2f, 2f, 2.2f);
            xray.emit = 0.8f; xray.sway = 0.1f;

            var neon = Base();
            neon.nat = 0f; neon.pal = 1f; neon.rim = new Color(1.5f, 1.5f, 2.5f); neon.rimPow = 2.5f; neon.rimPal = 0.7f;
            neon.palA = new Color(1.0f, 0.04f, 0.55f); neon.palB = new Color(0.03f, 0.85f, 0.8f); neon.palC = new Color(0.95f, 0.8f, 0.02f);
            neon.emit = 1.2f; neon.sway = 0.45f; neon.wind = 1.6f;

            var teal = Base();
            teal.nat = 0f; teal.monoW = 0.7f; teal.mono = new Color(0.2f, 1.6f, 1.3f); teal.dark = 0.5f;
            teal.rim = new Color(0.4f, 2.6f, 2.0f); teal.rimPow = 2f; teal.emit = 1f; teal.sway = 0.25f; teal.wind = 0.9f;
            teal.caustic = 1f;

            var silver = Base();
            silver.nat = 0f; silver.monoW = 0.35f; silver.mono = new Color(1.6f, 1.55f, 1.45f); silver.dark = 0.7f;
            silver.rim = new Color(2.4f, 2.3f, 2.1f); silver.rimPow = 1.5f; silver.emit = 1.2f; silver.sway = 0.2f;

            var magenta = Base();
            magenta.nat = 0f; magenta.monoW = 0.5f; magenta.mono = new Color(2.2f, 0.25f, 0.7f); magenta.dark = 0.55f;
            magenta.rim = new Color(2.8f, 0.5f, 1.2f); magenta.rimPow = 1.6f; magenta.emit = 1f;
            magenta.sway = 0.35f; magenta.wind = 1.3f;

            var ghost = Base();
            ghost.nat = 0f; ghost.monoW = 0.6f; ghost.mono = new Color(0.55f, 0.6f, 0.62f); ghost.dark = 0.6f;
            ghost.rim = new Color(1.2f, 1.3f, 1.35f); ghost.rimPow = 2f; ghost.emit = 0.4f; ghost.sway = 0.15f;

            var cosmic = Base();
            cosmic.nat = 0.55f; cosmic.pal = 0.6f; cosmic.dark = 0.3f; cosmic.amb = new Color(0.35f, 0.3f, 0.45f);
            cosmic.palA = new Color(1.2f, 0.2f, 0.9f); cosmic.palB = new Color(0.25f, 1.1f, 0.65f); cosmic.palC = new Color(0.3f, 0.5f, 1.3f);
            cosmic.rim = new Color(1.0f, 1.6f, 2.2f); cosmic.rimPow = 2f; cosmic.rimPal = 0.8f; cosmic.emit = 1.4f; cosmic.sway = 0.25f;

            var pastel = Base();
            pastel.amb = new Color(0.95f, 0.8f, 0.9f); pastel.key = new Color(1.1f, 1.0f, 0.95f);
            pastel.rim = new Color(1.0f, 0.8f, 0.9f); pastel.rimPow = 2.5f; pastel.emit = 0.5f; pastel.sway = 0.3f; pastel.wind = 0.9f;

            var dark = Base();
            dark.bright = 0f;

            _looks["natural"] = natural; _looks["storm"] = storm; _looks["acid"] = acid; _looks["xray"] = xray;
            _looks["neon"] = neon; _looks["teal"] = teal; _looks["silver"] = silver; _looks["magenta"] = magenta;
            _looks["ghost"] = ghost; _looks["cosmic"] = cosmic; _looks["pastel"] = pastel; _looks["void"] = dark;
        }

        PlantLook LookOf(string name) => name != null && _looks.TryGetValue(name, out var l) ? l : _looks["natural"];

        int PhaseAt(float t)
        {
            int i = 0;
            while (i + 1 < _ph.Length && _ph[i + 1].t <= t) i++;
            return i;
        }

        void Update()
        {
            var a = MushroomAudio.I;
            if (a == null) return;
            HandleInput(a);
            float t = a.T;
            int i = PhaseAt(t);
            var cur = _ph[i];
            var prev = i > 0 ? _ph[i - 1] : cur;
            float since = t - cur.t;
            float mix = cur.fade > 0.001f ? Mathf.Clamp01(since / cur.fade) : 1f;
            float sm = mix * mix * (3f - 2f * mix);

            Shader.SetGlobalFloat(IdSkyA, prev.sky);
            Shader.SetGlobalFloat(IdSkyB, cur.sky);
            Shader.SetGlobalFloat(IdSkyMix, sm);
            Shader.SetGlobalFloat(IdPhaseT, since);
            float fl = cur.flash * Mathf.Exp(-Mathf.Max(0f, since) / 0.3f);
            var fc = cur.flashColor != null && cur.flashColor.Length >= 3
                ? new Color(cur.flashColor[0], cur.flashColor[1], cur.flashColor[2]) : Color.white;
            Shader.SetGlobalFloat(IdFlash, fl);
            Shader.SetGlobalVector(IdFlashCol, new Vector4(fc.r, fc.g, fc.b, 1f));

            var look = PlantLook.Lerp(LookOf(prev.look), LookOf(cur.look), sm);
            look.rim += fc * (fl * 0.6f);
            look.Apply();

            var spill = Color.Lerp(SpillBySky[Mathf.Clamp(prev.sky, 0, SpillBySky.Length - 1)],
                                   SpillBySky[Mathf.Clamp(cur.sky, 0, SpillBySky.Length - 1)], sm);
            Shader.SetGlobalVector(IdFloorSpill, new Vector4(spill.r, spill.g, spill.b, 0.35f));
            Shader.SetGlobalVector(IdFloorAmb, new Vector4(spill.r * 0.02f, spill.g * 0.02f, spill.b * 0.02f, 1f));

            // 最近 4 次底鼓（酸性段每次底鼓炸一圈环）
            var kick = a.Drums?.kick;
            int ki = a.KickIndex;
            var k4 = new Vector4(99f, 99f, 99f, 99f);
            for (int j = 0; j < 4; j++)
                if (kick != null && ki - j >= 0 && ki - j < kick.Length) k4[j] = t - kick[ki - j];
            Shader.SetGlobalVector(IdKickT, k4);
            Shader.SetGlobalFloat(IdKickIdx, Mathf.Max(ki, 0));

            if (_dome != null) Shader.SetGlobalMatrix(IdW2L, _dome.worldToLocalMatrix);

            if (i != _lastPhase)
            {
                Debug.Log($"[Show] phase {i:00} {cur.name} at t={t:F2}");
                _lastPhase = i;
            }
            _fpsN++;
            if (Time.unscaledTime - _fpsT > 5f)
            {
                Debug.Log($"[Show] fps={_fpsN / (Time.unscaledTime - _fpsT):F1} t={t:F1} phase={cur.name}");
                _fpsT = Time.unscaledTime;
                _fpsN = 0;
            }
            UpdateHud(t, i);
        }

        // ---------- 手柄 ----------

        void HandleInput(MushroomAudio a)
        {
            var r = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            var l = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            Vector2 ar = Vector2.zero, al = Vector2.zero;
            bool bA = false, bB = false;
            if (r.isValid)
            {
                r.TryGetFeatureValue(CommonUsages.primary2DAxis, out ar);
                r.TryGetFeatureValue(CommonUsages.primaryButton, out bA);
                r.TryGetFeatureValue(CommonUsages.secondaryButton, out bB);
            }
            if (l.isValid) l.TryGetFeatureValue(CommonUsages.primary2DAxis, out al);

            if (!_axR && Mathf.Abs(ar.x) > 0.7f) { _axR = true; JumpPhase(a, ar.x > 0f ? 1 : -1); }
            else if (Mathf.Abs(ar.x) < 0.3f) _axR = false;
            if (!_axL && Mathf.Abs(al.x) > 0.7f) { _axL = true; a.Seek(a.T + (al.x > 0f ? 10f : -10f)); Poke("seek"); }
            else if (Mathf.Abs(al.x) < 0.3f) _axL = false;
            if (bA && !_btnA) { a.Seek(0f); Poke("restart"); }
            if (bB && !_btnB) { a.SetPaused(!a.Paused); Poke(a.Paused ? "pause" : "resume"); }
            _btnA = bA;
            _btnB = bB;
        }

        void JumpPhase(MushroomAudio a, int dir)
        {
            int i = PhaseAt(a.T);
            float since = a.T - _ph[i].t;
            int j = dir > 0 ? i + 1 : (since > 2f ? i : i - 1);
            j = Mathf.Clamp(j, 0, _ph.Length - 1);
            a.Seek(_ph[j].t + 0.01f);
            Poke($"jump {j:00} {_ph[j].name}");
        }

        void Poke(string what)
        {
            _hudUntil = Time.unscaledTime + 2.5f;
            Debug.Log($"[Show] input {what}");
        }

        // ---------- 提示文字 ----------

        static string Fmt(float s) => $"{(int)(s / 60f)}:{(int)(s % 60f):00}";

        void UpdateHud(float t, int i)
        {
            bool on = Time.unscaledTime < _hudUntil;
            if (_hud == null)
            {
                if (!on) return;
                CreateHud();
                if (_hud == null) return;
            }
            _hud.gameObject.SetActive(on);
            if (!on) return;
            var a = MushroomAudio.I;
            string s = $"{i:00} {_ph[i].name}   {Fmt(t)} / {Fmt(a != null ? a.Length : 0f)}{(a != null && a.Paused ? "   PAUSED" : "")}";
            if (_hud.text != s) _hud.text = s;
            if (_font != null) _hudMat.mainTexture = _font.material.mainTexture;
            if (!_hudScaled)
            {
                var mr = _hud.GetComponent<MeshRenderer>();
                float h = mr.bounds.size.y;
                if (h > 1e-5f)
                {
                    // 一行字约 3 cm 高（0.9 m 处约 1.9°）
                    var ls = _hud.transform.localScale;
                    _hud.transform.localScale = ls * (0.03f / h);
                    _hudScaled = true;
                }
            }
        }

        void CreateHud()
        {
            var cam = Camera.main;
            if (cam == null) return;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var sh = Resources.Load<Shader>("Shaders/HudText");
            if (_font == null || sh == null) { Debug.LogError("[Show] hud font/shader missing"); _hudUntil = 0f; return; }
            var go = new GameObject("Hud");
            go.transform.SetParent(cam.transform, false);
            go.transform.localPosition = new Vector3(0f, -0.2f, 0.9f);
            go.transform.localRotation = Quaternion.identity;
            _hud = go.AddComponent<TextMesh>();
            _hud.font = _font;
            _hud.fontSize = 64;
            _hud.characterSize = 0.01f;
            _hud.anchor = TextAnchor.MiddleCenter;
            _hud.alignment = TextAlignment.Center;
            _hud.color = new Color(1f, 1f, 1f, 0.92f);
            _hudMat = new Material(sh) { mainTexture = _font.material.mainTexture };
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _hudMat;
        }
    }
}
