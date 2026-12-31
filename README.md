# LaneReader · 冰与火之舞读谱悬浮窗

一个轻量的 4K 读谱悬浮窗，在《冰与火之舞》(A Dance of Fire and Ice / ADOFAI) 的画面上叠加谱面与排键提示，帮助看清每一段节奏与换键。完全本地运行，无网络、无后台，纯 WinForms / GDI+；本程序自身不注入、不修改游戏内存、不发送任何按键。内置 FrostBeat 桥检测与一键修复，仅在你点击修复时才会改写游戏文件，并自动备份原文件。

![截图](docs/screenshot.png)

## 下载

见 [Releases](../../releases) 最新版发布包 `LaneReader-v1.2.0.zip`，解压即用，无需安装。请完整解压整个压缩包后再运行 `LaneReaderOverlay.exe`，并保留同目录的 `FrostBeat.Bridge.dll`——缺少它时「安装/修复 FrostBeat 补丁」不可用。

## 功能

- 自动跟随游戏内存，实时显示当前谱面与排键提示
- 三档谱面数据源，内存读取失败时自动回退到磁盘谱面
- 排键手法：轮指/交替（Fingering）、单手重置（TimeReset）、分手（Hand）
- 透明无边框悬浮窗，支持鼠标穿透与任意拖动
- osu! 皮肤导入（`.osk` / `.zip` / PNG），自定义配色与渲染
- 内置 FrostBeat 桥检测与一键修复：启动时检查游戏内注入桥，未注入会在悬浮窗内提示，点击「一键修复」才会安装/修复并自动备份游戏原文件
- 深色卡片式设置界面（外观 / 皮肤 / 排键 / 数据源 / 关于 五页），统一圆角深色控件、单侧自绘滚动条与轻量过渡动效

## 快速上手

1. 启动游戏并进入谱面。
2. 运行 `LaneReaderOverlay.exe`。
3. 悬浮窗自动跟随游戏窗口，实时显示谱面与排键提示。

若未自动识别：右键悬浮窗选择「选择谱面…」手动指定谱面文件。

## 使用

### 托盘与右键菜单

程序运行时始终驻留系统托盘。右键悬浮窗可打开快捷菜单：

- 设置、选择谱面、鼠标穿透开关、隐藏到托盘、安装/修复 FrostBeat 补丁、退出
- 悬浮窗支持按住左键拖动调整位置

托盘图标：

- 左键单击 / 双击：恢复悬浮窗
- 右键菜单：显示悬浮窗、隐藏到托盘、鼠标穿透开关、退出程序

隐藏到托盘后，悬浮窗不再出现在任务栏与桌面上，只保留托盘图标。

### 谱面数据源

| 模式 | 说明 |
| --- | --- |
| 自动（优先游戏内存） | 先尝试从游戏内存读取，失败自动回退到磁盘谱面 |
| 仅游戏内存 | 只从游戏内存读取 |
| 仅磁盘谱面 | 只读取磁盘上的 `.adofai` 谱面文件 |

### 设置

设置保存在 `%APPDATA%\LaneReader\overlay.ini`；程序同目录不存在该文件时，使用同目录的 `overlay.ini`。全部设置项均可在设置界面中调整（右键悬浮窗 → 设置…），无需手改配置文件。设置界面分为外观、皮肤、排键、数据源、关于五页，采用深色卡片式布局与统一的圆角控件，修改后点「应用」保存生效。

## 工作原理

```
游戏进程 (ADOFAI)
   │  FrostBeat 注入桥（第三方模组，游戏内）把谱面与状态写入共享内存
   ▼
共享内存  Local\FrostBeat.ReadOnly.<pid>
   ▼
MmfReader  解析共享内存 → Snapshot（节拍列表、歌曲时间、播放/暂停/关卡状态）
   ▼
LiveChart  维护平滑时钟（两次共享内存刷新之间做外推），输出当前谱面快照
   ▼
PlannerBridge  按选中的排键手法，把节拍列表换算成「音符 + 落键道」序列
   ▼
OverlayForm  透明置顶窗口，逐帧渲染音符、轨道、排键提示与顶部信息栏
```

- **内存读取**：`MmfReader` 直接读 FrostBeat 桥发布的共享内存，本程序不注入、不改写游戏内存。
- **FrostBeat 桥**：游戏内的注入桥是第三方模组。本程序启动后检测它是否就位，未就位时在悬浮窗内提示；仅当用户点击「一键修复」或右键菜单的「安装/修复 FrostBeat 补丁」时，`BridgePatcher` 才会修补 `Assembly-CSharp.dll` 并部署 `FrostBeat.Bridge.dll`，修改前会把原文件按时间戳备份到 `FrostBeatBackup`，备份不会被覆盖。
- **磁盘回退**：`ChartPathScanner` 扫描游戏进程内存得到 `.adofai` 路径，再由 `AdofaiChart` 解析，供内存读取不可用时兜底。
- **排键**：`PlannerBridge` 统一调度 `FingeringPlanner` / `TimeResetPlanner` / `HandPlanner`，`DoublePressMerge` 负责双押合并。
- **渲染**：`OverlayForm` 用 GDI+ 双缓冲绘制；`OsuSkin` / `SkinImporter` 负责皮肤资源与 `skin.ini` 解析。

