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

日常真机测试使用 `Freeman.Editor.SpaceProBuildOnce.BuildDeviceTest` 作为上述命令的 `-executeMethod`。它生成 `Builds/SpacePro/Freeman-Space-Pro-Device-Test.apk`，应用名为 **Freeman Dev**，与原版 Freeman 分开安装。使用同一签名更新时，运行 `pico-cli app install Builds/SpacePro/Freeman-Space-Pro-Device-Test.apk --replace`。安装完成后，可以拔掉数据线，在头显应用库中打开 Freeman Dev。内置歌曲、谱面和封面随 APK 安装。

## 三点场地校准

开场或在选曲大厅按 X 重新校准时，游戏会临时开启环境透视，先显示「自定义边界」引导。请先在原地看清周围。

1. 短按手柄 HOME 键，在控制中心的「VR 安全」中选择「自定义边界」。若菜单名称不同，可在系统设置的「安全防护」中查找安全边界。参见 [PICO 健康与安全须知](https://lf9-cdn-tos.draftstatic.com/obj/ies-hotsoon-draft/Pico/63039a90-dc96-4bdd-9d20-d210ffac1909_zh.html)。
2. 按系统提示只圈出空地，避开墙、家具和地面障碍。在边界内留出至少 2 米 × 2 米的标定区，四周保留缓冲空间。空间不足时请换到更大的空地。
3. 设好边界后返回游戏，按 A 确认。已有合适的自定义边界可直接确认。此时还没有记录角点。到达每个角后分别按 A 标记，三个角都应在边界内。标记前按 B 可重看引导，已标记角点时按 B 重置角点。

若透视或追踪不可用，请停在原地等待恢复。校准完成后，背景恢复为全局设置中的选择。若系统追踪原点改变，旧角点会清空，并再次显示引导。游戏中的确认只用于继续流程，游戏不会修改或验证 PICO 的系统边界，也不检测障碍物。

### 验证标定透视

佩戴头显后先站在原地。边界引导和三个角点的提示周围都应能看到真实房间。从系统边界设置返回游戏后也应能看见房间。如果只看到文字、黑底或网格，请停止标定。不要通过关闭系统边界来排查。

在开发机上用 `adb logcat -s Unity` 查找 `[Freeman] XR background`。Android 的 Mobile 画质应使用 `Mobile_RPAsset`，XR 相机应关闭 HDR 和后处理，以透明黑色清屏并保留 Alpha 通道。单独看到 `OpenXR passthrough requested: True` 只能确认发出了请求。修改场景或渲染配置后可运行 `CalibrationEyeBufferPreservesPassthroughAlpha` 检查配置，再在头显中确认画面。

## 游戏设置

开局用右手柄 **A** 标记空旷区域的三个角，顺序不限。例如可以沿边走「左下 → 右下 → 右上」，第四角会自动算出。两条边至少各 `2 m`。

选曲时，同一首歌的所有难度共用起点。大厅按完整的 `7 × 7` 格（两轴 `0..7`，边长为 `7 × 步长`）以及各难度实际音符的可达范围放置起点。切换难度不会移动海报或地标；修改步长、臂长或重新测量场地才会重新放置。

进入半径 `0.50 m` 的地面圆环即可试听，不需要盯着海报。试听从歌曲 `index.json` 的 `preview` 拍开始（含歌曲 offset），一直播放到音频末尾；停顿 2 秒后从同一拍重播。没有有效预览拍号时才从头试听。靠近中心 `0.23 m` 内才会升起圆柱、展开难度和海报侧边的设置；退到 `0.30 m` 外收起。正式开歌或失去追踪时停止试听。

在中心看向海报，整张海报亮起青色边框后，用右摇杆**左右**切换难度，按 **A** 开歌。歌曲立即进入倒计时，选中的海报闪光后用 `2.2 s` 缩小淡出。按 **B** 编辑设置，上下选行、左右调值（包括流速），**A / B** 结束编辑而不开歌。离开圆柱也可按 **B** 调整全局设置。

在歌曲地标转身看向海报反方向，臂长预览的经纬网球面才会淡入。四个 Tap 从左上开始，按左上、右上、右下、左下的顺序每 `1.5 s` 出现一个，循环播放。转回海报或侧边设置，预览会隐藏，但歌曲试听不会中断；再次转身从左上重新开始。球面半径等于臂长，地上金色小圆是玩家当前位置，青色圆环是相隔半格的示例站位（步长为零时重合）。Tap 使用当前音符半径、高度和流速，不可击打，没有音效或振动。`Scroll speed` 的 `2.0×` 将渐入时长减半。

`Vibration strength` 按 `10%` 一档调节手柄的总振动强度，范围 `0–200%`，默认 `100%`；`0%` 关闭游戏振动，包括 Hold 持续振动。`Tap prediction k` 是 Tap 判定线段 `x → x + v*k` 的预测时长，默认 `0.25 s`，设为 `0` 不向前预测。Tap、预测射线与 Flick 共用最近 `40 ms` 的时间加权平均速度向量，以降低逐帧追踪抖动；追踪中断或暂停恢复时会清空速度历史。

`Hold judgement thickness` 调整手柄离 Hold/Slide 长条轨迹的判定容差；此设置只影响命中判定，不改变长条显示宽度。默认 `18 cm`，范围 `5–50 cm`。

`Note height (all songs)` 调整所有歌曲的音符和判定高度。未设置过时默认比原基准低 `15 cm`；已保存的数值不变。向左降低、向右升高，每档 `5 cm`，范围 `−50` 到 `+50 cm`。设置自动保存，下次进曲生效，地面网格和选曲海报保持原位。

手动游玩时，所有音符都取最接近谱面拍点的有效命中。Flick 在拍点前后 `100 ms` 内（含边界）有效划中即为 Perfect，没有 Good。Tap 和 Hold 起手（含带方向的长条）仍按时间误差评级：不超过 `65 ms` 为 Perfect，超过 `65 ms` 且不超过 `100 ms` 为 Good。任何音符在 `±100 ms` 内都没有有效命中则为 Miss。提前打中时，游戏会等到确认没有更近的命中再播音效、特效和震动。Autoplay 仍按谱面拍点触发。

Hold 头判中后，从起点沿已显示的长条顺序划到终点才算完成。划过的部分立即消失；跳到后段不会推进，可以回到剩余长条的起点继续，也可以换手。不必按住扳机。白圈只提示节拍，可以领先白圈，也可在尾拍后 **0.3 秒**内补划。整条静止时需要实际接触满整段时长。Hold 只在起手播放音效；完成仍有特效和震动，录制模式也没有尾音。

## 素材来源

歌曲、封面及谱面沿用 `fnHoj/freeman`（原有选曲资源对应提交 `7efc2b200fdc467b326be9706d260e8d82a8533b`；新增「命日」对应提交 `6a9bb5cc3426ea73b369007e4b65bfc8bc8c2dea`）。原型 Tap/Flick 音效来自 `phigros.work` 的社区整理，官方再分发许可尚未核实。本仓库用于私有开发，不另行授予第三方音乐、封面、谱面、音效或 SDK 的使用或再分发许可；对外分享工程或 APK 前请确认授权或替换相应素材。
