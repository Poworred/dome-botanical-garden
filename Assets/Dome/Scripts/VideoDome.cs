using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Video;
using UnityEngine.XR;

namespace Mushroom.Dome
{
    /// <summary>
    /// 穹顶植物园的播放器（场景加载后自动启动，不用改场景文件）：播放菩萨用他自己的程序渲出的整首 8K 单目全景
    /// （和穹顶成片同一套渲染、时间线、调色；泛光、白闪、曝光都已经在画面里）。
    /// 默认投到按场地尺寸建的穹顶屏上，屏下沿落在真实地板上；按 X 切换成包住头部的大球（无限远单目全景）。
    /// 这是菩萨在源码说明里给 VR 的建议路线：花离观众至少 15 米，单目足够；按这个画质一体机实时跑不动，所以不做实时渲染。
    /// 视频文件放在应用的外部存储目录：adb push 到 /sdcard/Android/data/&lt;包名&gt;/files/filtered_noise_360.mp4。
    /// 没有这个文件时，眼前显示提示和应放的位置。
    /// 手柄：右摇杆左右 = 上一个 / 下一个世界；左摇杆左右 = 后退 / 前进 10 秒；A = 从头播；B = 暂停 / 继续；X = 穹顶 / 大球。
    /// 摘下头显再戴上时重新对齐朝向，离开超过 20 秒从头播。
    /// </summary>
    public class VideoDome : MonoBehaviour
    {
        public const string FileName = "filtered_noise_360.mp4";
        public static string VideoPath => Path.Combine(Application.persistentDataPath, FileName);
        public static bool Available => File.Exists(VideoPath);

        // 菩萨的 11 个世界（成片时间，秒；README 的时间表）
        static readonly float[] WorldT = { 0f, 14.97f, 37.27f, 52.13f, 67.00f, 96.73f, 111.57f, 126.43f, 148.73f, 156.17f, 178.43f };
        static readonly string[] WorldName =
        {
            "GROWTH", "STORM", "ACID", "CHROME CLOCK", "UV BEE-EYE", "ABYSS",
            "MYCELIUM", "MAGNETIC FIELD", "LASER SCAN", "COSMOS", "MORNING GLASS",
        };
        const float StartAzimuth = 40f; // 菩萨建议的初始朝向：方位 40°（风暴里的闪电集中在 20°–90°）

