using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Mushroom.Dome
{
    /// <summary>
    /// 在头显里复刻菩萨的 LED 穹顶演出（场景加载后自动生成，不用改场景文件）：
    /// 穹顶网格（场地尺寸）+ 屏上的天空与图案（DomeShow.shader）+ 贴着屏面的花园（Garden）+ 全黑漫反射地面，
    /// 整首原曲（202.8 s）驱动，分段表在 Resources/Show/show.json。屋里不放任何 3D 物体，所有动效都在屏上。
    /// 启动 0.6 秒后按用户实际眼高对齐：画布视平线（离屏下沿 1.8 m）落在眼睛高度，E 面对到用户起始朝向；
    /// 摘下头显再戴上时重新对齐，离开超过 20 秒则从头播放。
    /// </summary>
    public class DomeScene : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<DomeScene>() != null || FindAnyObjectByType<VideoDome>() != null) return;
            // 头显里有菩萨渲好的 8K 360° 视频就播视频；没有就跑实时版本
            if (VideoDome.Available)
            {
                Debug.Log("[Dome] 360 video found, video mode: " + VideoDome.VideoPath);
                VideoDome.Boot();
                return;
            }
            new GameObject("MushroomDome").AddComponent<DomeScene>();
        }

        Transform _dome;
        float _awayAt = -1f;
        Coroutine _align;

        void Start()
        {
            SetupCameraAndBloom();
            // 场景模板里的方向光对自发光材质没用，关掉省性能
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) l.enabled = false;

            var audio = gameObject.AddComponent<MushroomAudio>();

            var skyShader = Resources.Load<Shader>("Shaders/DomeShow");
            var floorShader = Resources.Load<Shader>("Shaders/Floor");
            if (skyShader == null || floorShader == null)
            {
                Debug.LogError($"[Dome] missing shader sky={skyShader != null} floor={floorShader != null}");
                return;
            }

            var go = new GameObject("Dome");
            go.AddComponent<MeshFilter>().sharedMesh = DomeGeometry.Build();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = new Material(skyShader);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _dome = go.transform;

            // 地面：46 m × 46 m，盖住穹顶占地（39.6 × 28.6），跟着穹顶一起对齐
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Ground";
            Destroy(floor.GetComponent<Collider>());
            floor.transform.SetParent(_dome, false);
            floor.transform.localScale = new Vector3(4.6f, 1f, 4.6f);
            var fm = new Material(floorShader);
            fm.SetFloat("_R", DomeGeometry.CapR);
            fm.SetFloat("_L", DomeGeometry.FaceLen);
            var fr = floor.GetComponent<MeshRenderer>();
            fr.sharedMaterial = fm;
            fr.shadowCastingMode = ShadowCastingMode.Off;

            var garden = new GameObject("Garden");
            garden.transform.SetParent(_dome, false);
            float t0 = Time.realtimeSinceStartup;
            garden.AddComponent<Garden>().Build(audio.Keyboard?.noteT);
            Debug.Log($"[Dome] garden built in {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms");

            gameObject.AddComponent<ShowController>().Init(_dome);
            Debug.Log($"[Dome] show mode n={DomeGeometry.FittedExponent:F3} R={DomeGeometry.CapR:F2} L={DomeGeometry.FaceLen:F2} flat={DomeGeometry.FlatHalf:F2}");
            _align = StartCoroutine(Align(0.6f));
        }

        static void SetupCameraAndBloom()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                cam.allowHDR = true;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 200f;
                var data = cam.GetUniversalAdditionalCameraData();
                if (data != null) data.renderPostProcessing = true;
            }
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                urp.supportsHDR = true;

            var vol = new GameObject("MushroomPostFX").AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 100;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(1.2f);
            bloom.threshold.Override(0.85f);
            bloom.scatter.Override(0.7f);
            bloom.highQualityFiltering.Override(false);
            var tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.Neutral);
            vol.sharedProfile = profile;
        }

        IEnumerator Align(float delay)
        {
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < delay) yield return null;
            var cam = Camera.main;
            if (cam == null || _dome == null) yield break;
            var p = cam.transform.position;
            float eye = p.y > 0.8f ? p.y : 1.65f;
            float yaw = cam.transform.eulerAngles.y;
            _dome.position = new Vector3(p.x, eye - DomeGeometry.EyeArc, p.z);
            _dome.rotation = Quaternion.Euler(0f, yaw, 0f);
            Debug.Log($"[Dome] aligned eye={eye:F2} base={_dome.position.y:F2} yaw={yaw:F0}");
            ApplyFoveation();
        }

        /// <summary>
        /// 固定注视点渲染（Vulkan）：视野边缘降分辨率。穹顶整屏都是实时算的图案，边缘省下的像素最多。
        /// 等 XR 显示子系统跑起来以后再设；摘下再戴上时重设一次。
        /// </summary>
        static void ApplyFoveation()
        {
#if ENABLE_PICO_XR_SDK
            try
            {
                bool ok = ByteDance.PICO.XR.PXR_FoveationRendering.SetFoveationLevel(ByteDance.PICO.XR.FoveationLevel.High, false);
                var subs = new System.Collections.Generic.List<UnityEngine.XR.XRDisplaySubsystem>();
                SubsystemManager.GetSubsystems(subs);
                foreach (var s in subs)
                    Debug.Log($"[Dome] foveation High ok={ok} running={s.running} level={s.foveatedRenderingLevel:F2} now={ByteDance.PICO.XR.PXR_FoveationRendering.GetFoveationLevel()}");
            }
            catch (System.Exception e) { Debug.LogWarning("[Dome] foveation failed: " + e.Message); }
#endif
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
            if (_dome == null) return;
            if (away > 20f && MushroomAudio.I != null) MushroomAudio.I.Seek(0f);
            if (_align != null) StopCoroutine(_align);
            _align = StartCoroutine(Align(0.6f));
            Debug.Log($"[Dome] back after {away:F0}s{(away > 20f ? ", restart" : "")}");
        }
    }
}
