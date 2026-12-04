using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Mushroom.EditorTools
{
    /// <summary>命令行打包：unity build --execute-method Mushroom.EditorTools.MushroomBuild.BuildApk -o &lt;apk&gt;</summary>
    public static class MushroomBuild
    {
        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
                if (a[i] == name) return a[i + 1];
            return null;
        }

        [MenuItem("Mushroom/Build APK")]
        public static void BuildApk()
        {
            string outPath = Arg("-buildOutput") ?? "Builds/mushroom-unity.apk";
            // 辉光需要 HDR：打开所有 URP 资源的 HDR
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                if (asset == null) continue;
                asset.supportsHDR = true;
                EditorUtility.SetDirty(asset);
            }
            AssetDatabase.SaveAssets();

            // 上架信息（按 VibeLab 规则）：版本号写成 V主.次.修，且必须和 APK 的 versionName 一致；
            // 启动图标和商店图标用同一张图（PICO World/上架准备/assets/icon.jpg 由同一张原图转成）。
            // 包名、自定义签名不在这里改：VibeLab 要求关闭自定义签名，改包名要整套重新导出。
            PlayerSettings.productName = "穹顶植物园";
            PlayerSettings.bundleVersion = "V1.0.0";
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Mushroom/Icon/icon_1024.png");
            if (icon != null) PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            else Debug.LogWarning("[MushroomBuild] icon missing: Assets/Mushroom/Icon/icon_1024.png");

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/SampleScene.unity" },
                locationPathName = outPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(opts);
            var s = report.summary;
            Debug.Log($"[MushroomBuild] result={s.result} errors={s.totalErrors} size={s.totalSize / 1048576f:F1}MB time={s.totalTime} out={outPath}");
            if (Application.isBatchMode)
                EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