        VideoPlayer _vp;
        RenderTexture _rt;
        Transform _sphere, _dome;
        Material _mat, _domeMat, _floorMat;
        Coroutine _align;
        float _awayAt = -1f;
        bool _axR, _axL, _btnA, _btnB, _btnX;
        // 显示方式：穹顶（默认，视频投到 14 米外按场地尺寸建的屏上，屏下沿坐在真实地板上）/ 大球（无限远单目全景）
        bool _sphereMode;
        TextMesh _hud;
        Material _hudMat;
        Font _font;
        float _hudUntil;
        bool _hudScaled;
        float _fpsT;
        int _fpsN;
        long _lastFrame = -1;
        int _videoFrames;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<VideoDome>() != null) return;
            new GameObject("MushroomVideoDome").AddComponent<VideoDome>();
        }

        void Start()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 200f;
                // 画面里已经有菩萨的泛光和调色：这里不再加后期，免得做两遍
                var data = cam.GetUniversalAdditionalCameraData();
                if (data != null) data.renderPostProcessing = false;
            }
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) l.enabled = false;

            if (!Available)
            {
                // 没有实时渲染可退：眼前一直显示缺视频的提示和应放的位置
                Debug.LogError("[Video] file missing: " + VideoPath);
                _hudUntil = float.PositiveInfinity;
                return;
            }

            // 开 mip：穹顶上按像素缩小倍数取样（远处、斜看处不闪），地面溢光取高 mip 当模糊
            _rt = new RenderTexture(8192, 4096, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = "Equirect8K", useMipMap = true, autoGenerateMips = false,
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear,
            };
            _rt.Create();
            var sh = Resources.Load<Shader>("Shaders/Equirect360");
            var domeSh = Resources.Load<Shader>("Shaders/DomeVideo");
            var floorSh = Resources.Load<Shader>("Shaders/FloorVideo");
            if (sh == null || domeSh == null || floorSh == null)
            {
                Debug.LogError($"[Video] missing shader sphere={sh != null} dome={domeSh != null} floor={floorSh != null}");
                return;
            }
            _mat = new Material(sh) { mainTexture = _rt };
            BuildDome(domeSh, floorSh);

            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Equirect360";
            Destroy(go.GetComponent<Collider>());
            go.transform.localScale = Vector3.one * 100f;   // 半径 50 m
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _sphere = go.transform;
            SetMode(false);

            _vp = gameObject.AddComponent<VideoPlayer>();
            _vp.playOnAwake = false;
            _vp.source = VideoSource.Url;
            _vp.url = VideoPath;
            _vp.renderMode = VideoRenderMode.RenderTexture;
            _vp.targetTexture = _rt;
            _vp.audioOutputMode = VideoAudioOutputMode.Direct;
            _vp.isLooping = true;
            _vp.skipOnDrop = true;
            _vp.waitForFirstFrame = true;
            _vp.errorReceived += (v, msg) => Debug.LogError("[Video] error: " + msg);
            _vp.prepareCompleted += v =>
            {
                Debug.Log($"[Video] prepared {v.width}x{v.height} {v.frameRate:F2}fps {v.length:F1}s tracks={v.audioTrackCount} codec-path={VideoPath}");
                float start = StartExtra();
                if (start > 0f) v.time = start;
                v.Play();
            };
            _vp.frameDropped += v => _videoFrames--;
            Debug.Log($"[Video] boot, file {new FileInfo(VideoPath).Length / 1e9:F2} GB");
            _vp.Prepare();
            _align = StartCoroutine(Align(0.6f));
        }

        // 按场地尺寸的穹顶屏（DomeGeometry）+ 46 m 见方的黑色漫反射地面
        void BuildDome(Shader domeSh, Shader floorSh)
        {
            _domeMat = new Material(domeSh) { mainTexture = _rt };
            _domeMat.SetFloat("_EyeH", DomeGeometry.EyeArc);
            var go = new GameObject("VideoDomeScreen");
            go.AddComponent<MeshFilter>().sharedMesh = DomeGeometry.Build();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _domeMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _dome = go.transform;

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "VideoFloor";
            Destroy(floor.GetComponent<Collider>());
            floor.transform.SetParent(_dome, false);
            floor.transform.localScale = new Vector3(4.6f, 1f, 4.6f);
            _floorMat = new Material(floorSh) { mainTexture = _rt };
            _floorMat.SetFloat("_R", DomeGeometry.CapR);
            _floorMat.SetFloat("_L", DomeGeometry.FaceLen);
            _floorMat.SetFloat("_EyeH", DomeGeometry.EyeArc);
            var fr = floor.GetComponent<MeshRenderer>();
            fr.sharedMaterial = _floorMat;
            fr.shadowCastingMode = ShadowCastingMode.Off;
            fr.receiveShadows = false;
        }

        void SetMode(bool sphere)
        {
            _sphereMode = sphere;
            if (_sphere != null) _sphere.gameObject.SetActive(sphere);
            if (_dome != null) _dome.gameObject.SetActive(!sphere);
            Debug.Log("[Video] mode " + (sphere ? "sphere (mono 360 at infinity)" : "dome (screen at venue scale, real floor)"));
        }

        static float StartExtra()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var act = up.GetStatic<AndroidJavaObject>("currentActivity");
                using var intent = act.Call<AndroidJavaObject>("getIntent");
                string s = intent.Call<string>("getStringExtra", "start");
                if (!string.IsNullOrEmpty(s) && float.TryParse(s, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var v)) return v;
            }
            catch (System.Exception e) { Debug.LogWarning("[Video] start extra: " + e.Message); }
