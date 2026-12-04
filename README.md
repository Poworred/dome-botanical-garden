# 穹顶植物园

PICO 头显上的沉浸式穹顶：观众站在穹顶中央，屏面上的天空、图案和花园随一首约 3 分 23 秒的曲子生长、变化。

应用播放一段 8K 360° 全景视频，并把它投到按场地尺寸搭的穹顶屏上，不做实时渲染。视频已经放在工程里，直接打包，安装包里就带着视频（安装包约 1.8 GB）。

## 下载

视频有 1.7 GB，超过 GitHub 普通文件 100 MB 的上限，用 Git LFS 存在仓库里。下载工程请用 git clone，并先装好 Git LFS：

```bash
git lfs install
git clone https://github.com/Poworred/dome-botanical-garden.git
```

网页上的 Download ZIP 里只有视频的占位文件，没有视频本体。克隆时如果没装 Git LFS，装好后在仓库根目录运行 `git lfs pull` 补下视频。打包前会自动检查视频是否完整，不完整就直接报错，不会打出没有视频的安装包。

## 环境

- Unity 6000.3.25f1
- URP 17.3，PICO Unity SDK（XR、SpatialAdapter，详见 `Packages/manifest.json`）
- 目标平台：Android（PICO）
- 打包时视频会在中间文件里复制好几份，磁盘至少留 15 GB 空闲。

## 结构

- 构建场景只有 `Assets/Scenes/SampleScene.unity`。播放器不在场景文件里，场景加载后由 `Assets/Dome/Scripts/VideoDome.cs` 自动启动。
- 视频：`Assets/StreamingAssets/filtered_noise_360.mp4`，野菩萨原作整首的 8K 360° 单目全景，8192 × 4096、30 fps、3 分 22.7 秒、H.265，带整首混音。打包时原样（不压缩）放进安装包，应用直接从安装包里读。
- 穹顶屏的网格由 `Assets/Dome/Scripts/DomeGeometry.cs` 按场地尺寸生成，着色器在 `Assets/Dome/Resources/Shaders/`。
- 打包前的视频检查：`Assets/Mushroom/Editor/VideoBuildCheck.cs`。

## 观看方式和操作

- **穹顶**（默认）：视频投到按场地尺寸建的穹顶屏上，屏下沿落在真实地板上。
- **大球**：按 X 切换，视频贴在包住头部的大球内侧，和普通 360° 全景一样。
- **手柄**：右摇杆左右 = 上一段 / 下一段（共 11 段）；左摇杆左右 = 后退 / 前进 10 秒；A = 从头播；B = 暂停 / 继续；X = 穹顶 / 大球。
- 摘下头显再戴上会重新对齐朝向；离开超过 20 秒，回来时从头播。

## 打包

菜单 **Mushroom → Build APK**，或用命令行参数 `-executeMethod Mushroom.EditorTools.MushroomBuild.BuildApk`，产物输出到 `Builds/mushroom-unity.apk`。

## 视频校验

- 大小：1,734,164,922 字节
- SHA256：`06e86b975c173da9a412ae6263c2f3a77819dec4c82004779ced578a31b76fc2`

## 当前应用信息

- 应用名（`productName`）：穹顶植物园
- 包名：`com.example.mushroom.unity`（占位，上架前按 PICO World 的要求修改）
