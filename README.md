# 穹顶植物园

PICO 头显上的沉浸式穹顶：观众站在穹顶中央，屏面上的天空、图案和花园随一首约 3 分 23 秒的曲子生长、变化。

## 环境

- Unity 6000.3.25f1
- URP 17.3，PICO Unity SDK（XR、SpatialAdapter，详见 `Packages/manifest.json`）
- 目标平台：Android（PICO）

## 结构

- 构建场景只有 `Assets/Scenes/SampleScene.unity`。穹顶不在场景文件里，场景加载后由 `Assets/Dome/Scripts/DomeScene.cs` 自动生成。
- 运行时有两种模式：
  - **视频模式**：头显里有 360° 全景视频时，由 `VideoDome.cs` 播放该视频。
  - **实时模式**：没有视频时，由 `DomeScene.cs`、`Garden.cs`、`ShowController.cs` 实时渲染。分段表在 `Assets/Dome/Resources/Show/show.json`，shader 在 `Assets/Dome/Resources/Shaders/`。
- 整首音频和分轨驱动数据在 `Assets/Mushroom/Resources/Audio/`（`mushroom_full.wav` 是整首混音）。

## 360° 视频

视频文件不在仓库里，另行提供。文件名必须是 `filtered_noise_360.mp4`，放在应用的外部存储目录：

```bash
adb push filtered_noise_360.mp4 /sdcard/Android/data/com.example.mushroom.unity/files/
```

路径里的 `com.example.mushroom.unity` 是当前包名，改包名后路径要跟着改。

## 打包

菜单 **Mushroom → Build APK**，或用命令行参数 `-executeMethod Mushroom.EditorTools.MushroomBuild.BuildApk`，产物输出到 `Builds/mushroom-unity.apk`。

## 当前应用信息

- 应用名（`productName`）：穹顶植物园
- 包名：`com.example.mushroom.unity`（占位，上架前按 PICO World 的要求修改）
