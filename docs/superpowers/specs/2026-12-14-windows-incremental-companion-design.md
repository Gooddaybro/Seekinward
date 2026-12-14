# AI Agent 桌面伴侣与统一通知小管家 — Windows 增量支持与命名升级设计

- **日期**：2026-12-14
- **仓库**：`https://github.com/Gooddaybro/Seekinward`（本地路径 `D:\git\Seekinward`）
- **项目正式名称**：AI Agent 桌面伴侣与统一通知小管家
- **小机器人角色名称**：Seekinward
- **目标平台**：保持原有 macOS 原生版本零破坏，增量新增 Windows 10/11 原生 `.NET 8 WPF` 端实现，双端 1:1 对齐核心体验并共用事件协议。

---

## 1. 目标与边界

### 1.1 核心目标
1. **双平台增量共生**：不破坏仓库根目录已有 macOS Swift 代码、脚本、包名、偏好配置与已安装 Hooks；在同一仓库内新增 `windows/` 实现，使 macOS 与 Windows 均可从同一仓库直接拉取、构建与使用。
2. **体验 1:1 对齐**：Windows 端完整实现 macOS 端所有核心功能：
   - 像素小机器人 **Seekinward**（16×16 像素帧动画、6 种状态、小/中/大三档尺寸、待机低 CPU）与 **极简悬浮胶囊** 双形态一键切换；
   - 自由拖拽与多屏 DPI 感知磁吸停靠（四边/四角 + Windows 顶部居中停靠位）；
   - 全局快捷键一键隐藏/呼出 + 鼠标悬停左上角快捷隐藏按钮 + 托盘首行切换 + 可选“隐藏时有新提醒自动现身”；
   - 前台免打扰 + 单条覆盖常驻气泡 + 切回目标应用自动消除 + 点击气泡/双击小机器人切回目标窗口 + 最近 20 条通知历史；
   - 提示音（含静音）、全屏应用自动隐藏、单实例运行、开机自启；
   - 支持 **Antigravity、Claude Code、Codex**（及 Custom 测试源）的极速不阻塞 Hook 桥与一键安装脚本。
3. **项目名称与角色名称解耦**：
   - **项目正式名称**统一为 **AI Agent 桌面伴侣与统一通知小管家**；
   - **Seekinward** 明确作为像素小机器人的角色名称。

### 1.2 非目标（YAGNI）
- 不将 macOS SwiftUI 重写为跨平台框架（如 Electron/Tauri），保留 macOS 原生零依赖体验。
- 不引入需要额外安装的工具链（如 Rust/MSVC Build Tools）；直接使用本机已安装的 `.NET 8 SDK` + `Microsoft.WindowsDesktop.App 8.0`。
- 不修改 Antigravity 的 `PreToolUse` Hook，确保绝不干预任何 Agent 的权限审批流程。
- 不做云同步、账号系统或复杂独立设置大窗（全部高频设置直接在系统托盘/右键菜单完成，与 macOS 保持一致的轻盈体验）。

---

## 2. 命名规范与向后兼容策略

| 层次 | 名称 / 标识 | 适用范围 |
|---|---|---|
| **项目正式名称** | **AI Agent 桌面伴侣与统一通知小管家** | `README.md` 主标题、GitHub 仓库 Description、Windows 托盘悬停提示与菜单头部、macOS 菜单栏头部与文档说明 |
| **小机器人角色名称** | **Seekinward** | 16×16 像素小机器人称呼、隐藏/显示文案（如“隐藏小机器人 Seekinward”）、模拟测试文案与欢迎说明 |
| **底层技术标识（向后兼容）** | `Seekinward` / `seekinward-hook` | macOS 保留 `Package.swift`、`~/Applications/Seekinward.app`、`seekinward-hook`、`~/Library/Application Support/Seekinward/seekinward.sock`、`UserDefaults` 键名与 `com.seekinward.app` LaunchAgent；Windows 对应 `%LOCALAPPDATA%\Seekinward\`、`Seekinward.exe`、`seekinward-hook.exe`、`%APPDATA%\Seekinward\preferences.json`、Named Pipe `\\.\pipe\seekinward-<user>` |

### macOS 侧最小改动清单
仅做展示层文案同步，不改任何路径、包名、协议或业务逻辑：
1. `README.md`：标题改为 `# AI Agent 桌面伴侣与统一通知小管家`，副标题说明内置像素小机器人 **Seekinward**，并补充 macOS + Windows 双平台构建、Hook 配置、自启与快速测试文档。
2. `Sources/SeekinwardApp/AppDelegate.swift`：菜单栏无障碍描述及顶部/退出展示文案体现项目正式名与小机器人名（例如菜单顶部增加禁用标题项 `AI Agent 桌面伴侣与统一通知小管家`，隐藏项文案为 `隐藏小机器人 Seekinward (...)`，退出项为 `退出小管家`）。
3. `Sources/SeekinwardApp/Views/CompanionRootView.swift` & `Sources/SeekinwardApp/State/AgentStateStore.swift`：右键隐藏项与模拟测试默认文案保持小机器人名 `Seekinward` 与项目定位一致。

