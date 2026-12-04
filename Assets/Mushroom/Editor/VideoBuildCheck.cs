using System.IO;
using System.Text;
using Mushroom.Dome;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Mushroom.EditorTools
{
    /// <summary>
    /// 打包前检查视频：安装包里必须带上完整的 Assets/StreamingAssets/filtered_noise_360.mp4。
    /// 仓库用 Git LFS 存这个视频；没装 Git LFS 时克隆下来的只是几百字节的占位文件，
    /// 这里直接让打包失败并说明怎么补，免得打出一个没有视频的安装包。
    /// </summary>
    public class VideoBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            string path = Path.Combine(Application.dataPath, "StreamingAssets", VideoDome.FileName);
            var fi = new FileInfo(path);
            if (!fi.Exists)
                throw new BuildFailedException($"[VideoBuildCheck] 缺少视频 Assets/StreamingAssets/{VideoDome.FileName}，安装包里必须带上它。");
            if (fi.Length < 1024 * 1024)
            {
                byte[] bytes = File.ReadAllBytes(path);
                string head = Encoding.ASCII.GetString(bytes, 0, System.Math.Min(bytes.Length, 64));
                string why = head.StartsWith("version https://git-lfs")
                    ? "这是 Git LFS 的占位文件，视频本体还没下载"
                    : "文件太小，不是完整的视频";
                throw new BuildFailedException(
                    $"[VideoBuildCheck] {why}（{fi.Length} 字节）。请安装 Git LFS，在仓库根目录运行 git lfs pull，再打包。");
            }
            Debug.Log($"[VideoBuildCheck] video ok: {fi.Length} bytes");
        }
    }
}
