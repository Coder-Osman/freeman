# Freeman · PICO 空间音游

这是 Freeman 的 Unity/PICO 私有开发仓库，不含原网页版。玩家在校准后的场地内选曲、移动，并用手柄完成 Tap、Flick 和 Hold。当前选曲包含《月光》13+ 与《海底谭》6、13。

## 打开工程

1. 安装 Git，在 Unity Hub 安装编辑器 **6000.3.25f1**，并勾选 **Android Build Support**、**Android SDK & NDK Tools** 和 **OpenJDK**。
2. 克隆本仓库，在 Unity Hub 中添加**仓库根目录**（包含 `Assets/`、`Packages/`、`ProjectSettings/`）。首次打开时保持联网，等待 Unity 按 `Packages/packages-lock.json` 解析依赖并导入资源。
3. 打开 `Assets/Freeman/Scenes/RhythmPrototype.unity`。开发 PICO 版时在 **File → Build Profiles** 切换到 **Android**。编辑器内要预览场地与选曲流程，可在场景的 `RhythmGame` 组件上勾选 `Preview Room`。

## 运行测试

退出 Play 模式，选择 **Freeman → Run Edit Mode Regression Tests**。结果保存在本机 `Logs/Freeman/spatial-editmode-results.xml`，不提交到 Git。

## 构建 PICO APK

先关闭正在打开同一工程的 Unity 编辑器。在仓库根目录运行以下命令（macOS 示例；其他系统请替换 Unity 可执行文件路径）：

```sh
UNITY="/Applications/Unity/Hub/Editor/6000.3.25f1/Unity.app/Contents/MacOS/Unity"
mkdir -p Logs
"$UNITY" -batchmode -quit -projectPath "$PWD" -buildTarget Android \
  -executeMethod Freeman.Editor.SpaceProBuildOnce.Build -logFile "$PWD/Logs/space-pro-build.log"
```

产物：`Builds/SpacePro/Freeman-Space-Pro-Dev.apk`（Android ARM64 Development），同目录有构建报告。构建不会自动安装到头显；APK、缓存、日志与签名密钥均不纳入仓库。

## 游戏设置

场地校准后，在选曲大厅按右手柄 **B** 打开设置，用右摇杆上下选择、左右调整。`Scroll speed` 控制音符从判定前多久开始渐入：`1.0×` 保留谱面原值，`2.0×` 将渐入时间减半，不改变歌曲速度。`Tap prediction k` 是 Tap 判定线段 `x → x + v*k` 的预测时长，默认 `0.25 s`，设为 `0` 不向前预测。两项设置对所有歌曲生效。

## 素材来源

歌曲、封面及谱面沿用 `fnHoj/freeman`（当前选曲资源对应提交 `7efc2b200fdc467b326be9706d260e8d82a8533b`）。原型 Tap/Flick 音效来自 `phigros.work` 的社区整理，官方再分发许可尚未核实。本仓库用于私有开发，不另行授予第三方音乐、封面、谱面、音效或 SDK 的使用或再分发许可；对外分享工程或 APK 前请确认授权或替换相应素材。