---

## 3. 仓库目录结构

```text
Seekinward/
├── Package.swift                               # [保留] macOS Swift Package
├── Sources/
│   ├── SharedProtocol/                         # [保留] macOS 共享协议
│   ├── SeekinwardHook/                         # [保留] macOS Hook CLI
│   └── SeekinwardApp/                          # [微调文案] macOS 菜单栏与桌面伴侣
├── Tests/
│   └── SeekinwardTests/                        # [保留] macOS 单元测试
├── scripts/                                    # [保留] macOS 构建/Hook/自启脚本
├── windows/                                    # [新增] Windows 原生 .NET 8 实现
│   ├── Seekinward.sln
│   ├── src/
│   │   ├── Seekinward.SharedProtocol/
│   │   │   ├── Seekinward.SharedProtocol.csproj
│   │   │   ├── AgentEvent.cs                   # 枚举与统一事件模型（与 Swift JSON 1:1 兼容）
│   │   │   ├── HookAdapter.cs                  # Antigravity / Claude Code / Codex / Custom 适配
│   │   │   ├── SeekinwardPaths.cs              # 配置目录与 Named Pipe 命名规则
│   │   │   └── PipeClient.cs                   # 极速 100ms 超时 Named Pipe 客户端
│   │   ├── Seekinward.Hook/
│   │   │   ├── Seekinward.Hook.csproj
│   │   │   └── Program.cs                      # seekinward-hook.exe CLI（fail-open, Antigravity 输出 {}）
│   │   └── Seekinward.App/
│   │       ├── Seekinward.App.csproj           # net8.0-windows, UseWPF + UseWindowsForms (NotifyIcon)
│   │       ├── App.xaml / App.xaml.cs          # 单实例 Mutex、启动编排、生命周期管理
│   │       ├── Models/
│   │       │   └── PreferencesModels.cs        # DisplayMode, RobotSizePreset, SoundOption, HotKeyPreset, DockPreset, TargetAppOption
│   │       ├── State/
│   │       │   ├── AgentStateStore.cs          # 多会话状态机、前台免打扰、单条覆盖、历史记录
│   │       │   └── PreferencesRepository.cs    # %APPDATA%\Seekinward\preferences.json 容错持久化
│   │       ├── IPC/
│   │       │   └── PipeServer.cs               # 异步 Named Pipe 服务端（当前用户 SID ACL + 256KB 防护）
│   │       ├── Platform/
│   │       │   ├── NativeMethods.cs            # Win32 P/Invoke 集中声明
│   │       │   ├── ForegroundMonitor.cs        # SetWinEventHook 实时前台进程监控 + 全屏检测
│   │       │   ├── GlobalHotKeyManager.cs      # RegisterHotKey 注册与冲突检测
│   │       │   ├── WindowActivator.cs          # 按进程/候选列表恢复并置顶目标窗口
│   │       │   └── SoundPlayerService.cs       # 多套轻量提示音 + 静音
│   │       └── Views/
│   │           ├── FloatingCompanionWindow.xaml / .cs  # 无焦点置顶透明窗、拖拽与多屏磁吸停靠
│   │           ├── PixelRobotControl.cs        # 16×16 像素小机器人 Seekinward 帧动画渲染
│   │           ├── CapsuleView.xaml / .cs      # 极简悬浮胶囊（含 22px 迷你小机器人）
│   │           ├── NotificationBubbleView.xaml / .cs   # 单条覆盖常驻气泡卡片
│   │           └── TrayIconController.cs       # 系统托盘 NotifyIcon + 完整右键菜单
│   ├── tests/
│   │   └── Seekinward.Tests/
│   │       ├── Seekinward.Tests.csproj         # xUnit 测试项目
│   │       ├── HookAdapterTests.cs
│   │       ├── PipeTransportTests.cs
│   │       └── AgentStateStoreTests.cs
│   └── scripts/
│       ├── build-app.ps1                       # 发布到 %LOCALAPPDATA%\Seekinward\
│       ├── install-hooks.ps1                   # 自动备份并配置三大 Agent Hooks
│       └── install-startup.ps1                 # HKCU Run 登录自启安装/卸载
├── docs/
│   └── superpowers/specs/
│       └── 2026-12-14-windows-incremental-companion-design.md
└── README.md                                   # [更新] 双平台文档与新项目名
```

