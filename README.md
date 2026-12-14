# AI Agent 桌面伴侣与统一通知小管家

跨平台原生桌面应用（**macOS 原生 Swift + SwiftUI** / **Windows 10/11 原生 .NET 8 WPF**），内置 16×16 像素小机器人 **Seekinward**，统一接收并管理 **Antigravity、Claude Code、Codex** 的任务状态与通知。

## 核心特性

- **双形态一键切换**（托盘/菜单栏或右键小机器人）：
  - **像素小机器人 Seekinward**：16×16 像素帧动画（待机眨眼、思考扫视、执行敲键盘、等待审批问号、完成跳跃撒花、报错冒烟），支持小/中/大三档尺寸。
  - **极简悬浮胶囊**：半透明圆角 HUD 悬浮胶囊（macOS `.hudWindow` 毛玻璃 / Windows 深色半透明圆角悬浮胶囊），支持贴合 MacBook 刘海下方或 Windows 屏幕顶部居中与边缘。
- **拖拽 & 磁吸停靠**：自由拖拽，靠近屏幕四边或特定区域（macOS 刘海两侧、Windows 顶部居中）自动吸附并记忆位置。
- **随时一键隐藏与呼出**：
  - 全局快捷键一键秒藏秒开：macOS 默认 **`⌥⌘P`**（无需辅助功能权限，可切 `⌃⌥S` / `⌥⇧S` / 关闭），Windows 默认 **`Alt+Shift+P`**（免管理员，可切 `Ctrl+Alt+S` / `Ctrl+Alt+P` / 关闭）。
  - 鼠标悬停小机器人/胶囊左上角浮现隐藏小按钮，或从右键菜单 / 系统托盘（菜单栏）首行切换显示与隐藏；可选开启「隐藏时有新提醒自动现身」。
- **前台免打扰 & 单条覆盖常驻气泡**：当前停留在目标应用（如 Antigravity）内时自动静默不弹窗不响铃，切出到其他应用后弹出常驻提醒气泡；新消息直接覆盖上一条，保持桌面清爽（托盘/菜单栏保留最近 20 条历史记录），点击气泡直接切回目标窗口并消除提醒。
- **极速不阻塞 Hook 桥**：
  - macOS 通过用户私有 Unix Domain Socket（`0600`）毫秒级上报，Windows 通过当前用户独占 Named Pipe 上报。
  - Antigravity 严格输出 `{}`，且不修改 `PreToolUse` 权限审批策略。
- **全屏自动隐藏 & 提示音 & 开机自启**：支持全屏应用（如游戏/视频/IDE 全屏）自动隐藏、状态提示音开关以及登录自启配置。

---

## macOS 使用指南

### 常用命令

```bash
# 运行协议与 Socket 单元测试
swift run SeekinwardTests

# 编译 Release 并组装 ~/Applications/Seekinward.app
./scripts/build-app.sh

# 安装 / 更新 Hooks（默认仅 Antigravity；--all 同时配置 Antigravity + Claude Code + Codex）
./scripts/install-hooks.sh --all

# 启动应用
open ~/Applications/Seekinward.app

# 配置登录自启（卸载加 --uninstall）
./scripts/install-launchagent.sh
```

### 快速测试通知

```bash
~/Applications/Seekinward.app/Contents/MacOS/seekinward-hook \
  --source antigravity --test done --summary "构建与单测全部通过！"
```

---

## Windows 使用指南

### 环境要求

- Windows 10 / 11
- **.NET 8 Desktop Runtime / SDK**（编译构建与运行单元测试需安装 .NET 8 SDK）

### 常用命令（PowerShell）

```powershell
# 运行单元测试
dotnet test windows/Seekinward.sln

# 编译 Release 并发布至 %LOCALAPPDATA%\Seekinward\
.\windows\scripts\build-app.ps1

# 安装 / 更新 Hooks（默认仅 Antigravity；-All 同时配置 Antigravity + Claude Code + Codex）
.\windows\scripts\install-hooks.ps1 -All

# 启动应用
Start-Process "$env:LOCALAPPDATA\Seekinward\Seekinward.exe"

# 配置开机自启（卸载加 -Uninstall）
.\windows\scripts\install-startup.ps1
```

### 快速测试通知

```powershell
& "$env:LOCALAPPDATA\Seekinward\seekinward-hook.exe" `
  --source antigravity --test done --summary "构建与单测全部通过！"
```

---

## 项目结构说明

```text
Seekinward/
├── Package.swift                 # macOS Swift Package 清单
├── Sources/
│   ├── SeekinwardApp/            # macOS 主应用（SwiftUI 伴侣、状态存储、全局快捷键、Socket 服务端）
│   ├── SeekinwardHook/           # macOS Hook CLI（seekinward-hook）
│   └── SharedProtocol/           # macOS 共享事件协议与 Hook 适配器
├── Tests/SeekinwardTests/        # macOS 单元测试
├── scripts/                      # macOS 构建、Hook 安装与 LaunchAgent 自启脚本
├── windows/
│   ├── Seekinward.sln            # Windows .NET 8 解决方案
│   ├── src/
│   │   ├── Seekinward.App/       # Windows WPF 主应用（像素小机器人、悬浮胶囊、托盘、Named Pipe 服务端）
│   │   ├── Seekinward.Hook/      # Windows Hook CLI（seekinward-hook.exe）
│   │   └── Seekinward.SharedProtocol/ # Windows 共享事件协议、Named Pipe 传输与 Hook 适配器
│   ├── tests/Seekinward.Tests/   # Windows xUnit 单元测试
│   └── scripts/                  # Windows 构建、Hook 安装与开机自启脚本
└── docs/                         # 设计规格与实施计划文档
```
