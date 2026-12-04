using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mushroom.Dome.EditorTools
{
    /// <summary>
    /// Assets/Dome/Resources/Canvas/*_atlas.png 自动按 Texture2DArray 导入：
    /// 2 列 × 3 行切成 6 片；安卓用 ASTC 6x6 压缩；开 mipmap；最大尺寸 16384。
    /// 图集由 tools/canvas_prep.py 生成。
    /// </summary>
    public class CanvasAtlasImporter : AssetPostprocessor
    {
        // 改了导入设置要升版本号，Unity 才会重新导入图集
        public override uint GetVersion() => 3;

        void OnPreprocessTexture()
        {
            var p = assetPath.Replace('\\', '/');
            if (!p.Contains("/Dome/Resources/Canvas/") || !Path.GetFileName(p).EndsWith("_atlas.png")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2DArray;
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.flipbookColumns = 2;
            s.flipbookRows = 3;
            ti.SetTextureSettings(s);
            ti.sRGBTexture = true;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 4;
            ti.maxTextureSize = 16384;
            // 每片缩放到 2 的幂（3288×3450 → 4096×4096）：Unity 在安卓上不压缩非 2 的幂的 Texture2DArray，
            // 不缩放会变成未压缩的 346MB；缩放后 ASTC 6x6 约 60MB，内容只是轻微放大，不损失细节。
            ti.npotScale = TextureImporterNPOTScale.ToNearest;
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android", overridden = true, maxTextureSize = 16384,
                format = TextureImporterFormat.ASTC_6x6, compressionQuality = 50,
            });
        }
    }
}
