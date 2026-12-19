# LaneReader · 冰与火之舞读谱悬浮窗

一个轻量的 4K 读谱悬浮窗，在《冰与火之舞》(A Dance of Fire and Ice / ADOFAI) 的画面上叠加谱面与排键提示，帮助看清每一段节奏与换键。完全本地运行，无网络、无后台，纯 WinForms / GDI+，不向游戏注入任何代码、不发送任何按键。

![截图](docs/screenshot.png)

## 下载

见 [Releases](../../releases) 最新版 `LaneReaderOverlay.exe`，单文件，解压即用，无需安装。

## 功能

- 自动跟随游戏内存，实时显示当前谱面与排键提示
- 三档谱面数据源，内存读取失败时自动回退到磁盘谱面
- 排键手法：轮指/交替（Fingering）、单手重置（TimeReset）、分手（Hand）
- 透明无边框悬浮窗，支持鼠标穿透与任意拖动
- osu! 皮肤导入（`.osk` / `.zip` / PNG），自定义配色与渲染
- 深色设置界面（Win11 / Fluent 风格）

## 快速上手

1. 启动游戏并进入谱面。
2. 运行 `LaneReaderOverlay.exe`。
3. 悬浮窗自动跟随游戏窗口，实时显示谱面与排键提示。

若未自动识别：按 `F6` 手动选择谱面文件，或按 `F7` 刷新数据源。

## 使用

### 热键

| 按键 | 功能 |
| --- | --- |
| `F1` | 鼠标穿透开关 |
| `F2` | 显示 / 隐藏悬浮窗 |
| `F3` | 切换排键手法 |
| `F4` / `F5` | 减小 / 增大音符提前量 |
| `F6` | 手动选择谱面 |
| `F7` | 刷新数据源 |
| `F8` | 打开设置 |
| `Ctrl+Alt+方向键` | 移动悬浮窗 |
| 右键 | 快捷菜单 |

### 谱面数据源

| 模式 | 说明 |
| --- | --- |
| 自动（优先游戏内存） | 先尝试从游戏内存读取，失败自动回退到磁盘谱面 |
| 仅游戏内存 | 只从游戏内存读取 |
| 仅磁盘谱面 | 只读取磁盘上的 `.adofai` 谱面文件 |

### 设置

设置保存在 `%APPDATA%\LaneReader\overlay.ini`；程序同目录不存在该文件时，使用同目录的 `overlay.ini`。全部设置项均可在 `F8` 设置界面中调整，无需手改配置文件。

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

- **内存读取**：`MmfReader` 直接读 FrostBeat 桥发布的共享内存，不注入、不改写游戏。
- **磁盘回退**：`ChartPathScanner` 扫描游戏进程内存得到 `.adofai` 路径，再由 `AdofaiChart` 解析，供内存读取不可用时兜底。
- **排键**：`PlannerBridge` 统一调度 `FingeringPlanner` / `TimeResetPlanner` / `HandPlanner`，`DoublePressMerge` 负责双押合并。
- **渲染**：`OverlayForm` 用 GDI+ 双缓冲绘制；`OsuSkin` / `SkinImporter` 负责皮肤资源与 `skin.ini` 解析。

## 目录结构

```
src/      生产源码（WinForms，C#，.NET Framework 4.8.1）
tools/    诊断探针（命令行调试工具，不参与悬浮窗本体）
tests/    回归测试源码
docs/     截图等文档资源
build.bat 一键编译脚本
```

### src/ 源码职责

| 文件 | 职责 |
| --- | --- |
| `Program.cs` | 入口：解析参数、互斥单实例、启动主窗口 |
| `OverlayForm.cs` | 主窗口：渲染、帧循环、热键、右键菜单、鼠标穿透 |
| `SettingsForm.cs` | 设置界面（四页：外观 / 皮肤 / 排键 / 数据源与关于） |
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
| `OsuSkin.cs` / `SkinImporter.cs` | osu! 皮肤加载与 `skin.ini` 解析 |
| `src/assets/` | 默认蓝白音符皮肤图片（编译为嵌入资源） |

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
