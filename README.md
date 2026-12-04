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

## 360° 视频（上架版本必须带上）

头显里应该看到的是这段视频：野菩萨原作整首的 8K 360° 单目全景，8192 × 4096、30 fps、3 分 22 秒、H.265，带整首混音。它用原作源码渲出，已核对与原版成片逐帧一致。工程里的实时渲染只是没有视频时的备用，效果和原作差很多，不能作为上架版本。

- **下载**：本仓库 Releases 里的 `filtered_noise_360.mp4`（1,734,164,922 字节）。文件超过 GitHub 单个文件 100 MB 的上限，所以不在 git 里。
- **校验**：SHA256 `06e86b975c173da9a412ae6263c2f3a77819dec4c82004779ced578a31b76fc2`
- **应用怎么找视频**：启动时只检查 `Application.persistentDataPath/filtered_noise_360.mp4`，也就是 `/sdcard/Android/data/<包名>/files/filtered_noise_360.mp4`。有就播视频（`Assets/Dome/Scripts/VideoDome.cs`），没有就退回实时版（`DomeScene.cs`）。
- **在头显上测试**：

  ```bash
  adb push filtered_noise_360.mp4 /sdcard/Android/data/com.example.mushroom.unity/files/
  ```

  路径里的 `com.example.mushroom.unity` 是当前包名，改包名后路径要跟着改。卸载应用会把这个目录连同视频一起删掉。
- **上架**：普通用户的设备上没有这个文件。上架版本要按 PICO World 的打包方式把视频带进安装包，或者在首次启动时下载，同时修改 `VideoDome.VideoPath` 和 `VideoDome.Available`，让应用找得到视频。

## 打包

菜单 **Mushroom → Build APK**，或用命令行参数 `-executeMethod Mushroom.EditorTools.MushroomBuild.BuildApk`，产物输出到 `Builds/mushroom-unity.apk`。

## 当前应用信息

- 应用名（`productName`）：穹顶植物园
- 包名：`com.example.mushroom.unity`（占位，上架前按 PICO World 的要求修改）