#endif
            return 0f;
        }

        IEnumerator Align(float delay)
        {
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < delay) yield return null;
            var cam = Camera.main;
            if (cam == null || _sphere == null) yield break;
            float yaw = cam.transform.eulerAngles.y;
            var rot = Quaternion.Euler(0f, yaw - StartAzimuth, 0f);
            // 球和穹顶的局部 +Z 都是全景的方位 0（E 墙）；让用户一开始正对方位 40°
            _sphere.rotation = rot;
            if (_dome != null)
            {
                // 穹顶：场心对到用户脚下，屏下沿和地面放在真实地板上（XR Origin 的高度，地板模式下为 0）
                var p = cam.transform.position;
                float floorY = cam.transform.root != null ? cam.transform.root.position.y : 0f;
                _dome.SetPositionAndRotation(new Vector3(p.x, floorY, p.z), rot);
                _floorMat.SetMatrix("_DomeW2L", _dome.worldToLocalMatrix);
                Debug.Log($"[Video] aligned yaw={yaw:F0} facing azimuth {StartAzimuth:F0}, eye {p.y - floorY:F2} m above floor (design 1.80)");
            }
        }

        void LateUpdate()
        {
            // 球心始终跟着头：单目全景没有视差，球心离开头部会让画面变形
            var cam = Camera.main;
            if (_sphereMode && _sphere != null && cam != null) _sphere.position = cam.transform.position;
        }

        void Update()
        {
            if (_vp == null) { UpdateHud(); return; }
            HandleInput();
            if (_vp.frame != _lastFrame)
            {
                _videoFrames++;
                _lastFrame = _vp.frame;
                if (!_sphereMode) _rt.GenerateMips();   // 每来一帧新画面重算一次 mip（30 次/秒）
            }
            _fpsN++;
            if (Time.unscaledTime - _fpsT > 5f)
            {
                float dt = Time.unscaledTime - _fpsT;
                Debug.Log($"[Video] fps={_fpsN / dt:F1} video={_videoFrames / dt:F1}/s t={_vp.time:F1} playing={_vp.isPlaying} world={WorldName[WorldAt((float)_vp.time)]}");
                _fpsT = Time.unscaledTime;
                _fpsN = 0;
                _videoFrames = 0;
            }
            UpdateHud();
        }

        static int WorldAt(float t)
        {
            int i = 0;
            while (i + 1 < WorldT.Length && WorldT[i + 1] <= t) i++;
            return i;
        }

        void Seek(float t)
        {
            float len = (float)_vp.length;
            if (len > 1f) t = Mathf.Repeat(t, len);
            _vp.time = Mathf.Max(0f, t);
            if (!_vp.isPlaying && !_paused) _vp.Play();
        }

        bool _paused;

        void HandleInput()
        {
            var r = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            var l = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            Vector2 ar = Vector2.zero, al = Vector2.zero;
            bool bA = false, bB = false, bX = false;
            if (r.isValid)
            {
                r.TryGetFeatureValue(CommonUsages.primary2DAxis, out ar);
                r.TryGetFeatureValue(CommonUsages.primaryButton, out bA);
                r.TryGetFeatureValue(CommonUsages.secondaryButton, out bB);
            }
            if (l.isValid)
            {
                l.TryGetFeatureValue(CommonUsages.primary2DAxis, out al);
                l.TryGetFeatureValue(CommonUsages.primaryButton, out bX);
            }
            if (bX && !_btnX) { SetMode(!_sphereMode); Poke(_sphereMode ? "mode sphere" : "mode dome"); }
            _btnX = bX;
            float t = (float)_vp.time;
            if (!_axR && Mathf.Abs(ar.x) > 0.7f)
            {
                _axR = true;
                int i = WorldAt(t);
                int j = ar.x > 0f ? i + 1 : (t - WorldT[i] > 2f ? i : i - 1);
                j = Mathf.Clamp(j, 0, WorldT.Length - 1);
                Seek(WorldT[j] + 0.01f);
                Poke($"jump {j + 1:00} {WorldName[j]}");
            }
            else if (Mathf.Abs(ar.x) < 0.3f) _axR = false;
            if (!_axL && Mathf.Abs(al.x) > 0.7f) { _axL = true; Seek(t + (al.x > 0f ? 10f : -10f)); Poke("seek"); }
            else if (Mathf.Abs(al.x) < 0.3f) _axL = false;
            if (bA && !_btnA) { Seek(0f); Poke("restart"); }
            if (bB && !_btnB)
            {
                _paused = !_paused;
                if (_paused) _vp.Pause(); else _vp.Play();
                Poke(_paused ? "pause" : "resume");
            }
            _btnA = bA;
            _btnB = bB;
        }

        void Poke(string what)
        {
            _hudUntil = Time.unscaledTime + 2.5f;
            Debug.Log("[Video] input " + what);
        }

        static string Fmt(float s) => $"{(int)(s / 60f)}:{(int)(s % 60f):00}";

        void UpdateHud()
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
            string s;
            if (_vp == null) s = $"VIDEO NOT FOUND\nput {FileName} in\n{Application.persistentDataPath}";
            else
            {
                float t = (float)_vp.time;
                int i = WorldAt(t);
                s = $"{i + 1:00} {WorldName[i]}   {Fmt(t)} / {Fmt((float)_vp.length)}{(_paused ? "   PAUSED" : "")}   [{(_sphereMode ? "SPHERE" : "DOME")}]";
            }
            if (_hud.text != s) _hud.text = s;
            if (_font != null) _hudMat.mainTexture = _font.material.mainTexture;
            if (!_hudScaled)
            {
                // 每行字高 3 cm（0.9 m 外）
                float h = _hud.GetComponent<MeshRenderer>().bounds.size.y;
                if (h > 1e-5f) { _hud.transform.localScale *= 0.03f * s.Split('\n').Length / h; _hudScaled = true; }
            }
        }

        void CreateHud()
        {
            var cam = Camera.main;
            if (cam == null) return;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var sh = Resources.Load<Shader>("Shaders/HudText");
            if (_font == null || sh == null) { _hudUntil = 0f; return; }
            var go = new GameObject("Hud");
            go.transform.SetParent(cam.transform, false);
            // 播放信息放在视线下方；缺视频的提示放在正前方
            go.transform.localPosition = new Vector3(0f, _vp == null ? 0f : -0.2f, 0.9f);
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

        void OnApplicationPause(bool paused)
        {
            if (paused) { if (_awayAt < 0f) _awayAt = Time.realtimeSinceStartup; }
            else Back();
        }

        void OnApplicationFocus(bool focus)
        {
            if (!focus) { if (_awayAt < 0f) _awayAt = Time.realtimeSinceStartup; }
            else Back();
        }

        void Back()
        {
            if (_awayAt < 0f) return;
            float away = Time.realtimeSinceStartup - _awayAt;
            _awayAt = -1f;
            if (_vp == null) return;
            if (away > 20f) Seek(0f);
            if (_align != null) StopCoroutine(_align);
            _align = StartCoroutine(Align(0.6f));
            Debug.Log($"[Video] back after {away:F0}s{(away > 20f ? ", restart" : "")}");
        }
    }
}