---

## 4. 统一事件协议、Hook 适配与 IPC 设计

### 4.1 `AgentEvent` 协议（与 macOS 1:1 对齐）
序列化格式为单行 JSON + `\n`（NDJSON），`camelCase` 属性名，ISO-8601 UTC 时间戳：

```json
{
  "schemaVersion": 1,
  "source": "antigravity",
  "sessionId": "conv-123",
  "event": "stop",
  "status": "done",
  "title": "Antigravity 任务完成",
  "summary": "修复登录 Bug 并跑通单元测试",
  "toolName": null,
  "workspaceName": "Seekinward",
  "workspacePath": "D:\\git\\Seekinward",
  "terminationReason": "NO_TOOL_CALL",
  "fullyIdle": true,
  "targetBundleId": "antigravity",
  "timestamp": "2026-12-14T08:30:00Z"
}
```

- 枚举值与 macOS 完全一致：
  - `source`: `antigravity` | `codex` | `claude` | `custom`
  - `event`: `session_start` | `thinking` | `tool_use` | `waiting` | `stop` | `error` | `ping`
  - `status`: `idle` | `thinking` | `working` | `waiting` | `done` | `error`
- **字段兼容策略**：沿用协议字段名 `targetBundleId` 承载“目标应用标识”，在 Windows 上写入规范化进程标识（如 `antigravity`、`codex`、`claude`、`code`、`windowsterminal`、`powershell`），保证双端协议结构体字段零分叉。

### 4.2 `HookAdapter` 归一化规则
- **Antigravity**：解析 `hookEventName` / `conversationId` / `workspacePaths` / `cwd` / `lastUserInput` / `toolCall.name` / `terminationReason` / `error` / `fullyIdle`。
  - `SessionStart` -> `thinking`；`PreInvocation` / `PostInvocation` -> `thinking`；`PostToolUse` -> `working`；
  - `Stop`：`USER_CANCELED` -> `idle`；`ERROR` 或存在 `error` -> `error`；其余 -> `done`。
- **Claude Code**：解析 `hook_event_name` / `session_id` / `cwd` / `prompt` / `tool_name` / `notification_type` / `type` / `message` / `stop_hook_active`。
  - `UserPromptSubmit` -> `thinking`；`PreToolUse`/`PostToolUse` -> `working`；`Notification` -> `waiting`（含 `permission`/`elicitation` 标题为“等待审批”）；`Stop`（`stop_hook_active == true` 时返回 `null` 静默忽略）-> `done`。
- **Codex**：同时兼容 kebab-case（`thread-id`、`input-messages`、`last-assistant-message`）与 snake_case（`thread_id`、`input_messages`、`last_assistant_message`）以及位置 JSON 参数；按关键字映射 `error`/`waiting`/`working`/`thinking`/默认 `done`。
- **Custom / 畸形 JSON**：畸形 JSON fail-open 回落到对应 `eventHint` 默认事件，不抛未捕获异常。
- **Windows 路径提取**：使用跨分隔符提取逻辑（同时正确处理 `D:\git\Seekinward` 与 `/Users/dev/Seekinward` 的末级目录名作为 `workspaceName`）。