## 目录结构

```
src/      生产源码（WinForms，C#，.NET Framework 4.8.1）
assets/   图标与 Logo 源文件（SVG）及生成的 PNG / ICO 资源
tools/    诊断探针（命令行调试工具，不参与悬浮窗本体）
tests/    回归测试源码
docs/     截图等文档资源
build.bat 一键编译脚本
```

### src/ 源码职责

| 文件 | 职责 |
| --- | --- |
| `Program.cs` | 入口：解析参数、互斥单实例、启动主窗口 |
| `OverlayForm.cs` | 主窗口：渲染、帧循环、托盘图标、右键菜单、鼠标穿透 |
| `SettingsForm.cs` | 设置界面（五页：外观 / 皮肤 / 排键 / 数据源 / 关于） |
| `SettingsStore.cs` | 设置模型 + `overlay.ini` 读写 |
| `SettingsUi.cs` / `SettingRows.cs` | 设置界面的自绘控件（开关、滑块、卡片、按键徽章等） |
| `MmfReader.cs` | 共享内存读取 + `Snapshot`/`Beat` 结构 |
| `LiveChart.cs` | 平滑时钟 + 当前谱面状态机 |
| `PlannerBridge.cs` | 排键调度：把节拍换算成落键道 |
| `FingeringPlanner.cs` | 排键手法：轮指 / 交替 |
| `TimeResetPlanner.cs` | 排键手法：单手重置 |
| `HandPlanner.cs` | 排键手法：分手 |
| `DoublePressMerge.cs` | 双押合并 |
| `Note.cs` | 音符数据结构 |
| `AdofaiChart.cs` / `MiniJson.cs` | `.adofai` 谱面文件解析（JSON） |
| `ChartPathScanner.cs` | 扫描游戏内存获取谱面路径 |
| `SongClock.cs` | 磁盘谱面的 BPM / 时间估算 |
| `BridgePatcher.cs` | FrostBeat 桥检测、一键安装/修复，修改前按时间戳备份游戏原文件 |
| `OsuSkin.cs` / `SkinImporter.cs` | osu! 皮肤加载与 `skin.ini` 解析 |
| `src/assets/` | 默认蓝白音符皮肤图片（编译为嵌入资源） |
| `assets/` | 应用图标与 Logo（SVG 源文件及生成的 PNG / ICO，`build.bat` 嵌入 exe） |

### tools/ 诊断探针

| 探针 | 用途 |
| --- | --- |
| `MmfProbe.cs` | 读取共享内存，打印谱名 / 节拍数 / 歌曲时间 / 状态位 |
| `Probe.cs` | 打印 `LiveChart` 的当前快照与状态 |
| `ScanPath.cs` | 扫描游戏内存，打印 `.adofai` 路径 |
| `PathProbe.cs` | 打印内存中谱面路径的原始字节 |
| `ChartProbe.cs` | 读入谱面文件并跑一遍排键，打印落键序列 |

### tests/ 回归测试

| 测试 | 覆盖 |
| --- | --- |
| `Selftest.cs` | 三种排键手法的冒烟测试 |
| `LayoutTests.cs` | 设置界面布局、异常输入回退等 |
| `SkinImportTests.cs` | 皮肤导入与资源回退 |
| `MmfReaderTests.cs` | 共享内存读取、时钟插值 |

## 构建

### 依赖

- **.NET Framework 4.8.1** 开发环境
- **Roslyn `csc`** 编译器：优先使用 VS2022 BuildTools 自带版本，缺失时回退到系统 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`

### 步骤

```
build.bat
```

`build.bat` 会把 `assets\lanereader.ico` 设为 `LaneReaderOverlay.exe` 的程序图标，并把 `lanereader.ico`、`icon.png`、`logo.png` 作为嵌入资源编译进 exe，供窗口标题栏、系统托盘、侧边栏 Logo 与关于页使用。

### 产物

输出到 `out\`：

| 产物 | 说明 |
| --- | --- |
| `LaneReaderOverlay.exe` | 悬浮窗本体（单文件发布） |
| `LaneReader.SelfTest.exe` | 排键冒烟测试 |
| `LaneReader.*.exe`（Probe/PathProbe/ChartProbe/ScanPath）、`MmfProbe.exe` | 诊断探针 |
| `LaneReader.LayoutTests.exe` 等 | 回归测试 |

## 免责声明

本工具为读谱辅助，仅显示信息、不向游戏发送任何按键。请遵守游戏官方规则，自行承担使用风险。