### 4.3 Windows Named Pipe IPC
- **管道名称**：默认 `seekinward-<sanitizedUserName>`（完整路径 `\\.\pipe\seekinward-<sanitizedUserName>`），支持环境变量 `SEEKINWARD_PIPE` 覆盖（便于自动化测试隔离）。
- **权限控制**：服务端使用 `NamedPipeServerStreamAcl.Create` 绑定 `PipeSecurity`，仅授予当前 Windows 登录用户 SID (`WindowsIdentity.GetCurrent().User`) `PipeAccessRights.FullControl`，禁止其他本地账户注入事件，对标 macOS `0600` Unix Socket。
- **服务端模型**：异步多实例监听循环（处理完一个连接立即补位下一个监听实例，允许短时并发连接），单连接读取上限 256KB、读超时 250ms，按 `\n` 拆分逐行反序列化并派发给主线程 `AgentStateStore`。
- **客户端（`seekinward-hook.exe`）**：
  - 支持参数：`--source <src>`、`--event <name>`、`--pipe <name>`（兼容别名 `--socket`）、`--target <appId>`（兼容别名 `--bundle`）、`--test <status>`、`--title <text>`、`--summary <text>` 以及位置 JSON 参数。
  - 若 `Console.IsInputRedirected` 且无位置 JSON，则读取 stdin（UTF-8）。
  - 通过 `NamedPipeClientStream.Connect(timeout: 100)` 写入单行 NDJSON 并 flush；任何连接/写异常一律静默吞掉。
  - 若 `--source antigravity`，严格向 stdout 写入 `{}\n`；所有路径最终均以退出码 `0` 结束。

---

## 5. 核心状态机与交互规则（`AgentStateStore`）

`AgentStateStore` 不直接依赖 WPF 控件或 Win32 API，通过接口 `IForegroundAppProvider`、`IWindowActivator`、`ISoundPlayer`、`IPreferencesStore`、`IClock` 解耦注入，确保 100% 可单元测试：

1. **会话键**：`"<source>:<sessionId>"`；新回合开始时记录 `startedAt`，完成/报错/等待时计算 `durationSeconds`（`< 60s` 显示 `Xs`，`>= 60s` 显示 `Xm Ys`）。
2. **视觉状态优先级**：`error > waiting > done (存在未读) > working > thinking > idle`。
3. **主来源判定**：优先取最新未读通知来源，其次取最近活跃会话来源，默认 `antigravity`。
4. **前台免打扰**：当收到 `done` / `error` / `waiting` 事件且 `bypassFrontmostSuppression == false` 时，查询当前前台进程标识；若与该通知解析后的目标应用匹配：
   - 仍写入 `recentHistory`（保留最近 20 条）；
   - 将该会话置为 `idle`，清除该目标应用关联的未读气泡；
   - **不弹窗、不播放提示音**。
5. **单条覆盖常驻气泡**：切出目标应用后收到提醒，直接用最新一条覆盖 `unreadNotifications`（旧被覆盖会话重置为 `idle`），播放所选提示音；若面板当前处于隐藏且开启了“隐藏时有新提醒自动现身”（或手动模拟测试事件），自动请求取消隐藏。
6. **切回自动消除**：当 `ForegroundMonitor` 上报前台进程切换为某未读通知对应的目标应用时，立即清除该目标应用的未读气泡并复位会话状态。
7. **过期清理与唤醒事件**：
   - 每 30 秒扫描一次，将超过 10 分钟无更新的 `thinking` / `working` 会话复位为 `idle`。
   - 收到 `event == ping`（由二次启动实例发送）时，不写入历史、不改会话、不响铃；若悬浮窗当前处于隐藏状态，则触发 `onAutoShowRequested` 将其现身。
8. **持久化配置**：保存至 `%APPDATA%\Seekinward\preferences.json`（原子写入临时文件再替换，避免断电写坏）：
   - `displayMode`（默认 `pet`）、`robotSize`（默认 `medium`）、`soundOption`（默认 `glass`）、`hideInFullScreen`（默认 `false`）、`hotKeyPreset`（默认 `altShiftP`）、`autoShowOnAlertWhenHidden`（默认 `false`）、`targetAppOverrides`、`savedOriginX/Y` + `hasSavedOrigin`。

---

## 6. Windows 原生视觉与系统交互设计

### 6.1 视觉复刻
- **像素小机器人 `Seekinward`（`PixelRobotControl`）**：
  - 直接按 macOS `PixelRobotView.swift` 移植 16×16 像素坐标系、色板（`outline` / `bodyLight` / `bodyMid` / `bodyShade` / `visorBg` / `visorRim` + 状态光色）、地面投影、天线脉冲、6 种表情与动作（眨眼、眼珠扫视+思考点、扫描条+交替敲键盘、问号闪烁、开心 `^ ^`+举手+彩色像素撒花、`X X`+抖动+冒烟）。
  - 采用 WPF `DrawingContext` 整数格对齐绘制（`SnapsToDevicePixels = true` + `EdgeMode.Aliased`），配合 `DispatcherTimer` 自适应帧间隔（待机且未悬停 `750ms`，其余 `160ms`）。
  - 右上角未读角标胶囊（`1`~`9+`），悬停轻微软缩放 `1.05`。
- **极简悬浮胶囊（`CapsuleView`）**：
  - 左侧嵌入 22×22 迷你 `PixelRobotControl` + 来源缩写标签胶囊（`AGY`/`CLD`/`CDX`/`AI`）+ 单行截断状态文本 + 右侧未读角标或状态圆点；深色半透明圆角背景（`#CC151924`）、动态描边与柔和阴影。
- **常驻通知气泡（`NotificationBubbleView`）**：
  - 宽 288 DIP，左侧 3px 品牌/状态竖条、状态图标 + 来源标签 + 标题 + 右上角关闭按钮、最多 2 行摘要、底部工作区名 + 耗时 + `点击切回 ↗`。
- **实时活跃副标题胶囊**：处于小机器人模式、无未读气泡但有活跃会话时，在小机器人上/下方显示迷你状态胶囊（如 `AGY · 运行终端命令`）。
- **悬停快捷隐藏按钮**：鼠标悬停在主伴侣区域时，左上角平滑浮现 20×20 深色圆钮，点击立即隐藏到托盘。

### 6.2 窗口、拖拽与多屏磁吸停靠（`FloatingCompanionWindow`）
- **无焦点透明置顶**：WPF `WindowStyle="None"`、`AllowsTransparency="True"`、`Topmost="True"`、`ShowInTaskbar="False"`，在 `SourceInitialized` 钩入 Win32 扩展样式 `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` 并拦截 `WM_MOUSEACTIVATE` 返回 `MA_NOACTIVATE`（确保点击气泡、拖机器人或弹窗绝不抢占当前编辑器焦点）。
- **锚点保持缩放**：气泡展开/收起或形态切换时，依据当前对齐方向（`bubbleBelow` / `alignLeading`）锁定伴侣本体锚点坐标，只向内侧扩展/收缩，确保小机器人原地不动。
- **拖拽与磁吸停靠**：
  - 左键按下拖动超过系统拖拽阈值才进入移动（避免误触点击/双击）；松手后延迟 `160ms` 执行磁吸计算（对应 macOS 体验）。
  - 使用所在显示器的工作区（DPI 换算为 WPF DIP）：
    - 靠近顶部中段（距顶边 < 36 DIP 且水平中心距屏幕中线 < 90 DIP）时，**磁吸到顶部居中**（对标 MacBook 刘海下方位，胶囊模式尤其贴合）；
    - 否则靠近四边（阈值 28 DIP）自动吸附到距边缘 14 DIP；
    - 同步计算 `bubbleBelow = (centerY < workAreaCenterY)`、`alignLeading = (centerX < workAreaCenterX)` 并持久化坐标。
  - **快速停靠预设**：`停靠右下角`（默认）、`贴近顶部居中`、`停靠右上角`、`停靠左下角`、`停靠左上角`。

### 6.3 全局快捷键、前台监听与目标窗口激活
- **全局快捷键（`GlobalHotKeyManager`）**：基于 Win32 `RegisterHotKey` 挂在窗口 `HwndSource` 消息钩子（`WM_HOTKEY`），无需管理员权限：
  - `Alt+Shift+P`（默认推荐，避开 Windows 系统 `Win+P` 投影热键）
  - `Ctrl+Alt+S`
  - `Ctrl+Alt+P`
  - `关闭全局快捷键`
- **前台应用监听与全屏检测（`ForegroundMonitor`）**：
  - 通过 Win32 `SetWinEventHook(EVENT_SYSTEM_FOREGROUND, ...)` 实时捕获前台窗口变化，提取前台进程名（小写无 `.exe`，例如 `antigravity`、`codex`、`claude`、`code`、`windowsterminal`、`powershell`、`pwsh`）；若顶层宿主为 `applicationframehost`（UWP/MSIX 窗口壳），则进一步检查子窗口进程以识别真实应用。
  - 同时检测全屏状态：当开启“全屏应用时自动隐藏”时，判断前台窗口是否覆盖其所在显示器的完整物理边界（排除桌面 `Progman`/`WorkerW` 与自身窗口），进入全屏则临时隐藏悬浮窗，退出全屏立即恢复（若用户手动隐藏则保持手动隐藏状态）。
- **目标应用映射与窗口激活（`WindowActivator`）**：
  - 默认目标标识：
    - `Antigravity` -> `antigravity`
    - `Codex` -> `codex`（回退候选：`code`、`windowsterminal`、`powershell`）
    - `Claude Code` -> `claude`（回退候选：`code`、`windowsterminal`、`powershell`）
    - `Custom` -> `windowsterminal`（回退候选：`code`、`powershell`）
  - 托盘“点击气泡唤起应用”子菜单内置常见 Windows 宿主选项：
    - `Antigravity` (`antigravity`)
    - `Codex` (`codex`)
    - `Claude Desktop` (`claude`)
    - `VS Code` (`code`)
    - `Windows Terminal` (`windowsterminal`)
    - `PowerShell` (`powershell`)
  - **稳健激活策略**：按首选进程名及回退列表枚举拥有可见主窗口的进程（优先匹配标题含 `workspaceName` 的窗口），若最小化先调用 `ShowWindow(hwnd, SW_RESTORE)`，再调用 `AllowSetForegroundWindow` + `AttachThreadInput` 辅助 `SetForegroundWindow` 确保从非激活窗口点击也能可靠切回前台。

### 6.4 提示音与系统托盘
- **提示音（`SoundPlayerService`）**：内置程序生成的柔和正弦/和弦短 WAV 内存缓存（`Glass`、`Pop`、`Tink`、`Hero`、`Ping`、`Submarine` 与 `Mute` 静音，无需外部音频文件依赖，播放不阻塞 UI）。
- **系统托盘（`TrayIconController`）**：
  - 动态绘制 16×16 像素小机器人托盘图标（随状态与隐藏/未读微调颜色），悬停提示文本：`AI Agent 桌面伴侣与统一通知小管家 · Seekinward`。
  - 左键单击托盘图标快捷切换显示/隐藏；右键菜单完整对齐 macOS：
    1. 禁用头部：`AI Agent 桌面伴侣与统一通知小管家`
    2. `显示/隐藏小机器人 Seekinward (Alt+Shift+P)`
    3. 当前状态行 + （有未读时）`清除当前提醒气泡`
    4. 显示形态（像素小机器人 Seekinward / 极简悬浮胶囊）
    5. 小机器人尺寸（小 56 / 中 72 / 大 88）
    6. 快速停靠位置
    7. 提示音效（点击试听）
    8. 点击气泡唤起应用（按 Antigravity / Claude Code / Codex 分别选择）
    9. 隐藏/呼出快捷键（若冲突则标注冲突提示）
    10. 隐藏时有新提醒自动现身 / 全屏应用时自动隐藏
    11. 最近通知记录（最多展示最新 10 条，点击直达对应窗口）
    12. 模拟测试通知（5 项：Antigravity 完成/思考/执行、Claude 等待审批、Codex 出错）
    13. `退出小管家`

---

## 7. 构建、Hook 安装与登录自启脚本

1. **`windows/scripts/build-app.ps1`**：
   - 执行 `dotnet publish`（Release、framework-dependent，充分利用本机 `.NET 8 Desktop Runtime`，单次构建快且产物体积小）分别发布 `Seekinward.App`（`Seekinward.exe`）与 `Seekinward.Hook`（`seekinward-hook.exe`）至 `%LOCALAPPDATA%\Seekinward\`（支持 `-InstallDir` 覆盖）。
2. **`windows/scripts/install-hooks.ps1`**：
   - 支持 `-All`、`-Antigravity`、`-Claude`、`-Codex`（默认仅 `-Antigravity`，与 macOS `install-hooks.sh` 行为一致）。
   - 修改前自动备份 `*.bak-yyyyMMdd-HHmmss`，幂等写入/更新：
     - `%USERPROFILE%\.gemini\config\hooks.json`（`seekinward` 组：`SessionStart` / `PreInvocation` / `PostToolUse` / `Stop`，不含 `PreToolUse`）
     - `%USERPROFILE%\.claude\settings.json`（`UserPromptSubmit` / `PostToolUse` / `Notification` / `Stop`）
     - `%USERPROFILE%\.codex\hooks.json`（`Stop`，并提示确认 `~/.codex/config.toml` 中 `[features] codex_hooks = true`）
   - 命令使用完整双引号路径 `"%LOCALAPPDATA%\Seekinward\seekinward-hook.exe" --source ...`（UTF-8 无 BOM 写回 JSON）。
3. **`windows/scripts/install-startup.ps1`**：
   - 默认向 `HKCU:\Software\Microsoft\Windows\CurrentVersion\Run` 写入键 `Seekinward` 指向 `"%LOCALAPPDATA%\Seekinward\Seekinward.exe"`（免管理员权限）。
   - 支持 `-Uninstall` 干净移除。

---

## 8. 错误处理与边界保护

| 异常场景 | 处理策略 |
|---|---|
| 主程序未启动或 Named Pipe 繁忙 | `seekinward-hook.exe` 100ms 超时静默失败，Antigravity 仍输出 `{}`，始终退出码 `0` |
| 重复启动 `Seekinward.exe` | 命名 `Mutex("Local\\Seekinward.DesktopCompanion.SingleInstance")` 检测已有实例，向现有 Pipe 发送 `ping` 触发取消隐藏后平滑退出新进程 |
| 全局快捷键被其他软件占用 | `RegisterHotKey` 返回 `false` 时不崩溃，记录冲突状态并在托盘菜单热键项旁标注`（已被占用）` |
| 外接显示器拔出或分辨率变化 | 启动恢复位置时检查目标矩形是否与任一当前显示器工作区相交；若越界自动回落主屏右下角 |
| `preferences.json` 损坏或字段缺失 | 捕获 JSON 异常，安全回退默认值并继续启动 |
| Pipe 收到超大或畸形载荷 | 单连接读取硬上限 256KB，逐行反序列化失败跳过该行，不影响服务端后续连接 |

---

## 9. 测试与验证计划

### 9.1 自动化单元测试（`dotnet test windows/Seekinward.sln`）
- **`HookAdapterTests`**：覆盖与 macOS `SeekinwardTests` 完全对等的全部用例（Antigravity `Stop` 完成/取消/报错、`PostToolUse` 友好工具名、Windows 路径提取、Claude `Notification` 审批、`Stop` 重入忽略、Codex 传统 kebab-case 与 snake_case、Custom 与畸形 JSON fail-open）。
- **`PipeTransportTests`**：
  - 管道不存在时 100ms 内快速失败；
  - 真实 Windows Named Pipe 端到端收发（含多行 NDJSON 与 UTF-8 中文摘要）；
  - 校验协议序列化 JSON 字段名与 Swift 端一致。
- **`AgentStateStoreTests`**：
  - 视觉状态优先级（`error > waiting > done > working > thinking > idle`）；
  - 前台免打扰（命中前台时不弹窗不响铃但写入历史）；
  - 单条覆盖逻辑（新提醒覆盖旧提醒并复位旧会话）；
  - 切回目标应用自动消除未读气泡；
  - 隐藏状态 + `autoShowOnAlertWhenHidden` 自动现身触发；
  - 10 分钟活跃会话超时过期。

### 9.2 本机端到端实测与 GitHub 交付
1. 运行 `dotnet test windows/Seekinward.sln` 确认所有单测通过。
2. 运行 `windows/scripts/build-app.ps1` 构建发布到 `%LOCALAPPDATA%\Seekinward\`。
3. 启动 `Seekinward.exe`，通过 `seekinward-hook.exe --source antigravity --test ...` 实测各状态、管道连通性、Antigravity stdout 严格输出 `{}` 且 exit 0。
4. 校验 `windows/scripts/install-hooks.ps1`（先测试/按需配置本机三端 Hooks）。
5. 复核 `git diff` 确认 macOS 侧无逻辑破坏、无临时产物污染仓库，提交并推送到 `Gooddaybro/Seekinward`，并用 `gh repo edit` 同步更新 GitHub 仓库简介为跨平台「AI Agent 桌面伴侣与统一通知小管家（Seekinward）」。
