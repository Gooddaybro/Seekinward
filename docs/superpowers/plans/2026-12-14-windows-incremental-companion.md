# AI Agent 桌面伴侣与统一通知小管家（Windows 增量支持与命名升级）Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在不破坏 `Gooddaybro/Seekinward` 原有 macOS 原生 Swift 应用的前提下，增量构建 1:1 体验对齐的 Windows 10/11 原生 `.NET 8 WPF` 桌面伴侣与统一通知小管家（像素小机器人名 **Seekinward**），同步双端展示层命名与文档，并通过自动化测试与本机端到端验证后推送至 GitHub。

**Architecture:** 保留根目录 macOS Swift 结构不动，在 `windows/` 下镜像构建 4 个 `.NET 8` 项目：`Seekinward.SharedProtocol`（跨平台同 schema 事件模型、四端 Hook 适配、Named Pipe 客户端）、`Seekinward.Hook`（`seekinward-hook.exe` 极速 fail-open Hook 桥，Antigravity 严格输出 `{}`）、`Seekinward.App`（WPF 无焦点透明置顶窗 + 16×16 像素小机器人 Seekinward + 悬浮胶囊 + 单条覆盖常驻气泡 + Win32 前台监听/全屏隐藏/全局热键/系统托盘 + 当前用户 SID 限定 ACL 的 Named Pipe 服务端）、`Seekinward.Tests`（xUnit 单元测试）。状态机 `AgentStateStore` 通过接口与 Win32/WPF 解耦，确保核心逻辑 100% 单元测试覆盖。

**Tech Stack:** .NET 8 SDK (`net8.0-windows`), WPF, Windows Forms (`NotifyIcon` / `Screen`), Win32 P/Invoke (`user32.dll`, `kernel32.dll`), `System.IO.Pipes` + `PipeSecurity`, `System.Text.Json`, xUnit, PowerShell 5.1 脚本, Swift 6（仅 macOS 展示文案微调）。

---

## File Structure Map

### 新增文件（`windows/`）
- `windows/Seekinward.sln` — 解决方案文件，包含 4 个项目
- `windows/src/Seekinward.SharedProtocol/Seekinward.SharedProtocol.csproj` — 共享协议与传输类库
- `windows/src/Seekinward.SharedProtocol/AgentEvent.cs` — `AgentSource`, `AgentEventKind`, `AgentVisualState`, `AgentEvent`, `AgentEventJson`
- `windows/src/Seekinward.SharedProtocol/SeekinwardPaths.cs` — Named Pipe 名称、配置目录路径、`SEEKINWARD_PIPE` 覆盖
- `windows/src/Seekinward.SharedProtocol/HookAdapter.cs` — Antigravity / Claude Code / Codex / Custom 原始载荷归一化
- `windows/src/Seekinward.SharedProtocol/PipeClient.cs` — 100ms 超时 NDJSON Named Pipe 客户端
- `windows/src/Seekinward.Hook/Seekinward.Hook.csproj` — `seekinward-hook.exe` CLI 项目
- `windows/src/Seekinward.Hook/HookCliRunner.cs` — 可单元测试的 CLI 参数解析与执行编排
- `windows/src/Seekinward.Hook/Program.cs` — 入口，调用 `HookCliRunner` 并 fail-open 返回 0
- `windows/src/Seekinward.App/Seekinward.App.csproj` — WPF + WinForms (`UseWPF`, `UseWindowsForms`) 应用项目，产物 `Seekinward.exe`
- `windows/src/Seekinward.App/Models/PreferencesModels.cs` — `DisplayMode`, `RobotSizePreset`, `SoundOption`, `HotKeyPreset`, `DockPreset`, `TargetAppOption`, `PreferencesData`
- `windows/src/Seekinward.App/State/Contracts.cs` — `IForegroundAppProvider`, `IWindowActivator`, `ISoundPlayer`, `IPreferencesStore`, `IClock`
- `windows/src/Seekinward.App/State/PreferencesRepository.cs` — `%APPDATA%\Seekinward\preferences.json` 原子写入与损坏容错
- `windows/src/Seekinward.App/State/AgentStateStore.cs` — 多会话状态机、前台免打扰、单条覆盖、切回自动消除、ping 唤醒、10 分钟过期
- `windows/src/Seekinward.App/IPC/PipeServer.cs` — 当前用户 SID ACL 保护的异步 Named Pipe 服务端（单连接 256KB 防护）
- `windows/src/Seekinward.App/Platform/NativeMethods.cs` — Win32 P/Invoke 集中声明
- `windows/src/Seekinward.App/Platform/ForegroundMonitor.cs` — `SetWinEventHook` 实时前台进程监控（含 `ApplicationFrameHost` 解包）与全屏检测
- `windows/src/Seekinward.App/Platform/GlobalHotKeyManager.cs` — `RegisterHotKey` 注册与冲突记录
- `windows/src/Seekinward.App/Platform/WindowActivator.cs` — 按进程候选与工作区标题优先恢复并激活目标窗口
- `windows/src/Seekinward.App/Platform/SoundPlayerService.cs` — 内存合成 6 套柔和短提示音 WAV + 静音
- `windows/src/Seekinward.App/Views/PixelRobotControl.cs` — 1:1 移植 macOS 16×16 像素小机器人 Seekinward 帧动画与未读角标
- `windows/src/Seekinward.App/Views/CapsuleView.xaml` & `.xaml.cs` — 极简悬浮胶囊（含 22px 迷你 Seekinward）
- `windows/src/Seekinward.App/Views/NotificationBubbleView.xaml` & `.xaml.cs` — 288 DIP 单条覆盖常驻气泡卡片
- `windows/src/Seekinward.App/Views/FloatingCompanionWindow.xaml` & `.xaml.cs` — 无焦点透明置顶窗、锚点缩放、拖拽与多屏 DPI 磁吸停靠（含顶部居中）、右键菜单、悬停隐藏按钮
- `windows/src/Seekinward.App/Views/TrayIconController.cs` — 动态 16×16 像素托盘图标与完整右键菜单
- `windows/src/Seekinward.App/App.xaml` & `.xaml.cs` — 单实例 Mutex、二次启动 ping 唤醒、全局依赖组装与优雅退出
- `windows/tests/Seekinward.Tests/Seekinward.Tests.csproj` — xUnit 单元测试项目
- `windows/tests/Seekinward.Tests/ProtocolAndPathsTests.cs` — 协议 JSON 与路径测试
- `windows/tests/Seekinward.Tests/HookAdapterTests.cs` — 四端 Hook 适配测试
- `windows/tests/Seekinward.Tests/PipeTransportTests.cs` — Named Pipe 客户端/服务端端到端测试
- `windows/tests/Seekinward.Tests/HookCliRunnerTests.cs` — `seekinward-hook` 参数与 `{}` 契约测试
- `windows/tests/Seekinward.Tests/AgentStateStoreTests.cs` — 状态机与偏好容错测试
- `windows/scripts/build-app.ps1` — 发布 `Seekinward.exe` 与 `seekinward-hook.exe` 至 `%LOCALAPPDATA%\Seekinward\`
- `windows/scripts/install-hooks.ps1` — 自动备份并幂等配置 Antigravity / Claude Code / Codex Hooks
- `windows/scripts/install-startup.ps1` — 注册/卸载 `HKCU\...\Run` 登录自启

### 修改文件（最小兼容改动）
- `.gitignore` — 忽略 `.NET` 构建产物
- `README.md` — 更新为项目正式名称「AI Agent 桌面伴侣与统一通知小管家」、说明小机器人「Seekinward」，补充双端指南
- `Sources/SeekinwardApp/AppDelegate.swift` — 菜单栏展示文案同步（不改 bundle ID / socket / defaults key）
- `Sources/SeekinwardApp/Views/CompanionRootView.swift` — 隐藏菜单文案体现小机器人名 Seekinward
- `Sources/SeekinwardApp/State/AgentStateStore.swift` — 模拟测试文案体现项目定位与小机器人名 Seekinward

---

## Task 1: Solution Scaffolding, `.gitignore`, and Core Protocol (`AgentEvent` & `SeekinwardPaths`)

**Files:**
- Modify: `.gitignore`
- Create: `windows/Seekinward.sln`
- Create: `windows/src/Seekinward.SharedProtocol/Seekinward.SharedProtocol.csproj`
- Create: `windows/src/Seekinward.SharedProtocol/AgentEvent.cs`
- Create: `windows/src/Seekinward.SharedProtocol/SeekinwardPaths.cs`
- Create: `windows/tests/Seekinward.Tests/Seekinward.Tests.csproj`
- Create: `windows/tests/Seekinward.Tests/ProtocolAndPathsTests.cs`

- [ ] **Step 1: Update `.gitignore` to ignore `.NET` build artifacts**

Append to `.gitignore`:
```gitignore
# .NET / Windows build outputs
windows/**/bin/
windows/**/obj/
.vs/
*.user
```

- [ ] **Step 2: Create project files (`Seekinward.SharedProtocol.csproj`, `Seekinward.Tests.csproj`) and `windows/Seekinward.sln`**

`windows/src/Seekinward.SharedProtocol/Seekinward.SharedProtocol.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
</Project>
```

`windows/tests/Seekinward.Tests/Seekinward.Tests.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <UseWindowsForms>true</UseWindowsForms>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <IsPackable>false</IsPackable>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2">
      <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
      <PrivateAssets>all</PrivateAssets>
    </PackageReference>
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\src\Seekinward.SharedProtocol\Seekinward.SharedProtocol.csproj" />
  </ItemGroup>
</Project>
```

Run in `D:\git\Seekinward`:
```powershell
dotnet new sln -n Seekinward -o windows
dotnet sln windows/Seekinward.sln add windows/src/Seekinward.SharedProtocol/Seekinward.SharedProtocol.csproj
dotnet sln windows/Seekinward.sln add windows/tests/Seekinward.Tests/Seekinward.Tests.csproj
```

- [ ] **Step 3: Write failing tests in `windows/tests/Seekinward.Tests/ProtocolAndPathsTests.cs`**

```csharp
using System.Text.Json;
using Seekinward.SharedProtocol;
using Xunit;

namespace Seekinward.Tests;

public sealed class ProtocolAndPathsTests
{
    [Fact]
    public void AgentEvent_SerializesWithSwiftCompatibleCamelCaseAndEnumStrings()
    {
        var ts = new DateTimeOffset(2026, 12, 14, 8, 30, 0, TimeSpan.Zero);
        var ev = new AgentEvent
        {
            SchemaVersion = 1,
            Source = AgentSource.Antigravity,
            SessionId = "conv-123",
            Event = AgentEventKind.ToolUse,
            Status = AgentVisualState.Working,
            Title = "Antigravity 干活中",
            Summary = "执行：运行终端命令",
            ToolName = "run_command",
            WorkspaceName = "Seekinward",
            WorkspacePath = @"D:\git\Seekinward",
            TerminationReason = null,
            FullyIdle = false,
            TargetBundleId = "antigravity",
            Timestamp = ts
        };

        var json = AgentEventJson.Serialize(ev);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("antigravity", root.GetProperty("source").GetString());
        Assert.Equal("tool_use", root.GetProperty("event").GetString());
        Assert.Equal("working", root.GetProperty("status").GetString());
        Assert.Equal("antigravity", root.GetProperty("targetBundleId").GetString());
        Assert.Equal("2026-12-14T08:30:00Z", root.GetProperty("timestamp").GetString());

        var roundTrip = AgentEventJson.Deserialize(json);
        Assert.NotNull(roundTrip);
        Assert.Equal(ev, roundTrip);
    }

    [Fact]
    public void AgentSourceExtensions_ReturnExpectedDisplayAndDefaults()
    {
        Assert.Equal("Antigravity", AgentSource.Antigravity.DisplayName());
        Assert.Equal("AGY", AgentSource.Antigravity.ShortTag());
        Assert.Equal("antigravity", AgentSource.Antigravity.DefaultTargetAppId());

        Assert.Equal("Claude Code", AgentSource.Claude.DisplayName());
        Assert.Equal("CLD", AgentSource.Claude.ShortTag());
        Assert.Equal("claude", AgentSource.Claude.DefaultTargetAppId());

        Assert.Equal("Codex", AgentSource.Codex.DisplayName());
        Assert.Equal("CDX", AgentSource.Codex.ShortTag());
        Assert.Equal("codex", AgentSource.Codex.DefaultTargetAppId());

        Assert.Equal("Agent", AgentSource.Custom.DisplayName());
        Assert.Equal("AI", AgentSource.Custom.ShortTag());
        Assert.Equal("windowsterminal", AgentSource.Custom.DefaultTargetAppId());
    }

    [Fact]
    public void SeekinwardPaths_SanitizesPipeNameAndHonorsOverride()
    {
        var pipe = SeekinwardPaths.BuildPipeNameForUser("My User/Name@PC");
        Assert.Equal("seekinward-my_user_name_pc", pipe);

        var overridden = SeekinwardPaths.ResolvePipeName("custom-pipe-123");
        Assert.Equal("custom-pipe-123", overridden);
    }
}
```

- [ ] **Step 4: Run test to verify it fails**

Run: `dotnet test windows/Seekinward.sln`
Expected: FAIL with missing types `AgentEvent`, `AgentSource`, `SeekinwardPaths`.

- [ ] **Step 5: Implement `AgentEvent.cs` and `SeekinwardPaths.cs`**

`windows/src/Seekinward.SharedProtocol/AgentEvent.cs`:
```csharp
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Seekinward.SharedProtocol;

public enum AgentSource
{
    Antigravity,
    Codex,
    Claude,
    Custom
}

public enum AgentEventKind
{
    SessionStart,
    Thinking,
    ToolUse,
    Waiting,
    Stop,
    Error,
    Ping
}

public enum AgentVisualState
{
    Idle,
    Thinking,
    Working,
    Waiting,
    Done,
    Error
}

public static class AgentSourceExtensions
{
    public static string ToProtocolValue(this AgentSource source) => source switch
    {
        AgentSource.Antigravity => "antigravity",
        AgentSource.Codex => "codex",
        AgentSource.Claude => "claude",
        _ => "custom"
    };

    public static bool TryParseSource(string? raw, out AgentSource source)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "antigravity":
                source = AgentSource.Antigravity;
                return true;
            case "codex":
                source = AgentSource.Codex;
                return true;
            case "claude":
                source = AgentSource.Claude;
                return true;
            case "custom":
                source = AgentSource.Custom;
                return true;
            default:
                source = AgentSource.Custom;
                return false;
        }
    }

    public static string DisplayName(this AgentSource source) => source switch
    {
        AgentSource.Antigravity => "Antigravity",
        AgentSource.Codex => "Codex",
        AgentSource.Claude => "Claude Code",
        _ => "Agent"
    };

    public static string ShortTag(this AgentSource source) => source switch
    {
        AgentSource.Antigravity => "AGY",
        AgentSource.Codex => "CDX",
        AgentSource.Claude => "CLD",
        _ => "AI"
    };

    public static string DefaultTargetAppId(this AgentSource source) => source switch
    {
        AgentSource.Antigravity => "antigravity",
        AgentSource.Codex => "codex",
        AgentSource.Claude => "claude",
        _ => "windowsterminal"
    };
}

public static class AgentEnumParsers
{
    public static string ToProtocolValue(this AgentEventKind kind) => kind switch
    {
        AgentEventKind.SessionStart => "session_start",
        AgentEventKind.Thinking => "thinking",
        AgentEventKind.ToolUse => "tool_use",
        AgentEventKind.Waiting => "waiting",
        AgentEventKind.Stop => "stop",
        AgentEventKind.Error => "error",
        AgentEventKind.Ping => "ping",
        _ => "stop"
    };

    public static bool TryParseEventKind(string? raw, out AgentEventKind kind)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "session_start": kind = AgentEventKind.SessionStart; return true;
            case "thinking": kind = AgentEventKind.Thinking; return true;
            case "tool_use": kind = AgentEventKind.ToolUse; return true;
            case "waiting": kind = AgentEventKind.Waiting; return true;
            case "stop": kind = AgentEventKind.Stop; return true;
            case "error": kind = AgentEventKind.Error; return true;
            case "ping": kind = AgentEventKind.Ping; return true;
            default: kind = AgentEventKind.Stop; return false;
        }
    }

    public static string ToProtocolValue(this AgentVisualState state) => state switch
    {
        AgentVisualState.Idle => "idle",
        AgentVisualState.Thinking => "thinking",
        AgentVisualState.Working => "working",
        AgentVisualState.Waiting => "waiting",
        AgentVisualState.Done => "done",
        AgentVisualState.Error => "error",
        _ => "idle"
    };

    public static bool TryParseVisualState(string? raw, out AgentVisualState state)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "idle": state = AgentVisualState.Idle; return true;
            case "thinking": state = AgentVisualState.Thinking; return true;
            case "working": state = AgentVisualState.Working; return true;
            case "waiting": state = AgentVisualState.Waiting; return true;
            case "done": state = AgentVisualState.Done; return true;
            case "error": state = AgentVisualState.Error; return true;
            default: state = AgentVisualState.Done; return false;
        }
    }
}

internal sealed class AgentSourceJsonConverter : JsonConverter<AgentSource>
{
    public override AgentSource Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var raw = reader.GetString();
        return AgentSourceExtensions.TryParseSource(raw, out var value) ? value : AgentSource.Custom;
    }

    public override void Write(Utf8JsonWriter writer, AgentSource value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToProtocolValue());
}

internal sealed class AgentEventKindJsonConverter : JsonConverter<AgentEventKind>
{
    public override AgentEventKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var raw = reader.GetString();
        return AgentEnumParsers.TryParseEventKind(raw, out var value) ? value : AgentEventKind.Stop;
    }

    public override void Write(Utf8JsonWriter writer, AgentEventKind value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToProtocolValue());
}

internal sealed class AgentVisualStateJsonConverter : JsonConverter<AgentVisualState>
{
    public override AgentVisualState Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var raw = reader.GetString();
        return AgentEnumParsers.TryParseVisualState(raw, out var value) ? value : AgentVisualState.Done;
    }

    public override void Write(Utf8JsonWriter writer, AgentVisualState value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToProtocolValue());
}

internal sealed class Iso8601UtcDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var dto))
        {
            return dto.ToUniversalTime();
        }
        return DateTimeOffset.UtcNow;
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"));
}

public sealed record AgentEvent
{
    public int SchemaVersion { get; init; } = 1;
    public AgentSource Source { get; init; }
    public string SessionId { get; init; } = string.Empty;
    public AgentEventKind Event { get; init; }
    public AgentVisualState Status { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string? ToolName { get; init; }
    public string? WorkspaceName { get; init; }
    public string? WorkspacePath { get; init; }
    public string? TerminationReason { get; init; }
    public bool? FullyIdle { get; init; }
    public string? TargetBundleId { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}

public static class AgentEventJson
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var opts = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
        opts.Converters.Add(new AgentSourceJsonConverter());
        opts.Converters.Add(new AgentEventKindJsonConverter());
        opts.Converters.Add(new AgentVisualStateJsonConverter());
        opts.Converters.Add(new Iso8601UtcDateTimeOffsetConverter());
        return opts;
    }

    public static string Serialize(AgentEvent ev) => JsonSerializer.Serialize(ev, Options);

    public static AgentEvent? Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize<AgentEvent>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
```

`windows/src/Seekinward.SharedProtocol/SeekinwardPaths.cs`:
```csharp
using System.Text;

namespace Seekinward.SharedProtocol;

public static class SeekinwardPaths
{
    public const string PipeEnvVar = "SEEKINWARD_PIPE";

    public static string AppDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Seekinward");

    public static string LocalInstallDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Seekinward");

    public static string PreferencesFilePath =>
        Path.Combine(AppDataDirectory, "preferences.json");

    public static string DefaultPipeName =>
        ResolvePipeName(Environment.GetEnvironmentVariable(PipeEnvVar));

    public static string ResolvePipeName(string? overrideName)
    {
        if (!string.IsNullOrWhiteSpace(overrideName))
        {
            var trimmed = overrideName.Trim();
            const string prefix = @"\\.\pipe\";
            return trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? trimmed[prefix.Length..]
                : trimmed;
        }

        return BuildPipeNameForUser(Environment.UserName);
    }

    public static string BuildPipeNameForUser(string? userName)
    {
        var raw = string.IsNullOrWhiteSpace(userName) ? "default" : userName.Trim().ToLowerInvariant();
        var sb = new StringBuilder("seekinward-");
        foreach (var ch in raw)
        {
            sb.Append(char.IsLetterOrDigit(ch) || ch == '-' ? ch : '_');
        }
        return sb.ToString();
    }

    public static void EnsureAppDataDirectory()
    {
        Directory.CreateDirectory(AppDataDirectory);
    }
}
```

- [ ] **Step 6: Run tests and verify pass**

Run: `dotnet test windows/Seekinward.sln`
Expected: PASS (3 passed, 0 failed).

- [ ] **Step 7: Commit**

```powershell
git add .gitignore windows/Seekinward.sln windows/src/Seekinward.SharedProtocol windows/tests/Seekinward.Tests
git commit -m "feat(windows): 初始化 .NET 8 解决方案与 SharedProtocol 核心事件模型"
```

---

## Task 2: `HookAdapter` (Antigravity, Claude Code, Codex, Custom)

**Files:**
- Create: `windows/src/Seekinward.SharedProtocol/HookAdapter.cs`
- Create: `windows/tests/Seekinward.Tests/HookAdapterTests.cs`

- [ ] **Step 1: Write failing tests in `windows/tests/Seekinward.Tests/HookAdapterTests.cs`**

```csharp
using System.Text;
using Seekinward.SharedProtocol;
using Xunit;

namespace Seekinward.Tests;

public sealed class HookAdapterTests
{
    [Fact]
    public void Antigravity_StopNormal_MapsToDoneWithWindowsWorkspaceName()
    {
        const string json = """
        {
          "conversationId": "conv-123",
          "workspacePaths": ["D:\\git\\Seekinward"],
          "lastUserInput": "Fix the login bug and run tests",
          "hookEventName": "Stop",
          "terminationReason": "NO_TOOL_CALL",
          "fullyIdle": true
        }
        """;

        var ev = HookAdapter.Parse(AgentSource.Antigravity, payloadBytes: Encoding.UTF8.GetBytes(json));

        Assert.NotNull(ev);
        Assert.Equal(AgentSource.Antigravity, ev.Source);
        Assert.Equal("conv-123", ev.SessionId);
        Assert.Equal(AgentVisualState.Done, ev.Status);
        Assert.Equal("Seekinward", ev.WorkspaceName);
        Assert.Equal("Fix the login bug and run tests", ev.Summary);
        Assert.Equal("antigravity", ev.TargetBundleId);
    }

    [Fact]
    public void Antigravity_StopUserCanceled_MapsToIdle()
    {
        const string json = """{"conversationId":"conv-456","hookEventName":"Stop","terminationReason":"USER_CANCELED"}""";
        var ev = HookAdapter.Parse(AgentSource.Antigravity, payloadBytes: Encoding.UTF8.GetBytes(json));

        Assert.NotNull(ev);
        Assert.Equal(AgentVisualState.Idle, ev.Status);
    }

    [Fact]
    public void Antigravity_StopError_MapsToError()
    {
        const string json = """{"conversationId":"conv-789","hookEventName":"Stop","terminationReason":"ERROR","error":"rate limit exceeded"}""";
        var ev = HookAdapter.Parse(AgentSource.Antigravity, payloadBytes: Encoding.UTF8.GetBytes(json));

        Assert.NotNull(ev);
        Assert.Equal(AgentVisualState.Error, ev.Status);
        Assert.Equal("rate limit exceeded", ev.Summary);
    }

    [Fact]
    public void Antigravity_PostToolUse_ExtractsFriendlyToolName()
    {
        const string json = """{"conversationId":"conv-tool","hookEventName":"PostToolUse","toolCall":{"id":"t1","name":"run_command"}}""";
        var ev = HookAdapter.Parse(AgentSource.Antigravity, payloadBytes: Encoding.UTF8.GetBytes(json));

        Assert.NotNull(ev);
        Assert.Equal(AgentVisualState.Working, ev.Status);
        Assert.Equal("run_command", ev.ToolName);
        Assert.Contains("运行终端命令", ev.Summary);
    }

    [Fact]
    public void Claude_NotificationPermissionPrompt_MapsToWaiting()
    {
        const string json = """{"session_id":"claude-s1","cwd":"C:\\Users\\dev\\App","type":"permission_prompt","message":"Claude needs permission to run Bash"}""";
        var ev = HookAdapter.Parse(AgentSource.Claude, eventHint: "Notification", payloadBytes: Encoding.UTF8.GetBytes(json));

        Assert.NotNull(ev);
        Assert.Equal(AgentSource.Claude, ev.Source);
        Assert.Equal(AgentVisualState.Waiting, ev.Status);
        Assert.Equal("Claude Code 等待审批", ev.Title);
        Assert.Equal("App", ev.WorkspaceName);
    }

    [Fact]
    public void Claude_StopHookActive_ReturnsNull()
    {
        const string json = """{"session_id":"claude-s2","stop_hook_active":true}""";
        var ev = HookAdapter.Parse(AgentSource.Claude, eventHint: "Stop", payloadBytes: Encoding.UTF8.GetBytes(json));

        Assert.Null(ev);
    }

    [Fact]
    public void Codex_LegacyKebabCaseAndSnakeCase_BothParseCleanly()
    {
        const string kebab = """{"type":"agent-turn-complete","thread-id":"th-99","cwd":"/Users/dev/CodexProj","input-messages":["Refactor parser module"],"last-assistant-message":"Done."}""";
        var ev1 = HookAdapter.Parse(AgentSource.Codex, payloadBytes: Encoding.UTF8.GetBytes(kebab));

        Assert.NotNull(ev1);
        Assert.Equal(AgentSource.Codex, ev1.Source);
        Assert.Equal("th-99", ev1.SessionId);
        Assert.Equal(AgentVisualState.Done, ev1.Status);
        Assert.Equal("CodexProj", ev1.WorkspaceName);
        Assert.Equal("Refactor parser module", ev1.Summary);

        const string snake = """{"hook_event_name":"approval_needed","thread_id":"th-100","cwd":"D:\\proj\\Alpha","input_messages":["Run migrations"]}""";
        var ev2 = HookAdapter.Parse(AgentSource.Codex, payloadBytes: Encoding.UTF8.GetBytes(snake));

        Assert.NotNull(ev2);
        Assert.Equal(AgentVisualState.Waiting, ev2.Status);
        Assert.Equal("Alpha", ev2.WorkspaceName);
    }

    [Fact]
    public void MalformedJson_FailsOpenToDefaultDone()
    {
        var ev = HookAdapter.Parse(AgentSource.Antigravity, eventHint: "Stop", payloadBytes: Encoding.UTF8.GetBytes("not-json"));

        Assert.NotNull(ev);
        Assert.Equal(AgentVisualState.Done, ev.Status);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test windows/Seekinward.sln --filter HookAdapterTests`
Expected: FAIL because `HookAdapter` does not exist yet.

- [ ] **Step 3: Implement `windows/src/Seekinward.SharedProtocol/HookAdapter.cs`**

```csharp
using System.Text.Json;

namespace Seekinward.SharedProtocol;

public static class HookAdapter
{
    public static AgentEvent? Parse(
        AgentSource source,
        string? eventHint = null,
        byte[]? payloadBytes = null,
        string? targetOverride = null,
        DateTimeOffset? now = null)
    {
        var timestamp = (now ?? DateTimeOffset.UtcNow).ToUniversalTime();
        JsonDocument? doc = null;
        if (payloadBytes is { Length: > 0 })
        {
            try
            {
                doc = JsonDocument.Parse(payloadBytes);
            }
            catch (JsonException)
            {
                doc = null;
            }
        }

        using (doc)
        {
            var root = doc is not null && doc.RootElement.ValueKind == JsonValueKind.Object
                ? doc.RootElement
                : (JsonElement?)null;

            return source switch
            {
                AgentSource.Antigravity => ParseAntigravity(root, eventHint, targetOverride, timestamp),
                AgentSource.Claude => ParseClaude(root, eventHint, targetOverride, timestamp),
                AgentSource.Codex => ParseCodex(root, eventHint, targetOverride, timestamp),
                _ => ParseCustom(root, eventHint, targetOverride, timestamp)
            };
        }
    }

    private static AgentEvent ParseAntigravity(
        JsonElement? json,
        string? eventHint,
        string? targetOverride,
        DateTimeOffset now)
    {
        var rawEvent = GetString(json, "hookEventName") ?? NonEmpty(eventHint) ?? "Stop";
        var sessionId = GetString(json, "conversationId") ?? "antigravity-default";
        var workspacePath = ExtractWorkspacePath(GetString(json, "cwd"), GetStringArray(json, "workspacePaths"));
        var workspaceName = ExtractWorkspaceName(workspacePath);
        var lastUserInput = SummarizeText(GetString(json, "lastUserInput"));
        var targetId = NormalizeTargetOverride(targetOverride) ?? AgentSource.Antigravity.DefaultTargetAppId();

        switch (rawEvent)
        {
            case "SessionStart":
                return new AgentEvent
                {
                    Source = AgentSource.Antigravity,
                    SessionId = sessionId,
                    Event = AgentEventKind.SessionStart,
                    Status = AgentVisualState.Thinking,
                    Title = "Antigravity 已启动",
                    Summary = workspaceName is not null ? $"工作区：{workspaceName}" : "新会话开始",
                    WorkspaceName = workspaceName,
                    WorkspacePath = workspacePath,
                    TargetBundleId = targetId,
                    Timestamp = now
                };

            case "PreInvocation":
                return new AgentEvent
                {
                    Source = AgentSource.Antigravity,
                    SessionId = sessionId,
                    Event = AgentEventKind.Thinking,
                    Status = AgentVisualState.Thinking,
                    Title = "Antigravity 思考中",
                    Summary = lastUserInput ?? (workspaceName is not null ? $"正在处理 {workspaceName}" : "正在分析任务..."),
                    WorkspaceName = workspaceName,
                    WorkspacePath = workspacePath,
                    TargetBundleId = targetId,
                    Timestamp = now
                };

            case "PostToolUse":
            case "PreToolUse":
            {
                var toolName = GetNestedString(json, "toolCall", "name") ?? "tool";
                var toolError = GetString(json, "error");
                var summary = toolError is not null
                    ? $"{FriendlyToolName(toolName)} 失败：{SummarizeText(toolError, 60) ?? toolError}"
                    : $"执行：{FriendlyToolName(toolName)}";
                return new AgentEvent
                {
                    Source = AgentSource.Antigravity,
                    SessionId = sessionId,
                    Event = AgentEventKind.ToolUse,
                    Status = AgentVisualState.Working,
                    Title = "Antigravity 干活中",
                    Summary = summary,
                    ToolName = toolName,
                    WorkspaceName = workspaceName,
                    WorkspacePath = workspacePath,
                    TargetBundleId = targetId,
                    Timestamp = now
                };
            }

            case "PostInvocation":
                return new AgentEvent
                {
                    Source = AgentSource.Antigravity,
                    SessionId = sessionId,
                    Event = AgentEventKind.Thinking,
                    Status = AgentVisualState.Thinking,
                    Title = "Antigravity 整理结果",
                    Summary = lastUserInput ?? "正在继续处理...",
                    WorkspaceName = workspaceName,
                    WorkspacePath = workspacePath,
                    TargetBundleId = targetId,
                    Timestamp = now
                };

            case "Stop":
            {
                var reason = GetString(json, "terminationReason") ?? "NO_TOOL_CALL";
                var errorText = GetString(json, "error");
                var fullyIdle = GetBool(json, "fullyIdle");

                if (string.Equals(reason, "USER_CANCELED", StringComparison.Ordinal))
                {
                    return new AgentEvent
                    {
                        Source = AgentSource.Antigravity,
                        SessionId = sessionId,
                        Event = AgentEventKind.Stop,
                        Status = AgentVisualState.Idle,
                        Title = "Antigravity 已取消",
                        Summary = lastUserInput ?? "已手动停止当前任务",
                        WorkspaceName = workspaceName,
                        WorkspacePath = workspacePath,
                        TerminationReason = reason,
                        FullyIdle = fullyIdle,
                        TargetBundleId = targetId,
                        Timestamp = now
                    };
                }

                if (string.Equals(reason, "ERROR", StringComparison.Ordinal) || errorText is not null)
                {
                    return new AgentEvent
                    {
                        Source = AgentSource.Antigravity,
                        SessionId = sessionId,
                        Event = AgentEventKind.Error,
                        Status = AgentVisualState.Error,
                        Title = "Antigravity 任务出错",
                        Summary = SummarizeText(errorText) ?? lastUserInput ?? $"执行异常终止（{reason}）",
                        WorkspaceName = workspaceName,
                        WorkspacePath = workspacePath,
                        TerminationReason = reason,
                        FullyIdle = fullyIdle,
                        TargetBundleId = targetId,
                        Timestamp = now
                    };
                }

                return new AgentEvent
                {
                    Source = AgentSource.Antigravity,
                    SessionId = sessionId,
                    Event = AgentEventKind.Stop,
                    Status = AgentVisualState.Done,
                    Title = "Antigravity 任务完成",
                    Summary = lastUserInput ?? (workspaceName is not null ? $"{workspaceName} 任务已完成" : "本轮任务已完成"),
                    WorkspaceName = workspaceName,
                    WorkspacePath = workspacePath,
                    TerminationReason = reason,
                    FullyIdle = fullyIdle,
                    TargetBundleId = targetId,
                    Timestamp = now
                };
            }

            default:
                return new AgentEvent
                {
                    Source = AgentSource.Antigravity,
                    SessionId = sessionId,
                    Event = AgentEventKind.Thinking,
                    Status = AgentVisualState.Thinking,
                    Title = "Antigravity 活动中",
                    Summary = lastUserInput ?? rawEvent,
                    WorkspaceName = workspaceName,
                    WorkspacePath = workspacePath,
                    TargetBundleId = targetId,
                    Timestamp = now
                };
        }
    }

    private static AgentEvent? ParseClaude(
        JsonElement? json,
        string? eventHint,
        string? targetOverride,
        DateTimeOffset now)
    {
        var rawEvent = GetString(json, "hook_event_name") ?? NonEmpty(eventHint) ?? "Stop";
        var sessionId = GetString(json, "session_id") ?? "claude-default";
        var cwd = GetString(json, "cwd");
        var workspaceName = ExtractWorkspaceName(cwd);
        var targetId = NormalizeTargetOverride(targetOverride) ?? AgentSource.Claude.DefaultTargetAppId();

        switch (rawEvent)
        {
            case "UserPromptSubmit":
            {
                var prompt = SummarizeText(GetString(json, "prompt"));
                return new AgentEvent
                {
                    Source = AgentSource.Claude,
                    SessionId = sessionId,
                    Event = AgentEventKind.Thinking,
                    Status = AgentVisualState.Thinking,
                    Title = "Claude Code 思考中",
                    Summary = prompt ?? (workspaceName is not null ? $"处理 {workspaceName}" : "收到新指令"),
                    WorkspaceName = workspaceName,
                    WorkspacePath = cwd,
                    TargetBundleId = targetId,
                    Timestamp = now
                };
            }

            case "PreToolUse":
            case "PostToolUse":
            {
                var toolName = GetString(json, "tool_name") ?? "tool";
                return new AgentEvent
                {
                    Source = AgentSource.Claude,
                    SessionId = sessionId,
                    Event = AgentEventKind.ToolUse,
                    Status = AgentVisualState.Working,
                    Title = "Claude Code 执行中",
                    Summary = $"执行：{FriendlyToolName(toolName)}",
                    ToolName = toolName,
                    WorkspaceName = workspaceName,
                    WorkspacePath = cwd,
                    TargetBundleId = targetId,
                    Timestamp = now
                };
            }

            case "Notification":
            {
                var notifType = GetString(json, "notification_type") ?? GetString(json, "type") ?? string.Empty;
                var message = SummarizeText(GetString(json, "message"));
                var isPermission = notifType.Contains("permission", StringComparison.OrdinalIgnoreCase)
                    || notifType.Contains("elicitation", StringComparison.OrdinalIgnoreCase);
                return new AgentEvent
                {
                    Source = AgentSource.Claude,
                    SessionId = sessionId,
                    Event = AgentEventKind.Waiting,
                    Status = AgentVisualState.Waiting,
                    Title = isPermission ? "Claude Code 等待审批" : "Claude Code 需要你的关注",
                    Summary = message ?? "请切回窗口确认操作",
                    ToolName = GetString(json, "tool_name"),
                    WorkspaceName = workspaceName,
                    WorkspacePath = cwd,
                    TargetBundleId = targetId,
                    Timestamp = now
                };
            }

            case "Stop":
                if (GetBool(json, "stop_hook_active") == true)
                {
                    return null;
                }
                return new AgentEvent
                {
                    Source = AgentSource.Claude,
                    SessionId = sessionId,
                    Event = AgentEventKind.Stop,
                    Status = AgentVisualState.Done,
                    Title = "Claude Code 任务完成",
                    Summary = workspaceName is not null ? $"{workspaceName} 本轮任务已完成" : "本轮任务已完成",
                    WorkspaceName = workspaceName,
                    WorkspacePath = cwd,
                    TerminationReason = "STOP",
                    FullyIdle = true,
                    TargetBundleId = targetId,
                    Timestamp = now
                };

            default:
                return new AgentEvent
                {
                    Source = AgentSource.Claude,
                    SessionId = sessionId,
                    Event = AgentEventKind.Thinking,
                    Status = AgentVisualState.Thinking,
                    Title = "Claude Code 活动中",
                    Summary = rawEvent,
                    WorkspaceName = workspaceName,
                    WorkspacePath = cwd,
                    TargetBundleId = targetId,
                    Timestamp = now
                };
        }
    }

    private static AgentEvent ParseCodex(
        JsonElement? json,
        string? eventHint,
        string? targetOverride,
        DateTimeOffset now)
    {
        var rawType = GetString(json, "type")
            ?? GetString(json, "hook_event_name")
            ?? NonEmpty(eventHint)
            ?? "Stop";
        var sessionId = GetString(json, "thread-id")
            ?? GetString(json, "thread_id")
            ?? GetString(json, "session_id")
            ?? "codex-default";
        var cwd = GetString(json, "cwd");
        var workspaceName = ExtractWorkspaceName(cwd);
        var targetId = NormalizeTargetOverride(targetOverride) ?? AgentSource.Codex.DefaultTargetAppId();

        var inputMessages = GetStringArray(json, "input-messages") ?? GetStringArray(json, "input_messages");
        var lastAssistant = SummarizeText(GetString(json, "last-assistant-message") ?? GetString(json, "last_assistant_message"));
        var firstPrompt = SummarizeText(inputMessages is { Count: > 0 } ? inputMessages[^1] : null);

        var normalized = rawType.ToLowerInvariant();
        if (normalized.Contains("error") || normalized.Contains("fail"))
        {
            return new AgentEvent
            {
                Source = AgentSource.Codex,
                SessionId = sessionId,
                Event = AgentEventKind.Error,
                Status = AgentVisualState.Error,
                Title = "Codex 执行出错",
                Summary = lastAssistant ?? firstPrompt ?? "任务异常结束",
                WorkspaceName = workspaceName,
                WorkspacePath = cwd,
                TargetBundleId = targetId,
                Timestamp = now
            };
        }

        if (normalized.Contains("approval") || normalized.Contains("permission") || normalized.Contains("waiting"))
        {
            return new AgentEvent
            {
                Source = AgentSource.Codex,
                SessionId = sessionId,
                Event = AgentEventKind.Waiting,
                Status = AgentVisualState.Waiting,
                Title = "Codex 等待确认",
                Summary = firstPrompt ?? "需要你的审批",
                WorkspaceName = workspaceName,
                WorkspacePath = cwd,
                TargetBundleId = targetId,
                Timestamp = now
            };
        }

        if (normalized.Contains("tool"))
        {
            var toolName = GetString(json, "tool_name") ?? GetString(json, "toolName") ?? "tool";
            return new AgentEvent
            {
                Source = AgentSource.Codex,
                SessionId = sessionId,
                Event = AgentEventKind.ToolUse,
                Status = AgentVisualState.Working,
                Title = "Codex 执行中",
                Summary = $"执行：{FriendlyToolName(toolName)}",
                ToolName = toolName,
                WorkspaceName = workspaceName,
                WorkspacePath = cwd,
                TargetBundleId = targetId,
                Timestamp = now
            };
        }

        if (normalized.Contains("start") || normalized.Contains("prompt") || normalized.Contains("think"))
        {
            return new AgentEvent
            {
                Source = AgentSource.Codex,
                SessionId = sessionId,
                Event = AgentEventKind.Thinking,
                Status = AgentVisualState.Thinking,
                Title = "Codex 思考中",
                Summary = firstPrompt ?? (workspaceName is not null ? $"处理 {workspaceName}" : "开始执行任务"),
                WorkspaceName = workspaceName,
                WorkspacePath = cwd,
                TargetBundleId = targetId,
                Timestamp = now
            };
        }

        return new AgentEvent
        {
            Source = AgentSource.Codex,
            SessionId = sessionId,
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "Codex 任务完成",
            Summary = firstPrompt ?? lastAssistant ?? (workspaceName is not null ? $"{workspaceName} 任务已完成" : "本轮任务已完成"),
            WorkspaceName = workspaceName,
            WorkspacePath = cwd,
            TerminationReason = rawType,
            FullyIdle = true,
            TargetBundleId = targetId,
            Timestamp = now
        };
    }

    private static AgentEvent ParseCustom(
        JsonElement? json,
        string? eventHint,
        string? targetOverride,
        DateTimeOffset now)
    {
        var statusRaw = GetString(json, "status") ?? NonEmpty(eventHint) ?? "done";
        var status = AgentEnumParsers.TryParseVisualState(statusRaw, out var parsed) ? parsed : AgentVisualState.Done;
        var kind = status switch
        {
            AgentVisualState.Idle => AgentEventKind.Stop,
            AgentVisualState.Thinking => AgentEventKind.Thinking,
            AgentVisualState.Working => AgentEventKind.ToolUse,
            AgentVisualState.Waiting => AgentEventKind.Waiting,
            AgentVisualState.Done => AgentEventKind.Stop,
            AgentVisualState.Error => AgentEventKind.Error,
            _ => AgentEventKind.Stop
        };

        return new AgentEvent
        {
            Source = AgentSource.Custom,
            SessionId = GetString(json, "sessionId") ?? "custom-session",
            Event = kind,
            Status = status,
            Title = GetString(json, "title") ?? "Agent 通知",
            Summary = SummarizeText(GetString(json, "summary")) ?? "收到自定义测试事件",
            ToolName = GetString(json, "toolName"),
            WorkspaceName = GetString(json, "workspaceName"),
            TargetBundleId = NormalizeTargetOverride(targetOverride) ?? NormalizeTargetOverride(GetString(json, "targetBundleId")),
            Timestamp = now
        };
    }

    public static string? SummarizeText(string? raw, int maxLength = 72)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var parts = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return null;
        }

        var singleLine = string.Join(' ', parts).Trim();
        if (singleLine.Length <= maxLength)
        {
            return singleLine;
        }

        return string.Concat(singleLine.AsSpan(0, maxLength - 1), "…");
    }

    public static string FriendlyToolName(string raw)
    {
        var lower = raw.ToLowerInvariant();
        if (lower.Contains("command") || lower == "bash" || lower.Contains("shell") || lower.Contains("powershell"))
        {
            return "运行终端命令";
        }
        if (lower.Contains("edit") || lower.Contains("write") || lower.Contains("replace"))
        {
            return "修改代码文件";
        }
        if (lower.Contains("read") || lower.Contains("view") || lower.Contains("grep") || lower.Contains("find"))
        {
            return "阅读与检索代码";
        }
        if (lower.Contains("browser") || lower.Contains("web") || lower.Contains("search"))
        {
            return "检索网页信息";
        }
        return raw;
    }

    public static string? ExtractWorkspaceName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var trimmed = path.Trim().TrimEnd('\\', '/');
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        var idx = trimmed.LastIndexOfAny(['\\', '/']);
        var segment = idx >= 0 ? trimmed[(idx + 1)..] : trimmed;
        return string.IsNullOrWhiteSpace(segment) ? null : segment;
    }

    private static string? ExtractWorkspacePath(string? cwd, IReadOnlyList<string>? workspacePaths)
    {
        if (workspacePaths is { Count: > 0 } && !string.IsNullOrWhiteSpace(workspacePaths[0]))
        {
            return workspacePaths[0];
        }
        return NonEmpty(cwd);
    }

    private static string? NormalizeTargetOverride(string? raw)
    {
        var trimmed = NonEmpty(raw);
        return trimmed?.ToLowerInvariant();
    }

    private static string? NonEmpty(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        return value.Trim();
    }

    private static string? GetString(JsonElement? root, string property)
    {
        if (root is null || !root.Value.TryGetProperty(property, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return null;
        }
        return NonEmpty(prop.GetString());
    }

    private static string? GetNestedString(JsonElement? root, string parentProperty, string childProperty)
    {
        if (root is null
            || !root.Value.TryGetProperty(parentProperty, out var parent)
            || parent.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        return GetString(parent, childProperty);
    }

    private static bool? GetBool(JsonElement? root, string property)
    {
        if (root is null || !root.Value.TryGetProperty(property, out var prop))
        {
            return null;
        }
        return prop.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };
    }

    private static List<string>? GetStringArray(JsonElement? root, string property)
    {
        if (root is null || !root.Value.TryGetProperty(property, out var prop) || prop.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        var list = new List<string>();
        foreach (var item in prop.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var str = NonEmpty(item.GetString());
                if (str is not null)
                {
                    list.Add(str);
                }
            }
        }
        return list.Count > 0 ? list : null;
    }
}
```

- [ ] **Step 4: Run tests and verify pass**

Run: `dotnet test windows/Seekinward.sln --filter HookAdapterTests`
Expected: PASS (8 passed, 0 failed).

- [ ] **Step 5: Commit**

```powershell
git add windows/src/Seekinward.SharedProtocol/HookAdapter.cs windows/tests/Seekinward.Tests/HookAdapterTests.cs
git commit -m "feat(windows): 实现 Antigravity/Claude/Codex/Custom 统一 HookAdapter"
```

---

## Task 3: Named Pipe Transport (`PipeClient` & `PipeServer` with Current-User ACL)

**Files:**
- Create: `windows/src/Seekinward.SharedProtocol/PipeClient.cs`
- Create: `windows/src/Seekinward.SharedProtocol/PipeServer.cs`
- Create: `windows/tests/Seekinward.Tests/PipeTransportTests.cs`

*(Note: Placing `PipeServer` in `Seekinward.SharedProtocol` keeps both transport ends cohesive, directly unit-testable without WPF overhead, and reusable by `Seekinward.App`.)*

- [ ] **Step 1: Write failing tests in `windows/tests/Seekinward.Tests/PipeTransportTests.cs`**

```csharp
using System.Diagnostics;
using Seekinward.SharedProtocol;
using Xunit;

namespace Seekinward.Tests;

public sealed class PipeTransportTests
{
    [Fact]
    public void PipeClient_FailsFastWhenServerDoesNotExist()
    {
        var pipeName = $"seekinward-missing-{Guid.NewGuid():N}";
        var ev = new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "s1",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "Done",
            Summary = "Test"
        };

        var sw = Stopwatch.StartNew();
        var ok = PipeClient.TrySend(ev, pipeName, timeoutMs: 100);
        sw.Stop();

        Assert.False(ok);
        Assert.True(sw.ElapsedMilliseconds < 500, $"Expected fast failure, took {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task PipeServerAndClient_RoundTripUtf8Event()
    {
        var pipeName = $"seekinward-test-{Guid.NewGuid():N}";
        var received = new TaskCompletionSource<AgentEvent>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var server = new PipeServer(pipeName, ev => received.TrySetResult(ev));
        server.Start();

        var expected = new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "roundtrip-1",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "Antigravity 任务完成",
            Summary = "Named Pipe 中文端到端收发成功",
            WorkspaceName = "Seekinward",
            TargetBundleId = "antigravity"
        };

        var sent = PipeClient.TrySend(expected, pipeName, timeoutMs: 500);
        Assert.True(sent);

        var actual = await received.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(expected.SessionId, actual.SessionId);
        Assert.Equal(expected.Summary, actual.Summary);
        Assert.Equal(expected.Source, actual.Source);
        Assert.Equal(expected.Status, actual.Status);
    }

    [Fact]
    public async Task PipeServer_HandlesConcurrentBurstAndMalformedLines()
    {
        var pipeName = $"seekinward-burst-{Guid.NewGuid():N}";
        var list = new List<AgentEvent>();
        var allDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var server = new PipeServer(pipeName, ev =>
        {
            lock (list)
            {
                list.Add(ev);
                if (list.Count == 5)
                {
                    allDone.TrySetResult();
                }
            }
        });
        server.Start();

        var tasks = Enumerable.Range(0, 5).Select(i => Task.Run(() =>
        {
            var ev = new AgentEvent
            {
                Source = AgentSource.Claude,
                SessionId = $"s-{i}",
                Event = AgentEventKind.ToolUse,
                Status = AgentVisualState.Working,
                Title = "Claude 执行中",
                Summary = $"任务 #{i}"
            };
            return PipeClient.TrySend(ev, pipeName, timeoutMs: 1000);
        })).ToArray();

        var results = await Task.WhenAll(tasks);
        Assert.All(results, r => Assert.True(r));

        await allDone.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(5, list.Count);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test windows/Seekinward.sln --filter PipeTransportTests`
Expected: FAIL because `PipeClient` and `PipeServer` do not exist yet.

- [ ] **Step 3: Implement `PipeClient.cs` and `PipeServer.cs`**

`windows/src/Seekinward.SharedProtocol/PipeClient.cs`:
```csharp
using System.IO.Pipes;
using System.Text;

namespace Seekinward.SharedProtocol;

public static class PipeClient
{
    public static bool TrySend(AgentEvent ev, string? pipeName = null, int timeoutMs = 100)
    {
        var resolved = SeekinwardPaths.ResolvePipeName(pipeName ?? SeekinwardPaths.DefaultPipeName);
        var line = AgentEventJson.Serialize(ev) + "\n";
        var payload = Encoding.UTF8.GetBytes(line);
        return TrySendRaw(payload, resolved, timeoutMs);
    }

    public static bool TrySendRaw(byte[] payload, string pipeName, int timeoutMs = 100)
    {
        if (payload.Length == 0 || string.IsNullOrWhiteSpace(pipeName))
        {
            return false;
        }

        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.None);
            client.Connect(Math.Max(10, timeoutMs));
            client.Write(payload, 0, payload.Length);
            client.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }
}
```

`windows/src/Seekinward.SharedProtocol/PipeServer.cs`:
```csharp
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Seekinward.SharedProtocol;

public sealed class PipeServer : IAsyncDisposable
{
    private const int MaxPayloadBytes = 256 * 1024;
    private readonly string _pipeName;
    private readonly Action<AgentEvent> _onEvent;
    private CancellationTokenSource? _cts;
    private Task? _listenLoopTask;

    public PipeServer(string? pipeName, Action<AgentEvent> onEvent)
    {
        _pipeName = SeekinwardPaths.ResolvePipeName(pipeName ?? SeekinwardPaths.DefaultPipeName);
        _onEvent = onEvent ?? throw new ArgumentNullException(nameof(onEvent));
    }

    public string PipeName => _pipeName;

    public void Start()
    {
        if (_cts is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _listenLoopTask = Task.Run(() => AcceptLoopAsync(token), token);
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? stream = null;
            try
            {
                stream = CreateSecureServerStream(_pipeName);
                await stream.WaitForConnectionAsync(ct).ConfigureAwait(false);
                var connected = stream;
                stream = null;
                _ = Task.Run(() => HandleClientAsync(connected, ct), ct);
            }
            catch (OperationCanceledException)
            {
                stream?.Dispose();
                break;
            }
            catch
            {
                stream?.Dispose();
                try
                {
                    await Task.Delay(50, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream stream, CancellationToken ct)
    {
        await using (stream)
        {
            using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            readCts.CancelAfter(250);

            using var ms = new MemoryStream();
            var buffer = new byte[4096];
            try
            {
                while (ms.Length < MaxPayloadBytes)
                {
                    var remaining = MaxPayloadBytes - (int)ms.Length;
                    var toRead = Math.Min(buffer.Length, remaining);
                    var n = await stream.ReadAsync(buffer.AsMemory(0, toRead), readCts.Token).ConfigureAwait(false);
                    if (n <= 0)
                    {
                        break;
                    }
                    ms.Write(buffer, 0, n);
                }
            }
            catch
            {
                // Partial read or timeout; parse whatever complete lines arrived.
            }

            if (ms.Length == 0)
            {
                return;
            }

            var text = Encoding.UTF8.GetString(ms.ToArray());
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var line in lines)
            {
                var ev = AgentEventJson.Deserialize(line);
                if (ev is not null)
                {
                    try
                    {
                        _onEvent(ev);
                    }
                    catch
                    {
                        // Listener errors must never crash the pipe accept loop.
                    }
                }
            }
        }
    }

    private static NamedPipeServerStream CreateSecureServerStream(string pipeName)
    {
        var security = new PipeSecurity();
        var currentUser = WindowsIdentity.GetCurrent().User;
        if (currentUser is not null)
        {
            security.AddAccessRule(new PipeAccessRule(
                currentUser,
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
        }

        return NamedPipeServerStreamAcl.Create(
            pipeName,
            PipeDirection.In,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 16 * 1024,
            outBufferSize: 0,
            security);
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is null)
        {
            return;
        }

        _cts.Cancel();
        if (_listenLoopTask is not null)
        {
            try
            {
                await _listenLoopTask.ConfigureAwait(false);
            }
            catch
            {
                // Ignore shutdown cancellation.
            }
        }
        _cts.Dispose();
        _cts = null;
    }
}
```

- [ ] **Step 4: Run tests and verify pass**

Run: `dotnet test windows/Seekinward.sln --filter PipeTransportTests`
Expected: PASS (3 passed, 0 failed).

- [ ] **Step 5: Commit**

```powershell
git add windows/src/Seekinward.SharedProtocol/PipeClient.cs windows/src/Seekinward.SharedProtocol/PipeServer.cs windows/tests/Seekinward.Tests/PipeTransportTests.cs
git commit -m "feat(windows): 实现当前用户独占 ACL 的 Named Pipe 客户端与服务端"
```

---

## Task 4: `Seekinward.Hook` CLI (`seekinward-hook.exe`)

**Files:**
- Create: `windows/src/Seekinward.Hook/Seekinward.Hook.csproj`
- Create: `windows/src/Seekinward.Hook/HookCliRunner.cs`
- Create: `windows/src/Seekinward.Hook/Program.cs`
- Modify: `windows/Seekinward.sln`
- Modify: `windows/tests/Seekinward.Tests/Seekinward.Tests.csproj`
- Create: `windows/tests/Seekinward.Tests/HookCliRunnerTests.cs`

- [ ] **Step 1: Create `Seekinward.Hook.csproj` and add to solution & test references**

`windows/src/Seekinward.Hook/Seekinward.Hook.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <AssemblyName>seekinward-hook</AssemblyName>
    <TargetFramework>net8.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\Seekinward.SharedProtocol\Seekinward.SharedProtocol.csproj" />
  </ItemGroup>
</Project>
```

Add `Seekinward.Hook` to `windows/Seekinward.sln` and add `<ProjectReference Include="..\..\src\Seekinward.Hook\Seekinward.Hook.csproj" />` to `Seekinward.Tests.csproj`.

- [ ] **Step 2: Write failing tests in `windows/tests/Seekinward.Tests/HookCliRunnerTests.cs`**

```csharp
using Seekinward.Hook;
using Seekinward.SharedProtocol;
using Xunit;

namespace Seekinward.Tests;

public sealed class HookCliRunnerTests
{
    [Fact]
    public void ParseArgs_SupportsAllFlagsAndCompatibilityAliases()
    {
        var opts = HookCliRunner.ParseArgs([
            "--source", "claude",
            "--event", "Notification",
            "--socket", "my-custom-pipe",
            "--bundle", "code",
            "--title", "标题",
            "--summary", "摘要"
        ]);

        Assert.Equal(AgentSource.Claude, opts.Source);
        Assert.Equal("Notification", opts.EventHint);
        Assert.Equal("my-custom-pipe", opts.PipeName);
        Assert.Equal("code", opts.TargetOverride);
        Assert.Equal("标题", opts.TestTitle);
        Assert.Equal("摘要", opts.TestSummary);
    }

    [Fact]
    public void Execute_AntigravityAlwaysWritesEmptyJsonObjectAndReturnsZeroEvenWhenSendFails()
    {
        var stdout = new StringWriter();
        AgentEvent? captured = null;

        var exitCode = HookCliRunner.Execute(
            args: ["--source", "antigravity", "--test", "done", "--summary", "构建通过"],
            stdinReader: () => Array.Empty<byte>(),
            sendEvent: (ev, _) => { captured = ev; return false; },
            stdoutWriter: stdout);

        Assert.Equal(0, exitCode);
        Assert.Equal("{}\n", stdout.ToString());
        Assert.NotNull(captured);
        Assert.Equal(AgentSource.Antigravity, captured.Source);
        Assert.Equal(AgentVisualState.Done, captured.Status);
        Assert.Equal("构建通过", captured.Summary);
    }

    [Fact]
    public void Execute_CodexPositionalJson_ParsesWithoutReadingStdin()
    {
        var stdout = new StringWriter();
        AgentEvent? captured = null;
        var stdinRead = false;

        var exitCode = HookCliRunner.Execute(
            args: ["--source", "codex", """{"type":"agent-turn-complete","thread-id":"t1","input-messages":["hello"]}"""],
            stdinReader: () => { stdinRead = true; return Array.Empty<byte>(); },
            sendEvent: (ev, _) => { captured = ev; return true; },
            stdoutWriter: stdout);

        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, stdout.ToString());
        Assert.False(stdinRead);
        Assert.NotNull(captured);
        Assert.Equal("t1", captured.SessionId);
        Assert.Equal("hello", captured.Summary);
    }
}
```

- [ ] **Step 3: Run test to verify it fails**

Run: `dotnet test windows/Seekinward.sln --filter HookCliRunnerTests`
Expected: FAIL because `HookCliRunner` does not exist yet.

- [ ] **Step 4: Implement `HookCliRunner.cs` and `Program.cs`**

`windows/src/Seekinward.Hook/HookCliRunner.cs`:
```csharp
using System.Text;
using Seekinward.SharedProtocol;

namespace Seekinward.Hook;

public sealed record HookCliOptions
{
    public AgentSource Source { get; init; } = AgentSource.Antigravity;
    public string? EventHint { get; init; }
    public string PipeName { get; init; } = SeekinwardPaths.DefaultPipeName;
    public string? TargetOverride { get; init; }
    public string? TestStatus { get; init; }
    public string? TestTitle { get; init; }
    public string? TestSummary { get; init; }
    public string? PositionalJson { get; init; }
}

public static class HookCliRunner
{
    public static HookCliOptions ParseArgs(IReadOnlyList<string> args)
    {
        var source = AgentSource.Antigravity;
        string? eventHint = null;
        var pipeName = SeekinwardPaths.DefaultPipeName;
        string? targetOverride = null;
        string? testStatus = null;
        string? testTitle = null;
        string? testSummary = null;
        string? positionalJson = null;

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--source":
                    if (i + 1 < args.Count && AgentSourceExtensions.TryParseSource(args[i + 1], out var parsedSource))
                    {
                        source = parsedSource;
                        i++;
                    }
                    break;
                case "--event":
                    if (i + 1 < args.Count)
                    {
                        eventHint = args[++i];
                    }
                    break;
                case "--pipe":
                case "--socket":
                    if (i + 1 < args.Count)
                    {
                        pipeName = SeekinwardPaths.ResolvePipeName(args[++i]);
                    }
                    break;
                case "--target":
                case "--bundle":
                    if (i + 1 < args.Count)
                    {
                        targetOverride = args[++i];
                    }
                    break;
                case "--test":
                    if (i + 1 < args.Count)
                    {
                        testStatus = args[++i];
                    }
                    break;
                case "--title":
                    if (i + 1 < args.Count)
                    {
                        testTitle = args[++i];
                    }
                    break;
                case "--summary":
                    if (i + 1 < args.Count)
                    {
                        testSummary = args[++i];
                    }
                    break;
                default:
                    if (arg.TrimStart().StartsWith('{'))
                    {
                        positionalJson = arg;
                    }
                    break;
            }
        }

        return new HookCliOptions
        {
            Source = source,
            EventHint = eventHint,
            PipeName = pipeName,
            TargetOverride = targetOverride,
            TestStatus = testStatus,
            TestTitle = testTitle,
            TestSummary = testSummary,
            PositionalJson = positionalJson
        };
    }

    public static int Execute(
        IReadOnlyList<string> args,
        Func<byte[]> stdinReader,
        Func<AgentEvent, string, bool> sendEvent,
        TextWriter stdoutWriter)
    {
        var opts = ParseArgs(args);

        AgentEvent? eventToSend;
        if (!string.IsNullOrWhiteSpace(opts.TestStatus))
        {
            var status = AgentEnumParsers.TryParseVisualState(opts.TestStatus, out var parsed)
                ? parsed
                : AgentVisualState.Done;
            var kind = status switch
            {
                AgentVisualState.Idle => AgentEventKind.Stop,
                AgentVisualState.Thinking => AgentEventKind.Thinking,
                AgentVisualState.Working => AgentEventKind.ToolUse,
                AgentVisualState.Waiting => AgentEventKind.Waiting,
                AgentVisualState.Done => AgentEventKind.Stop,
                AgentVisualState.Error => AgentEventKind.Error,
                _ => AgentEventKind.Stop
            };
            eventToSend = new AgentEvent
            {
                Source = opts.Source,
                SessionId = $"test-{Guid.NewGuid().ToString("N")[..8]}",
                Event = kind,
                Status = status,
                Title = opts.TestTitle ?? $"{opts.Source.DisplayName()} 测试通知",
                Summary = opts.TestSummary ?? "来自小机器人 Seekinward Hook 桥的测试消息",
                ToolName = status == AgentVisualState.Working ? "run_command" : null,
                WorkspaceName = "Seekinward",
                TargetBundleId = opts.TargetOverride ?? opts.Source.DefaultTargetAppId(),
                Timestamp = DateTimeOffset.UtcNow
            };
        }
        else
        {
            byte[] payloadBytes;
            if (!string.IsNullOrWhiteSpace(opts.PositionalJson))
            {
                payloadBytes = Encoding.UTF8.GetBytes(opts.PositionalJson);
            }
            else
            {
                payloadBytes = stdinReader();
            }

            eventToSend = HookAdapter.Parse(
                source: opts.Source,
                eventHint: opts.EventHint,
                payloadBytes: payloadBytes,
                targetOverride: opts.TargetOverride);
        }

        if (eventToSend is not null)
        {
            try
            {
                sendEvent(eventToSend, opts.PipeName);
            }
            catch
            {
                // Fail-open: never block or fail any AI agent hook.
            }
        }

        if (opts.Source == AgentSource.Antigravity)
        {
            stdoutWriter.Write("{}\n");
            stdoutWriter.Flush();
        }

        return 0;
    }
}
```

`windows/src/Seekinward.Hook/Program.cs`:
```csharp
using System.Text;
using Seekinward.Hook;
using Seekinward.SharedProtocol;

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

static byte[] ReadStdinBytes()
{
    if (!Console.IsInputRedirected)
    {
        return Array.Empty<byte>();
    }

    using var ms = new MemoryStream();
    using var input = Console.OpenStandardInput();
    var buffer = new byte[4096];
    const int maxBytes = 256 * 1024;
    int read;
    while (ms.Length < maxBytes && (read = input.Read(buffer, 0, Math.Min(buffer.Length, maxBytes - (int)ms.Length))) > 0)
    {
        ms.Write(buffer, 0, read);
    }
    return ms.ToArray();
}

return HookCliRunner.Execute(
    args: args,
    stdinReader: ReadStdinBytes,
    sendEvent: (ev, pipe) => PipeClient.TrySend(ev, pipe, timeoutMs: 100),
    stdoutWriter: Console.Out);
```

- [ ] **Step 5: Run tests and verify pass**

Run: `dotnet test windows/Seekinward.sln`
Expected: PASS (all previous + 3 new tests passing).

- [ ] **Step 6: Commit**

```powershell
git add windows/Seekinward.sln windows/src/Seekinward.Hook windows/tests/Seekinward.Tests
git commit -m "feat(windows): 实现极速 fail-open seekinward-hook CLI"
```

---

## Task 5: Preferences Models, `PreferencesRepository`, and `AgentStateStore`

**Files:**
- Create: `windows/src/Seekinward.App/Seekinward.App.csproj`
- Create: `windows/src/Seekinward.App/Models/PreferencesModels.cs`
- Create: `windows/src/Seekinward.App/State/Contracts.cs`
- Create: `windows/src/Seekinward.App/State/PreferencesRepository.cs`
- Create: `windows/src/Seekinward.App/State/AgentStateStore.cs`
- Modify: `windows/Seekinward.sln`
- Modify: `windows/tests/Seekinward.Tests/Seekinward.Tests.csproj`
- Create: `windows/tests/Seekinward.Tests/AgentStateStoreTests.cs`

- [ ] **Step 1: Create `Seekinward.App.csproj` and add to solution & test references**

`windows/src/Seekinward.App/Seekinward.App.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <AssemblyName>Seekinward</AssemblyName>
    <TargetFramework>net8.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <UseWindowsForms>true</UseWindowsForms>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\Seekinward.SharedProtocol\Seekinward.SharedProtocol.csproj" />
  </ItemGroup>
</Project>
```

Add `Seekinward.App` to `windows/Seekinward.sln` and reference it from `Seekinward.Tests.csproj`.

- [ ] **Step 2: Create `PreferencesModels.cs`, `Contracts.cs`, `PreferencesRepository.cs`**

`windows/src/Seekinward.App/Models/PreferencesModels.cs`:
```csharp
using Seekinward.SharedProtocol;

namespace Seekinward.App.Models;

public static class BrandNames
{
    public const string ProjectName = "AI Agent 桌面伴侣与统一通知小管家";
    public const string RobotName = "Seekinward";
    public const string TrayTooltip = "AI Agent 桌面伴侣与统一通知小管家 · Seekinward";
}

public enum DisplayMode
{
    Pet,
    Capsule
}

public enum RobotSizePreset
{
    Small,
    Medium,
    Large
}

public enum SoundOption
{
    Glass,
    Pop,
    Tink,
    Hero,
    Ping,
    Submarine,
    Mute
}

public enum HotKeyPreset
{
    AltShiftP,
    CtrlAltS,
    CtrlAltP,
    Disabled
}

public enum DockPreset
{
    BottomRight,
    TopCenter,
    TopRight,
    BottomLeft,
    TopLeft
}

public sealed record TargetAppOption(string AppId, string Label)
{
    public static IReadOnlyList<TargetAppOption> CommonOptions { get; } =
    [
        new("antigravity", "Antigravity"),
        new("codex", "Codex"),
        new("claude", "Claude Desktop"),
        new("code", "VS Code"),
        new("windowsterminal", "Windows Terminal"),
        new("powershell", "PowerShell")
    ];
}

public sealed class PreferencesData
{
    public DisplayMode DisplayMode { get; set; } = DisplayMode.Pet;
    public RobotSizePreset RobotSize { get; set; } = RobotSizePreset.Medium;
    public SoundOption SoundOption { get; set; } = SoundOption.Glass;
    public bool HideInFullScreen { get; set; }
    public HotKeyPreset HotKeyPreset { get; set; } = HotKeyPreset.AltShiftP;
    public bool AutoShowOnAlertWhenHidden { get; set; }
    public Dictionary<string, string> TargetAppOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool HasSavedOrigin { get; set; }
    public double SavedOriginX { get; set; }
    public double SavedOriginY { get; set; }
}

public static class PreferencesMetadata
{
    public static string Label(this DisplayMode mode) => mode switch
    {
        DisplayMode.Pet => $"像素小机器人 {BrandNames.RobotName}",
        DisplayMode.Capsule => "极简悬浮胶囊",
        _ => mode.ToString()
    };

    public static string Label(this RobotSizePreset size) => size switch
    {
        RobotSizePreset.Small => "小 (56px)",
        RobotSizePreset.Medium => "中 (72px)",
        RobotSizePreset.Large => "大 (88px)",
        _ => "中 (72px)"
    };

    public static double DipSize(this RobotSizePreset size) => size switch
    {
        RobotSizePreset.Small => 56,
        RobotSizePreset.Medium => 72,
        RobotSizePreset.Large => 88,
        _ => 72
    };

    public static string Label(this SoundOption option) => option == SoundOption.Mute ? "静音" : option.ToString();

    public static string ShortDisplay(this HotKeyPreset preset) => preset switch
    {
        HotKeyPreset.AltShiftP => "Alt+Shift+P",
        HotKeyPreset.CtrlAltS => "Ctrl+Alt+S",
        HotKeyPreset.CtrlAltP => "Ctrl+Alt+P",
        HotKeyPreset.Disabled => "无",
        _ => "无"
    };

    public static string Label(this HotKeyPreset preset) => preset switch
    {
        HotKeyPreset.AltShiftP => "Alt+Shift+P（推荐）",
        HotKeyPreset.CtrlAltS => "Ctrl+Alt+S",
        HotKeyPreset.CtrlAltP => "Ctrl+Alt+P",
        HotKeyPreset.Disabled => "关闭全局快捷键",
        _ => "关闭全局快捷键"
    };

    public static string Label(this DockPreset preset) => preset switch
    {
        DockPreset.BottomRight => "停靠右下角",
        DockPreset.TopCenter => "贴近顶部居中",
        DockPreset.TopRight => "停靠右上角",
        DockPreset.BottomLeft => "停靠左下角",
        DockPreset.TopLeft => "停靠左上角",
        _ => "停靠右下角"
    };

    public static (byte R, byte G, byte B) AccentRgb(this AgentSource source) => source switch
    {
        AgentSource.Antigravity => (61, 158, 255),
        AgentSource.Codex => (41, 204, 143),
        AgentSource.Claude => (242, 133, 71),
        _ => (168, 122, 255)
    };
}
```

`windows/src/Seekinward.App/State/Contracts.cs`:
```csharp
using Seekinward.App.Models;
using Seekinward.SharedProtocol;

namespace Seekinward.App.State;

public interface IForegroundAppProvider
{
    string? GetForegroundAppId();
}

public interface IWindowActivator
{
    void Activate(string targetAppId, AgentSource fallbackSource, string? workspaceName = null);
}

public interface ISoundPlayer
{
    void Play(SoundOption option);
}

public interface IPreferencesStore
{
    PreferencesData Load();
    void Save(PreferencesData data);
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
```

`windows/src/Seekinward.App/State/PreferencesRepository.cs`:
```csharp
using System.Text.Json;
using System.Text.Json.Serialization;
using Seekinward.App.Models;
using Seekinward.SharedProtocol;

namespace Seekinward.App.State;

public sealed class PreferencesRepository : IPreferencesStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly string _filePath;

    public PreferencesRepository(string? filePath = null)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath) ? SeekinwardPaths.PreferencesFilePath : filePath;
    }

    public PreferencesData Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new PreferencesData();
            }

            var json = File.ReadAllText(_filePath);
            var loaded = JsonSerializer.Deserialize<PreferencesData>(json, JsonOptions);
            if (loaded is null)
            {
                return new PreferencesData();
            }

            loaded.TargetAppOverrides ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            return loaded;
        }
        catch
        {
            return new PreferencesData();
        }
    }

    public void Save(PreferencesData data)
    {
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tempPath = _filePath + ".tmp";
            var json = JsonSerializer.Serialize(data, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch
        {
            // Never crash the desktop companion on disk I/O errors.
        }
    }
}
```

- [ ] **Step 3: Write failing tests in `windows/tests/Seekinward.Tests/AgentStateStoreTests.cs`**

```csharp
using Seekinward.App.Models;
using Seekinward.App.State;
using Seekinward.SharedProtocol;
using Xunit;

namespace Seekinward.Tests;

public sealed class AgentStateStoreTests
{
    private sealed class FakeForegroundProvider : IForegroundAppProvider
    {
        public string? CurrentAppId { get; set; }
        public string? GetForegroundAppId() => CurrentAppId;
    }

    private sealed class FakeWindowActivator : IWindowActivator
    {
        public List<(string AppId, AgentSource Source, string? Workspace)> Calls { get; } = [];
        public void Activate(string targetAppId, AgentSource fallbackSource, string? workspaceName = null) =>
            Calls.Add((targetAppId, fallbackSource, workspaceName));
    }

    private sealed class FakeSoundPlayer : ISoundPlayer
    {
        public List<SoundOption> Played { get; } = [];
        public void Play(SoundOption option) => Played.Add(option);
    }

    private sealed class MemoryPreferencesStore : IPreferencesStore
    {
        public PreferencesData Data { get; private set; } = new();
        public PreferencesData Load() => Data;
        public void Save(PreferencesData data) => Data = data;
    }

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public void ForegroundSuppression_SkipsBubbleAndSoundWhenTargetIsFrontmost()
    {
        var fg = new FakeForegroundProvider { CurrentAppId = "antigravity" };
        var sound = new FakeSoundPlayer();
        var store = new AgentStateStore(fg, new FakeWindowActivator(), sound, new MemoryPreferencesStore(), new FakeClock());

        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "c1",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "Antigravity 任务完成",
            Summary = "已完成",
            TargetBundleId = "antigravity"
        });

        Assert.Empty(store.UnreadNotifications);
        Assert.Single(store.RecentHistory);
        Assert.Empty(sound.Played);
        Assert.Equal(AgentVisualState.Idle, store.EffectiveVisualState);
    }

    [Fact]
    public void SingleBubbleOverwrite_AndSwitchBackAutoDismiss()
    {
        var fg = new FakeForegroundProvider { CurrentAppId = "chrome" };
        var sound = new FakeSoundPlayer();
        var clock = new FakeClock();
        var store = new AgentStateStore(fg, new FakeWindowActivator(), sound, new MemoryPreferencesStore(), clock);

        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "s1",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "AGY Done",
            Summary = "First",
            TargetBundleId = "antigravity",
            Timestamp = clock.UtcNow
        });

        Assert.Single(store.UnreadNotifications);
        Assert.Equal(AgentVisualState.Done, store.EffectiveVisualState);

        clock.UtcNow = clock.UtcNow.AddSeconds(5);
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Claude,
            SessionId = "s2",
            Event = AgentEventKind.Waiting,
            Status = AgentVisualState.Waiting,
            Title = "Claude 等待审批",
            Summary = "Second",
            TargetBundleId = "claude",
            Timestamp = clock.UtcNow
        });

        Assert.Single(store.UnreadNotifications);
        Assert.Equal("Second", store.UnreadNotifications[0].Summary);
        Assert.Equal(AgentVisualState.Waiting, store.EffectiveVisualState);
        Assert.Equal(2, store.RecentHistory.Count);
        Assert.Equal(2, sound.Played.Count);

        store.HandleActivatedApplication("claude");
        Assert.Empty(store.UnreadNotifications);
        Assert.Equal(AgentVisualState.Idle, store.EffectiveVisualState);
    }

    [Fact]
    public void HiddenPanel_AutoShowsOnAlertWhenEnabled_AndAlwaysOnPing()
    {
        var fg = new FakeForegroundProvider { CurrentAppId = "chrome" };
        var store = new AgentStateStore(fg, new FakeWindowActivator(), new FakeSoundPlayer(), new MemoryPreferencesStore(), new FakeClock());

        var showRequests = 0;
        store.OnAutoShowRequested += () => showRequests++;

        store.IsPanelHidden = true;
        store.AutoShowOnAlertWhenHidden = false;
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Codex,
            SessionId = "c1",
            Event = AgentEventKind.Error,
            Status = AgentVisualState.Error,
            Title = "Codex 出错",
            Summary = "boom",
            TargetBundleId = "codex"
        });
        Assert.Equal(0, showRequests);

        store.AutoShowOnAlertWhenHidden = true;
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Codex,
            SessionId = "c2",
            Event = AgentEventKind.Error,
            Status = AgentVisualState.Error,
            Title = "Codex 出错",
            Summary = "boom 2",
            TargetBundleId = "codex"
        });
        Assert.Equal(1, showRequests);

        store.AutoShowOnAlertWhenHidden = false;
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Custom,
            SessionId = "wake",
            Event = AgentEventKind.Ping,
            Status = AgentVisualState.Idle
        });
        Assert.Equal(2, showRequests);
    }

    [Fact]
    public void ExpireStaleActiveSessions_ResetsSessionsOlderThanTenMinutes()
    {
        var clock = new FakeClock();
        var store = new AgentStateStore(new FakeForegroundProvider(), new FakeWindowActivator(), new FakeSoundPlayer(), new MemoryPreferencesStore(), clock);

        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "long",
            Event = AgentEventKind.ToolUse,
            Status = AgentVisualState.Working,
            Title = "Working",
            Summary = "cmd",
            ToolName = "run_command",
            Timestamp = clock.UtcNow
        });

        Assert.Equal(AgentVisualState.Working, store.EffectiveVisualState);

        clock.UtcNow = clock.UtcNow.AddMinutes(11);
        store.ExpireStaleActiveSessions();

        Assert.Equal(AgentVisualState.Idle, store.EffectiveVisualState);
    }

    [Fact]
    public void PreferencesRepository_CorruptedJsonFallsBackToDefaults()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"seekinward-corrupt-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(tempFile, "{ broken json");
            var repo = new PreferencesRepository(tempFile);
            var loaded = repo.Load();

            Assert.Equal(DisplayMode.Pet, loaded.DisplayMode);
            Assert.Equal(RobotSizePreset.Medium, loaded.RobotSize);
            Assert.Equal(HotKeyPreset.AltShiftP, loaded.HotKeyPreset);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}
```

- [ ] **Step 4: Run test to verify it fails**

Run: `dotnet test windows/Seekinward.sln --filter AgentStateStoreTests`
Expected: FAIL because `AgentStateStore` does not exist yet.

- [ ] **Step 5: Implement `windows/src/Seekinward.App/State/AgentStateStore.cs`**

```csharp
using Seekinward.App.Models;
using Seekinward.SharedProtocol;

namespace Seekinward.App.State;

public sealed class AgentSession
{
    public required string Id { get; init; }
    public required AgentSource Source { get; init; }
    public required string SessionId { get; init; }
    public AgentVisualState Status { get; set; }
    public string LastTitle { get; set; } = string.Empty;
    public string LastSummary { get; set; } = string.Empty;
    public string? LastToolName { get; set; }
    public string? WorkspaceName { get; set; }
    public string? TargetAppId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed record AgentNotification(
    Guid Id,
    string SessionKey,
    AgentSource Source,
    AgentVisualState Status,
    string Title,
    string Summary,
    string? WorkspaceName,
    string TargetAppId,
    double? DurationSeconds,
    DateTimeOffset CreatedAt)
{
    public string? FormattedDuration
    {
        get
        {
            if (DurationSeconds is null || DurationSeconds < 1)
            {
                return null;
            }

            var total = (int)Math.Round(DurationSeconds.Value);
            if (total < 60)
            {
                return $"{total}s";
            }

            return $"{total / 60}m {total % 60}s";
        }
    }
}

public sealed class AgentStateStore
{
    private readonly IForegroundAppProvider _foregroundProvider;
    private readonly IWindowActivator _windowActivator;
    private readonly ISoundPlayer _soundPlayer;
    private readonly IPreferencesStore _preferencesStore;
    private readonly IClock _clock;
    private readonly PreferencesData _prefs;
    private readonly Dictionary<string, AgentSession> _sessions = new(StringComparer.Ordinal);
    private readonly List<AgentNotification> _unreadNotifications = [];
    private readonly List<AgentNotification> _recentHistory = [];

    public AgentStateStore(
        IForegroundAppProvider foregroundProvider,
        IWindowActivator windowActivator,
        ISoundPlayer soundPlayer,
        IPreferencesStore preferencesStore,
        IClock? clock = null)
    {
        _foregroundProvider = foregroundProvider;
        _windowActivator = windowActivator;
        _soundPlayer = soundPlayer;
        _preferencesStore = preferencesStore;
        _clock = clock ?? new SystemClock();
        _prefs = _preferencesStore.Load();
    }

    public IReadOnlyList<AgentNotification> UnreadNotifications => _unreadNotifications;
    public IReadOnlyList<AgentNotification> RecentHistory => _recentHistory;

    public bool BubbleBelow { get; set; }
    public bool AlignLeading { get; set; }
    public bool IsHovered { get; set; }
    public bool IsPanelHidden { get; set; }
    public bool HotKeyRegistrationFailed { get; set; }

    public DisplayMode DisplayMode
    {
        get => _prefs.DisplayMode;
        set
        {
            if (_prefs.DisplayMode == value) return;
            _prefs.DisplayMode = value;
            PersistAndNotifyLayout();
        }
    }

    public RobotSizePreset RobotSize
    {
        get => _prefs.RobotSize;
        set
        {
            if (_prefs.RobotSize == value) return;
            _prefs.RobotSize = value;
            PersistAndNotifyLayout();
        }
    }

    public SoundOption SoundOption
    {
        get => _prefs.SoundOption;
        set
        {
            if (_prefs.SoundOption == value) return;
            _prefs.SoundOption = value;
            _preferencesStore.Save(_prefs);
            OnMenuNeedsUpdate?.Invoke();
        }
    }

    public bool HideInFullScreen
    {
        get => _prefs.HideInFullScreen;
        set
        {
            if (_prefs.HideInFullScreen == value) return;
            _prefs.HideInFullScreen = value;
            _preferencesStore.Save(_prefs);
            OnFullScreenBehaviorChanged?.Invoke(value);
            OnMenuNeedsUpdate?.Invoke();
        }
    }

    public HotKeyPreset HotKeyPreset
    {
        get => _prefs.HotKeyPreset;
        set
        {
            if (_prefs.HotKeyPreset == value) return;
            _prefs.HotKeyPreset = value;
            _preferencesStore.Save(_prefs);
            OnHotKeyPresetChanged?.Invoke(value);
            OnMenuNeedsUpdate?.Invoke();
        }
    }

    public bool AutoShowOnAlertWhenHidden
    {
        get => _prefs.AutoShowOnAlertWhenHidden;
        set
        {
            if (_prefs.AutoShowOnAlertWhenHidden == value) return;
            _prefs.AutoShowOnAlertWhenHidden = value;
            _preferencesStore.Save(_prefs);
            OnMenuNeedsUpdate?.Invoke();
        }
    }

    public event Action? OnStateChanged;
    public event Action? OnLayoutNeedsUpdate;
    public event Action? OnMenuNeedsUpdate;
    public event Action<bool>? OnFullScreenBehaviorChanged;
    public event Action<HotKeyPreset>? OnHotKeyPresetChanged;
    public event Action? OnAutoShowRequested;

    public IReadOnlyList<AgentSession> ActiveSessions => _sessions.Values
        .Where(s => s.Status is AgentVisualState.Thinking or AgentVisualState.Working or AgentVisualState.Waiting)
        .OrderByDescending(s => s.UpdatedAt)
        .ToList();

    public AgentVisualState EffectiveVisualState
    {
        get
        {
            if (_unreadNotifications.Any(n => n.Status == AgentVisualState.Error)) return AgentVisualState.Error;
            if (_unreadNotifications.Any(n => n.Status == AgentVisualState.Waiting)) return AgentVisualState.Waiting;
            if (_unreadNotifications.Count > 0) return AgentVisualState.Done;

            var active = ActiveSessions;
            if (active.Any(s => s.Status == AgentVisualState.Working)) return AgentVisualState.Working;
            if (active.Any(s => s.Status == AgentVisualState.Thinking)) return AgentVisualState.Thinking;
            return AgentVisualState.Idle;
        }
    }

    public AgentSource PrimarySource
    {
        get
        {
            if (_unreadNotifications.Count > 0) return _unreadNotifications[0].Source;
            var active = ActiveSessions;
            if (active.Count > 0) return active[0].Source;
            return AgentSource.Antigravity;
        }
    }

    public string CapsuleStatusText
    {
        get
        {
            if (_unreadNotifications.Count > 0)
            {
                if (_unreadNotifications.Count > 1) return $"{_unreadNotifications.Count} 个任务待查看";
                return _unreadNotifications[0].Status switch
                {
                    AgentVisualState.Error => "任务出错 · 点击查看",
                    AgentVisualState.Waiting => "等待你的确认",
                    _ => "任务已完成 · 点击查看"
                };
            }

            var active = ActiveSessions;
            if (active.Count > 0)
            {
                if (active.Count > 1) return $"{active.Count} 个任务进行中";
                var first = active[0];
                if (first.Status == AgentVisualState.Working && !string.IsNullOrWhiteSpace(first.LastToolName))
                {
                    return HookAdapter.FriendlyToolName(first.LastToolName);
                }
                return first.Status == AgentVisualState.Working ? "执行工具中..." : "思考中...";
            }

            return "待命中";
        }
    }

    public string? LiveActivitySubtitle
    {
        get
        {
            if (_unreadNotifications.Count > 0) return null;
            var active = ActiveSessions;
            if (active.Count == 0) return null;
            var first = active[0];
            if (first.Status == AgentVisualState.Working && !string.IsNullOrWhiteSpace(first.LastToolName))
            {
                return $"{first.Source.ShortTag()} · {HookAdapter.FriendlyToolName(first.LastToolName)}";
            }
            return $"{first.Source.ShortTag()} · 思考中...";
        }
    }

    public bool ShouldShowBubbleStack => _unreadNotifications.Count > 0;

    public void HandleIncomingEvent(AgentEvent ev, bool bypassFrontmostSuppression = false)
    {
        if (ev.Event == AgentEventKind.Ping)
        {
            if (IsPanelHidden)
            {
                OnAutoShowRequested?.Invoke();
            }
            return;
        }

        var key = $"{ev.Source.ToProtocolValue()}:{ev.SessionId}";
        var now = ev.Timestamp == default ? _clock.UtcNow : ev.Timestamp;

        _sessions.TryGetValue(key, out var existing);
        var isFreshTurn = existing is null
            || existing.Status is AgentVisualState.Idle or AgentVisualState.Done or AgentVisualState.Error;
        var startedAt = isFreshTurn ? now : existing!.StartedAt;

        var session = new AgentSession
        {
            Id = key,
            Source = ev.Source,
            SessionId = ev.SessionId,
            Status = ev.Status,
            LastTitle = ev.Title,
            LastSummary = ev.Summary,
            LastToolName = ev.ToolName ?? existing?.LastToolName,
            WorkspaceName = ev.WorkspaceName ?? existing?.WorkspaceName,
            TargetAppId = ev.TargetBundleId ?? existing?.TargetAppId,
            StartedAt = startedAt,
            UpdatedAt = now
        };

        switch (ev.Status)
        {
            case AgentVisualState.Thinking:
            case AgentVisualState.Working:
                _sessions[key] = session;
                _unreadNotifications.RemoveAll(n => n.SessionKey == key);
                break;

            case AgentVisualState.Idle:
                _sessions[key] = session;
                _unreadNotifications.RemoveAll(n => n.SessionKey == key);
                break;

            case AgentVisualState.Done:
            case AgentVisualState.Error:
            case AgentVisualState.Waiting:
            {
                double? duration = existing is not null ? Math.Max(0, (now - existing.StartedAt).TotalSeconds) : null;
                var resolvedApp = ResolveTargetAppId(ev.Source, ev.TargetBundleId);
                var notification = new AgentNotification(
                    Id: Guid.NewGuid(),
                    SessionKey: key,
                    Source: ev.Source,
                    Status: ev.Status,
                    Title: ev.Title,
                    Summary: ev.Summary,
                    WorkspaceName: ev.WorkspaceName,
                    TargetAppId: resolvedApp,
                    DurationSeconds: duration,
                    CreatedAt: now);

                _recentHistory.Insert(0, notification);
                if (_recentHistory.Count > 20)
                {
                    _recentHistory.RemoveRange(20, _recentHistory.Count - 20);
                }

                if (!bypassFrontmostSuppression && IsTargetAppFrontmost(resolvedApp))
                {
                    session.Status = AgentVisualState.Idle;
                    _sessions[key] = session;
                    ClearUnreadMatching(resolvedApp);
                    NotifyAll();
                    return;
                }

                foreach (var replaced in _unreadNotifications.Where(n => n.SessionKey != key))
                {
                    if (_sessions.TryGetValue(replaced.SessionKey, out var prev)
                        && prev.Status is AgentVisualState.Done or AgentVisualState.Error or AgentVisualState.Waiting)
                    {
                        prev.Status = AgentVisualState.Idle;
                    }
                }

                _sessions[key] = session;
                _unreadNotifications.Clear();
                _unreadNotifications.Add(notification);

                if (IsPanelHidden && (AutoShowOnAlertWhenHidden || bypassFrontmostSuppression))
                {
                    OnAutoShowRequested?.Invoke();
                }

                _soundPlayer.Play(SoundOption);
                break;
            }
        }

        NotifyAll();
    }

    public void HandleActivatedApplication(string? foregroundAppId)
    {
        if (string.IsNullOrWhiteSpace(foregroundAppId))
        {
            return;
        }

        if (ClearUnreadMatching(foregroundAppId.Trim().ToLowerInvariant()))
        {
            NotifyAll();
        }
    }

    public void AcknowledgeAndActivate(AgentNotification notification)
    {
        var target = ResolveTargetAppId(notification.Source, notification.TargetAppId);
        Dismiss(notification);
        _windowActivator.Activate(target, notification.Source, notification.WorkspaceName);
    }

    public void Dismiss(AgentNotification notification)
    {
        _unreadNotifications.RemoveAll(n => n.Id == notification.Id);
        if (_sessions.TryGetValue(notification.SessionKey, out var session)
            && session.Status is AgentVisualState.Done or AgentVisualState.Error or AgentVisualState.Waiting)
        {
            session.Status = AgentVisualState.Idle;
        }
        NotifyAll();
    }

    public void DismissAllUnread()
    {
        var keys = _unreadNotifications.Select(n => n.SessionKey).Distinct().ToList();
        _unreadNotifications.Clear();
        foreach (var key in keys)
        {
            if (_sessions.TryGetValue(key, out var session))
            {
                session.Status = AgentVisualState.Idle;
            }
        }
        NotifyAll();
    }

    public void ActivatePrimaryOrAntigravity()
    {
        if (_unreadNotifications.Count > 0)
        {
            AcknowledgeAndActivate(_unreadNotifications[0]);
            return;
        }

        var active = ActiveSessions;
        if (active.Count > 0)
        {
            var first = active[0];
            var appId = ResolveTargetAppId(first.Source, first.TargetAppId);
            _windowActivator.Activate(appId, first.Source, first.WorkspaceName);
            return;
        }

        _windowActivator.Activate(ResolveTargetAppId(AgentSource.Antigravity, null), AgentSource.Antigravity);
    }

    public void SetTargetApp(AgentSource source, string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return;
        _prefs.TargetAppOverrides[source.ToProtocolValue()] = appId.Trim().ToLowerInvariant();
        _preferencesStore.Save(_prefs);
        OnMenuNeedsUpdate?.Invoke();
    }

    public string ResolveTargetAppId(AgentSource source, string? fallback)
    {
        if (_prefs.TargetAppOverrides.TryGetValue(source.ToProtocolValue(), out var over) && !string.IsNullOrWhiteSpace(over))
        {
            return over.Trim().ToLowerInvariant();
        }
        if (!string.IsNullOrWhiteSpace(fallback))
        {
            return fallback.Trim().ToLowerInvariant();
        }
        return source.DefaultTargetAppId();
    }

    public void SaveOrigin(double x, double y)
    {
        _prefs.HasSavedOrigin = true;
        _prefs.SavedOriginX = x;
        _prefs.SavedOriginY = y;
        _preferencesStore.Save(_prefs);
    }

    public (double X, double Y)? LoadSavedOrigin()
    {
        return _prefs.HasSavedOrigin ? (_prefs.SavedOriginX, _prefs.SavedOriginY) : null;
    }

    public void TriggerTestEvent(AgentSource source, AgentVisualState status)
    {
        var kind = status switch
        {
            AgentVisualState.Idle => AgentEventKind.Stop,
            AgentVisualState.Thinking => AgentEventKind.Thinking,
            AgentVisualState.Working => AgentEventKind.ToolUse,
            AgentVisualState.Waiting => AgentEventKind.Waiting,
            AgentVisualState.Done => AgentEventKind.Stop,
            AgentVisualState.Error => AgentEventKind.Error,
            _ => AgentEventKind.Stop
        };

        var title = status switch
        {
            AgentVisualState.Done => $"{source.DisplayName()} 任务完成",
            AgentVisualState.Error => $"{source.DisplayName()} 任务出错",
            AgentVisualState.Waiting => $"{source.DisplayName()} 等待审批",
            AgentVisualState.Working => $"{source.DisplayName()} 执行中",
            AgentVisualState.Thinking => $"{source.DisplayName()} 思考中",
            _ => $"{source.DisplayName()} 已复位"
        };

        var summary = status switch
        {
            AgentVisualState.Done => $"小机器人 {BrandNames.RobotName} 已完成桌面通知验证，点击气泡直接切回窗口",
            AgentVisualState.Error => "示例报错：单元测试 exit status 1，点击切回排查",
            AgentVisualState.Waiting => "请求运行终端命令 `dotnet test`，等你确认",
            AgentVisualState.Working => "正在运行终端命令并验证编译...",
            AgentVisualState.Thinking => "正在分析架构与代码变更...",
            _ => "待命中"
        };

        var ev = new AgentEvent
        {
            Source = source,
            SessionId = $"demo-{source.ToProtocolValue()}",
            Event = kind,
            Status = status,
            Title = title,
            Summary = summary,
            ToolName = status == AgentVisualState.Working ? "run_command" : null,
            WorkspaceName = "Seekinward",
            TargetBundleId = ResolveTargetAppId(source, null),
            Timestamp = _clock.UtcNow
        };

        HandleIncomingEvent(ev, bypassFrontmostSuppression: true);
    }

    public void ExpireStaleActiveSessions()
    {
        var cutoff = _clock.UtcNow.AddMinutes(-10);
        var changed = false;
        foreach (var session in _sessions.Values)
        {
            if (session.Status is AgentVisualState.Thinking or AgentVisualState.Working && session.UpdatedAt < cutoff)
            {
                session.Status = AgentVisualState.Idle;
                changed = true;
            }
        }
        if (changed)
        {
            NotifyAll();
        }
    }

    private bool IsTargetAppFrontmost(string targetAppId)
    {
        var front = _foregroundProvider.GetForegroundAppId();
        return !string.IsNullOrWhiteSpace(front)
            && string.Equals(front.Trim(), targetAppId.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private bool ClearUnreadMatching(string appId)
    {
        var matching = _unreadNotifications
            .Where(n => string.Equals(n.TargetAppId, appId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matching.Count == 0) return false;

        _unreadNotifications.RemoveAll(n => string.Equals(n.TargetAppId, appId, StringComparison.OrdinalIgnoreCase));
        foreach (var item in matching)
        {
            if (_sessions.TryGetValue(item.SessionKey, out var session)
                && session.Status is AgentVisualState.Done or AgentVisualState.Error or AgentVisualState.Waiting)
            {
                session.Status = AgentVisualState.Idle;
            }
        }
        return true;
    }

    private void PersistAndNotifyLayout()
    {
        _preferencesStore.Save(_prefs);
        NotifyAll();
    }

    private void NotifyAll()
    {
        OnStateChanged?.Invoke();
        OnLayoutNeedsUpdate?.Invoke();
        OnMenuNeedsUpdate?.Invoke();
    }
}
```

- [ ] **Step 6: Run tests and verify pass**

Run: `dotnet test windows/Seekinward.sln`
Expected: PASS (all tests including 5 new `AgentStateStoreTests` pass).

- [ ] **Step 7: Commit**

```powershell
git add windows/Seekinward.sln windows/src/Seekinward.App windows/tests/Seekinward.Tests
git commit -m "feat(windows): 实现偏好模型、容错持久化与 AgentStateStore 状态机"
```

---

## Task 6: Windows Platform Services (`NativeMethods`, `ForegroundMonitor`, `GlobalHotKeyManager`, `WindowActivator`, `SoundPlayerService`)

**Files:**
- Create: `windows/src/Seekinward.App/Platform/NativeMethods.cs`
- Create: `windows/src/Seekinward.App/Platform/ForegroundMonitor.cs`
- Create: `windows/src/Seekinward.App/Platform/GlobalHotKeyManager.cs`
- Create: `windows/src/Seekinward.App/Platform/WindowActivator.cs`
- Create: `windows/src/Seekinward.App/Platform/SoundPlayerService.cs`

- [ ] **Step 1: Implement `NativeMethods.cs`**

```csharp
using System.Runtime.InteropServices;
using System.Text;

namespace Seekinward.App.Platform;

internal static class NativeMethods
{
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TOPMOST = 0x00000008;

    public const int WM_HOTKEY = 0x0312;
    public const int WM_MOUSEACTIVATE = 0x0021;
    public const int MA_NOACTIVATE = 3;

    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_NOREPEAT = 0x4000;

    public const uint VK_P = 0x50;
    public const uint VK_S = 0x53;

    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    public const uint WINEVENT_OUTOFCONTEXT = 0x0000;

    public const int SW_RESTORE = 9;
    public const int SW_SHOW = 5;
    public const uint MONITOR_DEFAULTTONEAREST = 2;

    public delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    public static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool DestroyIcon(IntPtr hIcon);
}
```

- [ ] **Step 2: Implement `ForegroundMonitor.cs`**

```csharp
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Seekinward.App.State;

namespace Seekinward.App.Platform;

public sealed class ForegroundMonitor : IForegroundAppProvider, IDisposable
{
    private readonly Func<IntPtr> _selfHwndProvider;
    private readonly NativeMethods.WinEventDelegate _eventCallback;
    private IntPtr _hookHandle;
    private bool _lastFullScreen;

    public event Action<string?>? ForegroundAppChanged;
    public event Action<bool>? FullScreenStateChanged;

    public ForegroundMonitor(Func<IntPtr> selfHwndProvider)
    {
        _selfHwndProvider = selfHwndProvider;
        _eventCallback = OnWinEvent;
    }

    public void Start()
    {
        if (_hookHandle != IntPtr.Zero) return;
        _hookHandle = NativeMethods.SetWinEventHook(
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            NativeMethods.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _eventCallback,
            0,
            0,
            NativeMethods.WINEVENT_OUTOFCONTEXT);
    }

    public string? GetForegroundAppId()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        return ResolveAppIdForWindow(hwnd);
    }

    public bool IsForegroundFullScreen()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero || hwnd == _selfHwndProvider())
        {
            return false;
        }

        var classBuf = new StringBuilder(128);
        _ = NativeMethods.GetClassName(hwnd, classBuf, classBuf.Capacity);
        var cls = classBuf.ToString();
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
        {
            return false;
        }

        if (!NativeMethods.GetWindowRect(hwnd, out var rect))
        {
            return false;
        }

        var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            return false;
        }

        var m = info.rcMonitor;
        return rect.Left <= m.Left + 1
            && rect.Top <= m.Top + 1
            && rect.Right >= m.Right - 1
            && rect.Bottom >= m.Bottom - 1;
    }

    public void PollFullScreenChange()
    {
        var fs = IsForegroundFullScreen();
        if (fs != _lastFullScreen)
        {
            _lastFullScreen = fs;
            FullScreenStateChanged?.Invoke(fs);
        }
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        var appId = ResolveAppIdForWindow(hwnd);
        ForegroundAppChanged?.Invoke(appId);
        PollFullScreenChange();
    }

    internal static string? ResolveAppIdForWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        var name = GetProcessNameLower(pid);

        if (string.Equals(name, "applicationframehost", StringComparison.OrdinalIgnoreCase))
        {
            string? childName = null;
            NativeMethods.EnumChildWindows(hwnd, (childHwnd, _) =>
            {
                _ = NativeMethods.GetWindowThreadProcessId(childHwnd, out var childPid);
                if (childPid != 0 && childPid != pid)
                {
                    var candidate = GetProcessNameLower(childPid);
                    if (!string.IsNullOrWhiteSpace(candidate)
                        && !string.Equals(candidate, "applicationframehost", StringComparison.OrdinalIgnoreCase))
                    {
                        childName = candidate;
                        return false;
                    }
                }
                return true;
            }, IntPtr.Zero);

            if (!string.IsNullOrWhiteSpace(childName))
            {
                return childName;
            }
        }

        return name;
    }

    private static string? GetProcessNameLower(uint pid)
    {
        if (pid == 0) return null;
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName.Trim().ToLowerInvariant();
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
    }
}
```

- [ ] **Step 3: Implement `GlobalHotKeyManager.cs`**

```csharp
using System.Windows.Interop;
using Seekinward.App.Models;

namespace Seekinward.App.Platform;

public sealed class GlobalHotKeyManager : IDisposable
{
    private const int HotKeyId = 0x534B; // 'SK'
    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private bool _registered;

    public event Action? HotKeyPressed;

    public bool LastRegistrationFailed { get; private set; }

    public void Attach(HwndSource source)
    {
        Detach();
        _hwndSource = source;
        _hwnd = source.Handle;
        _hwndSource.AddHook(WndProc);
    }

    public bool Register(HotKeyPreset preset)
    {
        Unregister();
        LastRegistrationFailed = false;

        if (preset == HotKeyPreset.Disabled || _hwnd == IntPtr.Zero)
        {
            return true;
        }

        var (mods, vk) = preset switch
        {
            HotKeyPreset.AltShiftP => (NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_P),
            HotKeyPreset.CtrlAltS => (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_S),
            HotKeyPreset.CtrlAltP => (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_P),
            _ => (0u, 0u)
        };

        if (vk == 0) return true;

        _registered = NativeMethods.RegisterHotKey(_hwnd, HotKeyId, mods, vk);
        LastRegistrationFailed = !_registered;
        return _registered;
    }

    public void Unregister()
    {
        if (_registered && _hwnd != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(_hwnd, HotKeyId);
            _registered = false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotKeyId)
        {
            HotKeyPressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Detach()
    {
        Unregister();
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }
        _hwnd = IntPtr.Zero;
    }

    public void Dispose() => Detach();
}
```

- [ ] **Step 4: Implement `WindowActivator.cs`**

```csharp
using System.Text;
using Seekinward.App.State;
using Seekinward.SharedProtocol;

namespace Seekinward.App.Platform;

public sealed class WindowActivator : IWindowActivator
{
    public void Activate(string targetAppId, AgentSource fallbackSource, string? workspaceName = null)
    {
        var candidates = BuildCandidates(targetAppId, fallbackSource);
        var windows = EnumerateVisibleTopLevelWindows();

        foreach (var candidate in candidates)
        {
            var matching = windows
                .Where(w => string.Equals(w.AppId, candidate, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matching.Count == 0) continue;

            var chosen = !string.IsNullOrWhiteSpace(workspaceName)
                ? matching.FirstOrDefault(w => w.Title.Contains(workspaceName, StringComparison.OrdinalIgnoreCase)) ?? matching[0]
                : matching[0];

            BringToFront(chosen.Handle);
            return;
        }
    }

    private static List<string> BuildCandidates(string primary, AgentSource source)
    {
        var list = new List<string>();
        void Add(string? item)
        {
            if (!string.IsNullOrWhiteSpace(item) && !list.Contains(item, StringComparer.OrdinalIgnoreCase))
            {
                list.Add(item.Trim().ToLowerInvariant());
            }
        }

        Add(primary);
        Add(source.DefaultTargetAppId());

        switch (source)
        {
            case AgentSource.Claude:
                Add("claude");
                Add("code");
                Add("windowsterminal");
                Add("powershell");
                Add("pwsh");
                break;
            case AgentSource.Codex:
                Add("codex");
                Add("code");
                Add("windowsterminal");
                Add("powershell");
                Add("pwsh");
                break;
            case AgentSource.Custom:
                Add("windowsterminal");
                Add("code");
                Add("powershell");
                break;
        }

        return list;
    }

    private sealed record TopWindowInfo(IntPtr Handle, string AppId, string Title);

    private static List<TopWindowInfo> EnumerateVisibleTopLevelWindows()
    {
        var results = new List<TopWindowInfo>();
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (!NativeMethods.IsWindowVisible(hwnd)) return true;

            var titleBuf = new StringBuilder(256);
            var len = NativeMethods.GetWindowText(hwnd, titleBuf, titleBuf.Capacity);
            if (len <= 0) return true;

            var appId = ForegroundMonitor.ResolveAppIdForWindow(hwnd);
            if (!string.IsNullOrWhiteSpace(appId))
            {
                results.Add(new TopWindowInfo(hwnd, appId, titleBuf.ToString()));
            }
            return true;
        }, IntPtr.Zero);
        return results;
    }

    private static void BringToFront(IntPtr targetHwnd)
    {
        if (NativeMethods.IsIconic(targetHwnd))
        {
            NativeMethods.ShowWindow(targetHwnd, NativeMethods.SW_RESTORE);
        }
        else
        {
            NativeMethods.ShowWindow(targetHwnd, NativeMethods.SW_SHOW);
        }

        var foreground = NativeMethods.GetForegroundWindow();
        var currentThread = NativeMethods.GetCurrentThreadId();
        var fgThread = foreground != IntPtr.Zero ? NativeMethods.GetWindowThreadProcessId(foreground, out _) : 0;

        var attached = false;
        try
        {
            if (fgThread != 0 && fgThread != currentThread)
            {
                attached = NativeMethods.AttachThreadInput(currentThread, fgThread, true);
            }
            NativeMethods.BringWindowToTop(targetHwnd);
            NativeMethods.SetForegroundWindow(targetHwnd);
        }
        finally
        {
            if (attached)
            {
                NativeMethods.AttachThreadInput(currentThread, fgThread, false);
            }
        }
    }
}
```

- [ ] **Step 5: Implement `SoundPlayerService.cs`**

```csharp
using System.Media;
using Seekinward.App.Models;
using Seekinward.App.State;

namespace Seekinward.App.Platform;

public sealed class SoundPlayerService : ISoundPlayer
{
    private readonly Dictionary<SoundOption, byte[]> _wavCache = new();

    public void Play(SoundOption option)
    {
        if (option == SoundOption.Mute) return;

        try
        {
            if (!_wavCache.TryGetValue(option, out var wavBytes))
            {
                wavBytes = SynthesizeTone(option);
                _wavCache[option] = wavBytes;
            }

            Task.Run(() =>
            {
                try
                {
                    using var ms = new MemoryStream(wavBytes);
                    using var player = new SoundPlayer(ms);
                    player.PlaySync();
                }
                catch
                {
                    // Ignore audio device errors.
                }
            });
        }
        catch
        {
            // Ignore audio errors.
        }
    }

    private static byte[] SynthesizeTone(SoundOption option)
    {
        var notes = option switch
        {
            SoundOption.Glass => new (double Freq, double DurMs, double Amp)[] { (1174.66, 95, 0.22), (1567.98, 160, 0.20) },
            SoundOption.Pop => new (double Freq, double DurMs, double Amp)[] { (660, 55, 0.25), (990, 75, 0.20) },
            SoundOption.Tink => new (double Freq, double DurMs, double Amp)[] { (1760, 110, 0.18) },
            SoundOption.Hero => new (double Freq, double DurMs, double Amp)[] { (523.25, 80, 0.20), (659.25, 80, 0.20), (783.99, 170, 0.22) },
            SoundOption.Ping => new (double Freq, double DurMs, double Amp)[] { (1318.51, 180, 0.20) },
            SoundOption.Submarine => new (double Freq, double DurMs, double Amp)[] { (392.00, 120, 0.24), (293.66, 170, 0.22) },
            _ => Array.Empty<(double, double, double)>()
        };

        const int sampleRate = 22050;
        var totalSamples = notes.Sum(n => (int)(sampleRate * n.DurMs / 1000.0));
        var pcm = new short[totalSamples];
        var offset = 0;

        foreach (var (freq, durMs, amp) in notes)
        {
            var count = (int)(sampleRate * durMs / 1000.0);
            for (var i = 0; i < count && offset + i < totalSamples; i++)
            {
                var t = i / (double)sampleRate;
                var env = Math.Min(1.0, i / 120.0) * Math.Exp(-4.5 * i / Math.Max(1, count));
                var sample = Math.Sin(2.0 * Math.PI * freq * t) * amp * env;
                pcm[offset + i] = (short)(Math.Clamp(sample, -1.0, 1.0) * short.MaxValue);
            }
            offset += count;
        }

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        var dataSize = pcm.Length * 2;
        bw.Write("RIFF"u8);
        bw.Write(36 + dataSize);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataSize);
        foreach (var s in pcm)
        {
            bw.Write(s);
        }
        return ms.ToArray();
    }
}
```

- [ ] **Step 6: Verify build & existing tests**

Run: `dotnet test windows/Seekinward.sln`
Expected: PASS, 0 compile errors.

- [ ] **Step 7: Commit**

```powershell
git add windows/src/Seekinward.App/Platform
git commit -m "feat(windows): 实现 Win32 前台监控、全屏检测、全局热键、窗口激活与轻量提示音"
```

---

## Task 7: WPF Visual Components (`PixelRobotControl`, `CapsuleView`, `NotificationBubbleView`)

**Files:**
- Create: `windows/src/Seekinward.App/Views/PixelRobotControl.cs`
- Create: `windows/src/Seekinward.App/Views/CapsuleView.xaml`
- Create: `windows/src/Seekinward.App/Views/CapsuleView.xaml.cs`
- Create: `windows/src/Seekinward.App/Views/NotificationBubbleView.xaml`
- Create: `windows/src/Seekinward.App/Views/NotificationBubbleView.xaml.cs`

- [ ] **Step 1: Implement `PixelRobotControl.cs` (exact 16×16 port of macOS `PixelRobotView.swift`)**

```csharp
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Seekinward.SharedProtocol;
using Color = System.Windows.Media.Color;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace Seekinward.App.Views;

public sealed class PixelRobotControl : FrameworkElement
{
    public static readonly DependencyProperty VisualStateProperty = DependencyProperty.Register(
        nameof(VisualState), typeof(AgentVisualState), typeof(PixelRobotControl),
        new FrameworkPropertyMetadata(AgentVisualState.Idle, FrameworkPropertyMetadataOptions.AffectsRender, OnAnimPropertyChanged));

    public static readonly DependencyProperty AccentColorProperty = DependencyProperty.Register(
        nameof(AccentColor), typeof(Color), typeof(PixelRobotControl),
        new FrameworkPropertyMetadata(Color.FromRgb(61, 158, 255), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RobotSizeProperty = DependencyProperty.Register(
        nameof(RobotSize), typeof(double), typeof(PixelRobotControl),
        new FrameworkPropertyMetadata(72.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnreadCountProperty = DependencyProperty.Register(
        nameof(UnreadCount), typeof(int), typeof(PixelRobotControl),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsHoveredProperty = DependencyProperty.Register(
        nameof(IsHovered), typeof(bool), typeof(PixelRobotControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, OnAnimPropertyChanged));

    private readonly DispatcherTimer _timer;
    private int _tick;

    public PixelRobotControl()
    {
        SnapsToDevicePixels = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(750)
        };
        _timer.Tick += (_, _) =>
        {
            _tick++;
            InvalidateVisual();
        };
        Loaded += (_, _) => { UpdateCadence(); _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
    }

    public AgentVisualState VisualState
    {
        get => (AgentVisualState)GetValue(VisualStateProperty);
        set => SetValue(VisualStateProperty, value);
    }

    public Color AccentColor
    {
        get => (Color)GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    public double RobotSize
    {
        get => (double)GetValue(RobotSizeProperty);
        set => SetValue(RobotSizeProperty, value);
    }

    public int UnreadCount
    {
        get => (int)GetValue(UnreadCountProperty);
        set => SetValue(UnreadCountProperty, value);
    }

    public bool IsHovered
    {
        get => (bool)GetValue(IsHoveredProperty);
        set => SetValue(IsHoveredProperty, value);
    }

    private static void OnAnimPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PixelRobotControl ctrl)
        {
            ctrl.UpdateCadence();
        }
    }

    private void UpdateCadence()
    {
        var ms = (VisualState == AgentVisualState.Idle && !IsHovered) ? 750 : 160;
        var desired = TimeSpan.FromMilliseconds(ms);
        if (_timer.Interval != desired)
        {
            _timer.Interval = desired;
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(RobotSize, RobotSize);

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth > 0 ? ActualWidth : RobotSize;
        var height = ActualHeight > 0 ? ActualHeight : RobotSize;
        const int grid = 16;
        var cell = Math.Max(1.0, Math.Floor(Math.Min(width, height) / grid));
        var originX = Math.Floor((width - cell * grid) / 2.0);
        var originY = Math.Floor((height - cell * grid) / 2.0);

        var tick = _tick;
        var state = VisualState;

        var bobPixels = state switch
        {
            AgentVisualState.Idle => (tick % 6 is 0 or 1) ? -0.35 : 0.0,
            AgentVisualState.Thinking => Math.Sin(tick * 0.65) > 0 ? -0.5 : 0.0,
            AgentVisualState.Working => (tick % 2 == 0) ? -0.4 : 0.2,
            AgentVisualState.Waiting => Math.Sin(tick * 0.5) * 0.45,
            AgentVisualState.Done => new[] { 0.0, -1.2, -1.8, -1.0, 0.0, -0.5 }[tick % 6],
            _ => 0.0
        };

        var shakePixels = (state == AgentVisualState.Error && tick % 4 < 2)
            ? (tick % 2 == 0 ? -0.45 : 0.45)
            : 0.0;

        void Px(int x, int y, Color color, int w = 1, int h = 1)
        {
            var rect = new Rect(
                originX + (x + shakePixels) * cell,
                originY + (y + bobPixels) * cell,
                w * cell + 0.35,
                h * cell + 0.35);
            dc.DrawRectangle(new SolidColorBrush(color), null, rect);
        }

        static Color WithAlpha(Color c, double opacity) =>
            Color.FromArgb((byte)Math.Clamp(opacity * 255, 0, 255), c.R, c.G, c.B);

        var outline = Color.FromRgb(28, 33, 46);
        var bodyLight = Color.FromRgb(230, 240, 252);
        var bodyMid = Color.FromRgb(194, 212, 237);
        var bodyShade = Color.FromRgb(143, 163, 199);
        var visorBg = Color.FromRgb(26, 36, 56);
        var visorRim = Color.FromRgb(56, 71, 102);

        var glowColor = state switch
        {
            AgentVisualState.Error => Color.FromRgb(255, 77, 77),
            AgentVisualState.Waiting => Color.FromRgb(255, 199, 51),
            AgentVisualState.Done => Color.FromRgb(56, 235, 148),
            _ => AccentColor
        };

        // Ground shadow (does not bob)
        dc.DrawEllipse(
            new SolidColorBrush(Color.FromArgb(56, 0, 0, 0)),
            null,
            new Point(originX + 8.0 * cell, originY + 15.3 * cell),
            4.5 * cell,
            0.5 * cell);

        // Antenna
        var antennaPulse = state is AgentVisualState.Thinking or AgentVisualState.Working or AgentVisualState.Done or AgentVisualState.Waiting
            ? (tick % 4 < 2)
            : (tick % 10 == 0);
        Px(7, 2, outline, 2, 1);
        Px(7, 1, antennaPulse ? glowColor : WithAlpha(glowColor, 0.55), 2, 1);
        if (antennaPulse)
        {
            Px(6, 1, WithAlpha(glowColor, 0.28));
            Px(9, 1, WithAlpha(glowColor, 0.28));
            Px(7, 0, WithAlpha(glowColor, 0.28), 2, 1);
        }

        // Head outline
        Px(3, 3, outline, 10, 1);
        Px(2, 4, outline, 1, 6);
        Px(13, 4, outline, 1, 6);
        Px(3, 10, outline, 10, 1);

        // Side ear pods
        Px(1, 6, outline, 1, 2);
        Px(14, 6, outline, 1, 2);
        Px(2, 6, WithAlpha(glowColor, 0.85), 1, 2);
        Px(13, 6, WithAlpha(glowColor, 0.85), 1, 2);

        // Head fill
        Px(3, 4, bodyLight, 10, 1);
        Px(3, 5, bodyMid, 10, 4);
        Px(3, 9, bodyShade, 10, 1);

        // Visor
        Px(4, 5, visorRim, 8, 4);
        Px(4, 5, visorBg, 8, 3);
        Px(5, 8, visorBg, 6, 1);

        // Eyes & expressions
        switch (state)
        {
            case AgentVisualState.Idle:
                if (tick % 11 == 0)
                {
                    Px(5, 6, glowColor, 2, 1);
                    Px(9, 6, glowColor, 2, 1);
                }
                else
                {
                    Px(5, 5, glowColor, 2, 2);
                    Px(9, 5, glowColor, 2, 2);
                    Px(5, 5, Colors.White);
                    Px(9, 5, Colors.White);
                }
                Px(7, 8, WithAlpha(glowColor, 0.65), 2, 1);
                break;

            case AgentVisualState.Thinking:
            {
                var shift = new[] { 0, 1, 1, 0, -1, -1 }[tick % 6];
                Px(Math.Clamp(5 + shift, 4, 6), 6, glowColor, 2, 1);
                Px(Math.Clamp(9 + shift, 8, 10), 6, glowColor, 2, 1);
                Px(6 + (tick % 4), 8, Colors.White);
                break;
            }

            case AgentVisualState.Working:
                Px(5, 6, glowColor, 2, 1);
                Px(9, 6, glowColor, 2, 1);
                Px(4 + (tick % 7), 7, WithAlpha(Colors.White, 0.9), 2, 1);
                break;

            case AgentVisualState.Waiting:
                Px(5, 5, glowColor, 2, 2);
                Px(9, 5, glowColor, 2, 2);
                Px(7, 8, glowColor, 2, 1);
                if (tick % 4 < 3)
                {
                    Px(13, 1, glowColor, 2, 1);
                    Px(14, 2, glowColor);
                    Px(13, 3, glowColor);
                    Px(13, 4, glowColor);
                }
                break;

            case AgentVisualState.Done:
            {
                Px(5, 6, glowColor);
                Px(6, 5, glowColor);
                Px(9, 5, glowColor);
                Px(10, 6, glowColor);
                Px(6, 8, glowColor, 4, 1);
                var c = tick % 3;
                Px(1, 2 + c, Color.FromRgb(255, 214, 64));
                Px(14, 1 + (2 - c), Color.FromRgb(89, 217, 255));
                Px(2, 11 - c, Color.FromRgb(255, 115, 166));
                Px(13, 10 + (c % 2), Color.FromRgb(77, 242, 158));
                break;
            }

            case AgentVisualState.Error:
                Px(5, 5, glowColor); Px(6, 6, glowColor); Px(6, 5, glowColor); Px(5, 6, glowColor);
                Px(9, 5, glowColor); Px(10, 6, glowColor); Px(10, 5, glowColor); Px(9, 6, glowColor);
                Px(6, 8, glowColor, 4, 1);
                Px(11 + (tick % 2), Math.Max(0, 2 - (tick % 3)), Color.FromArgb(166, 160, 160, 160), 2, 1);
                break;
        }

        // Body torso
        Px(4, 11, outline, 8, 3);
        Px(5, 11, bodyMid, 6, 2);
        Px(5, 13, bodyShade, 6, 1);

        // Chest core
        Px(7, 11, glowColor, 2, 2);
        Px(7, 11, WithAlpha(Colors.White, 0.75));

        // Arms
        if (state == AgentVisualState.Done)
        {
            Px(3, 10, outline); Px(2, 9, bodyLight);
            Px(12, 10, outline); Px(13, 9, bodyLight);
        }
        else if (state == AgentVisualState.Working)
        {
            var leftUp = (tick % 2 == 0);
            Px(3, leftUp ? 11 : 12, bodyLight);
            Px(12, leftUp ? 12 : 11, bodyLight);
        }
        else
        {
            Px(3, 12, bodyShade);
            Px(12, 12, bodyShade);
        }

        // Feet
        Px(5, 14, outline, 2, 1);
        Px(9, 14, outline, 2, 1);

        // Unread badge
        if (UnreadCount > 0 && RobotSize >= 40)
        {
            var badgeText = UnreadCount > 9 ? "9+" : UnreadCount.ToString();
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var formatted = new FormattedText(
                badgeText,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Windows.FlowDirection.LeftToRight,
                new Typeface(new System.Windows.Media.FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                Math.Max(10, RobotSize * 0.16),
                Brushes.White,
                dpi);
            var bw = Math.Max(18, formatted.Width + 10);
            var bh = Math.Max(16, formatted.Height + 2);
            var bx = width - bw + 2;
            var by = -1;
            var badgeBrush = new SolidColorBrush(state == AgentVisualState.Error ? Color.FromRgb(235, 64, 52) : AccentColor);
            dc.DrawRoundedRectangle(badgeBrush, null, new Rect(bx, by, bw, bh), bh / 2, bh / 2);
            dc.DrawText(formatted, new Point(bx + (bw - formatted.Width) / 2, by + (bh - formatted.Height) / 2));
        }
    }
}
```

- [ ] **Step 2: Implement `CapsuleView.xaml` & `CapsuleView.xaml.cs`**

`windows/src/Seekinward.App/Views/CapsuleView.xaml`:
```xml
<UserControl x:Class="Seekinward.App.Views.CapsuleView"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:views="clr-namespace:Seekinward.App.Views"
             Cursor="Hand">
    <Border x:Name="CapsuleBorder"
            CornerRadius="18"
            MinWidth="188"
            MaxWidth="236"
            Height="36"
            Padding="10,4"
            Background="#D8161B26"
            BorderThickness="1"
            BorderBrush="#33FFFFFF">
        <Border.Effect>
            <DropShadowEffect Color="Black" Opacity="0.4" BlurRadius="12" ShadowDepth="3" Direction="270" />
        </Border.Effect>
        <Grid>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="Auto" />
                <ColumnDefinition Width="Auto" />
                <ColumnDefinition Width="*" />
                <ColumnDefinition Width="Auto" />
            </Grid.ColumnDefinitions>

            <views:PixelRobotControl x:Name="MiniRobot"
                                     Grid.Column="0"
                                     RobotSize="22"
                                     Width="22"
                                     Height="22"
                                     Margin="0,0,7,0"
                                     VerticalAlignment="Center" />

            <Border x:Name="TagPill"
                    Grid.Column="1"
                    CornerRadius="8"
                    Padding="6,1"
                    Margin="0,0,7,0"
                    VerticalAlignment="Center">
                <TextBlock x:Name="TagText"
                           FontFamily="Consolas"
                           FontSize="10"
                           FontWeight="Bold"
                           Text="AGY" />
            </Border>

            <TextBlock x:Name="StatusText"
                       Grid.Column="2"
                       VerticalAlignment="Center"
                       Foreground="#F2FFFFFF"
                       FontFamily="Segoe UI"
                       FontSize="12"
                       FontWeight="Medium"
                       TextTrimming="CharacterEllipsis"
                       Text="待命中" />

            <Grid Grid.Column="3" Margin="8,0,0,0" VerticalAlignment="Center">
                <Border x:Name="UnreadBadge"
                        Visibility="Collapsed"
                        CornerRadius="8"
                        Padding="6,1">
                    <TextBlock x:Name="UnreadBadgeText"
                               Foreground="White"
                               FontSize="10"
                               FontWeight="Bold" />
                </Border>
                <Ellipse x:Name="StatusDot"
                         Width="7"
                         Height="7" />
            </Grid>
        </Grid>
    </Border>
</UserControl>
```

`windows/src/Seekinward.App/Views/CapsuleView.xaml.cs`:
```csharp
using System.Windows;
using System.Windows.Media;
using Seekinward.App.Models;
using Seekinward.SharedProtocol;
using Color = System.Windows.Media.Color;
using UserControl = System.Windows.Controls.UserControl;

namespace Seekinward.App.Views;

public partial class CapsuleView : UserControl
{
    public CapsuleView()
    {
        InitializeComponent();
    }

    public void UpdateView(AgentVisualState state, AgentSource source, string statusText, int unreadCount)
    {
        var (r, g, b) = source.AccentRgb();
        var accent = Color.FromRgb(r, g, b);

        MiniRobot.VisualState = state;
        MiniRobot.AccentColor = accent;
        TagText.Text = source.ShortTag();
        TagText.Foreground = new SolidColorBrush(accent);
        TagPill.Background = new SolidColorBrush(Color.FromArgb(44, r, g, b));
        StatusText.Text = statusText;

        if (unreadCount > 0)
        {
            UnreadBadge.Visibility = Visibility.Visible;
            StatusDot.Visibility = Visibility.Collapsed;
            UnreadBadgeText.Text = unreadCount > 9 ? "9+" : unreadCount.ToString();
            UnreadBadge.Background = new SolidColorBrush(
                state == AgentVisualState.Error ? Color.FromRgb(235, 64, 52) : accent);
        }
        else
        {
            UnreadBadge.Visibility = Visibility.Collapsed;
            StatusDot.Visibility = Visibility.Visible;
            var dotColor = state switch
            {
                AgentVisualState.Idle => Color.FromArgb(128, 160, 170, 185),
                AgentVisualState.Thinking => accent,
                AgentVisualState.Working => Color.FromRgb(45, 212, 235),
                AgentVisualState.Waiting => Color.FromRgb(255, 184, 46),
                AgentVisualState.Done => Color.FromRgb(56, 224, 140),
                AgentVisualState.Error => Color.FromRgb(245, 78, 78),
                _ => accent
            };
            StatusDot.Fill = new SolidColorBrush(dotColor);
        }

        var borderColor = state == AgentVisualState.Error
            ? Color.FromArgb(190, 245, 78, 78)
            : unreadCount > 0
                ? Color.FromArgb(190, r, g, b)
                : Color.FromArgb(52, 255, 255, 255);
        CapsuleBorder.BorderBrush = new SolidColorBrush(borderColor);
        CapsuleBorder.BorderThickness = new Thickness(unreadCount > 0 ? 1.2 : 0.9);
    }
}
```

- [ ] **Step 3: Implement `NotificationBubbleView.xaml` & `NotificationBubbleView.xaml.cs`**

`windows/src/Seekinward.App/Views/NotificationBubbleView.xaml`:
```xml
<UserControl x:Class="Seekinward.App.Views.NotificationBubbleView"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             Width="288"
             Cursor="Hand">
    <Border x:Name="CardBorder"
            CornerRadius="13"
            Padding="10,9"
            Background="#DE161B26"
            BorderThickness="1"
            MouseLeftButtonUp="CardBorder_OnMouseLeftButtonUp">
        <Border.Effect>
            <DropShadowEffect Color="Black" Opacity="0.45" BlurRadius="14" ShadowDepth="4" Direction="270" />
        </Border.Effect>
        <Grid>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="4" />
                <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>

            <Border x:Name="AccentStrip"
                    Grid.Column="0"
                    CornerRadius="2"
                    Margin="0,2,0,2" />

            <StackPanel Grid.Column="1" Margin="9,0,0,0">
                <Grid Margin="0,0,0,4">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="Auto" />
                        <ColumnDefinition Width="Auto" />
                        <ColumnDefinition Width="*" />
                        <ColumnDefinition Width="Auto" />
                    </Grid.ColumnDefinitions>

                    <TextBlock x:Name="StatusGlyph"
                               Grid.Column="0"
                               FontSize="11"
                               FontWeight="Bold"
                               VerticalAlignment="Center"
                               Margin="0,0,5,0" />

                    <Border x:Name="TagPill"
                            Grid.Column="1"
                            CornerRadius="7"
                            Padding="5,1"
                            Margin="0,0,6,0"
                            VerticalAlignment="Center">
                        <TextBlock x:Name="TagText"
                                   FontFamily="Consolas"
                                   FontSize="9.5"
                                   FontWeight="Bold" />
                    </Border>

                    <TextBlock x:Name="TitleText"
                               Grid.Column="2"
                               Foreground="#F5FFFFFF"
                               FontFamily="Segoe UI"
                               FontSize="12"
                               FontWeight="SemiBold"
                               TextTrimming="CharacterEllipsis"
                               VerticalAlignment="Center" />

                    <Button x:Name="CloseButton"
                            Grid.Column="3"
                            Width="18"
                            Height="18"
                            Margin="4,0,0,0"
                            Content="✕"
                            FontSize="9"
                            Foreground="#B8FFFFFF"
                            Background="#16FFFFFF"
                            BorderThickness="0"
                            ToolTip="仅关闭提醒"
                            Click="CloseButton_OnClick" />
                </Grid>

                <TextBlock x:Name="SummaryText"
                           Foreground="#DBFFFFFF"
                           FontFamily="Segoe UI"
                           FontSize="11.5"
                           TextWrapping="Wrap"
                           MaxHeight="34"
                           TextTrimming="CharacterEllipsis"
                           Margin="0,0,0,6" />

                <Grid>
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*" />
                        <ColumnDefinition Width="Auto" />
                    </Grid.ColumnDefinitions>

                    <TextBlock x:Name="MetaText"
                               Grid.Column="0"
                               Foreground="#94FFFFFF"
                               FontFamily="Segoe UI"
                               FontSize="10"
                               TextTrimming="CharacterEllipsis"
                               VerticalAlignment="Center" />

                    <TextBlock x:Name="ActionHint"
                               Grid.Column="1"
                               FontFamily="Segoe UI"
                               FontSize="10"
                               FontWeight="Medium"
                               Text="点击切回 ↗"
                               VerticalAlignment="Center" />
                </Grid>
            </StackPanel>
        </Grid>
    </Border>
</UserControl>
```

`windows/src/Seekinward.App/Views/NotificationBubbleView.xaml.cs`:
```csharp
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Seekinward.App.Models;
using Seekinward.App.State;
using Seekinward.SharedProtocol;
using Color = System.Windows.Media.Color;
using UserControl = System.Windows.Controls.UserControl;

namespace Seekinward.App.Views;

public partial class NotificationBubbleView : UserControl
{
    private AgentNotification? _current;

    public event Action<AgentNotification>? OpenRequested;
    public event Action<AgentNotification>? DismissRequested;

    public NotificationBubbleView()
    {
        InitializeComponent();
    }

    public void Bind(AgentNotification notification)
    {
        _current = notification;
        var (r, g, b) = notification.Source.AccentRgb();
        var accent = notification.Status switch
        {
            AgentVisualState.Error => Color.FromRgb(255, 87, 87),
            AgentVisualState.Waiting => Color.FromRgb(255, 184, 46),
            _ => Color.FromRgb(r, g, b)
        };

        AccentStrip.Background = new SolidColorBrush(accent);
        CardBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(140, accent.R, accent.G, accent.B));

        StatusGlyph.Text = notification.Status switch
        {
            AgentVisualState.Error => "▲",
            AgentVisualState.Waiting => "✋",
            _ => "✓"
        };
        StatusGlyph.Foreground = new SolidColorBrush(accent);

        TagText.Text = notification.Source.ShortTag();
        TagText.Foreground = new SolidColorBrush(accent);
        TagPill.Background = new SolidColorBrush(Color.FromArgb(44, accent.R, accent.G, accent.B));

        TitleText.Text = notification.Title;
        SummaryText.Text = notification.Summary;

        var metaParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(notification.WorkspaceName))
        {
            metaParts.Add($"📁 {notification.WorkspaceName}");
        }
        if (!string.IsNullOrWhiteSpace(notification.FormattedDuration))
        {
            metaParts.Add(notification.FormattedDuration);
        }
        MetaText.Text = string.Join(" · ", metaParts);
        ActionHint.Foreground = new SolidColorBrush(accent);
    }

    private void CardBorder_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_current is not null)
        {
            OpenRequested?.Invoke(_current);
            e.Handled = true;
        }
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (_current is not null)
        {
            DismissRequested?.Invoke(_current);
            e.Handled = true;
        }
    }
}
```

- [ ] **Step 4: Build & test**

Run: `dotnet test windows/Seekinward.sln`
Expected: PASS, 0 compile errors.

- [ ] **Step 5: Commit**

```powershell
git add windows/src/Seekinward.App/Views/PixelRobotControl.cs windows/src/Seekinward.App/Views/CapsuleView.* windows/src/Seekinward.App/Views/NotificationBubbleView.*
git commit -m "feat(windows): 实现 16x16 像素小机器人 Seekinward、悬浮胶囊与常驻气泡视图"
```

---

## Task 8: `FloatingCompanionWindow`, `TrayIconController`, and `App` Entry Point

**Files:**
- Create: `windows/src/Seekinward.App/Views/FloatingCompanionWindow.xaml`
- Create: `windows/src/Seekinward.App/Views/FloatingCompanionWindow.xaml.cs`
- Create: `windows/src/Seekinward.App/Views/TrayIconController.cs`
- Create: `windows/src/Seekinward.App/App.xaml`
- Create: `windows/src/Seekinward.App/App.xaml.cs`

- [ ] **Step 1: Implement `FloatingCompanionWindow.xaml` & `.xaml.cs`**

`windows/src/Seekinward.App/Views/FloatingCompanionWindow.xaml`:
```xml
<Window x:Class="Seekinward.App.Views.FloatingCompanionWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:views="clr-namespace:Seekinward.App.Views"
        Title="AI Agent 桌面伴侣与统一通知小管家 · Seekinward"
        WindowStyle="None"
        AllowsTransparency="True"
        Background="Transparent"
        Topmost="True"
        ShowInTaskbar="False"
        ShowActivated="False"
        ResizeMode="NoResize"
        SizeToContent="Manual"
        MouseEnter="Window_OnMouseEnter"
        MouseLeave="Window_OnMouseLeave">
    <Grid x:Name="RootGrid" Margin="8">
        <StackPanel x:Name="LayoutStack" Orientation="Vertical">
            <ContentControl x:Name="TopOverlayHost" Margin="0,0,0,8" Visibility="Collapsed" />

            <Grid x:Name="CompanionHost"
                  HorizontalAlignment="Right"
                  Background="Transparent"
                  MouseLeftButtonDown="Companion_OnMouseLeftButtonDown"
                  MouseMove="Companion_OnMouseMove"
                  MouseLeftButtonUp="Companion_OnMouseLeftButtonUp"
                  MouseRightButtonUp="Companion_OnMouseRightButtonUp">
                <views:PixelRobotControl x:Name="RobotView"
                                         Visibility="Visible"
                                         Cursor="Hand" />
                <views:CapsuleView x:Name="CapsuleStatus"
                                   Visibility="Collapsed" />

                <Button x:Name="QuickHideButton"
                        Width="20"
                        Height="20"
                        HorizontalAlignment="Left"
                        VerticalAlignment="Top"
                        Margin="-5,-5,0,0"
                        Visibility="Collapsed"
                        Content="—"
                        FontSize="10"
                        FontWeight="Bold"
                        Foreground="#EEFFFFFF"
                        Background="#B810141C"
                        BorderBrush="#44FFFFFF"
                        BorderThickness="1"
                        Click="QuickHideButton_OnClick">
                    <Button.Template>
                        <ControlTemplate TargetType="Button">
                            <Border CornerRadius="10"
                                    Background="{TemplateBinding Background}"
                                    BorderBrush="{TemplateBinding BorderBrush}"
                                    BorderThickness="{TemplateBinding BorderThickness}">
                                <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
                            </Border>
                        </ControlTemplate>
                    </Button.Template>
                </Button>
            </Grid>

            <ContentControl x:Name="BottomOverlayHost" Margin="0,8,0,0" Visibility="Collapsed" />
        </StackPanel>
    </Grid>
</Window>
```

`windows/src/Seekinward.App/Views/FloatingCompanionWindow.xaml.cs`:
```csharp
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Seekinward.App.Models;
using Seekinward.App.Platform;
using Seekinward.App.State;
using Seekinward.SharedProtocol;
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Point = System.Windows.Point;
using Screen = System.Windows.Forms.Screen;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace Seekinward.App.Views;

public partial class FloatingCompanionWindow : Window
{
    private readonly AgentStateStore _store;
    private readonly NotificationBubbleView _bubbleView;
    private readonly Border _liveActivityPill;
    private readonly Ellipse _liveActivityDot;
    private readonly TextBlock _liveActivityText;
    private readonly DispatcherTimer _snapTimer;

    private bool _isMouseDown;
    private bool _isDragging;
    private Point _dragStartScreenDip;
    private double _windowStartLeft;
    private double _windowStartTop;
    private DateTime _lastClickTime = DateTime.MinValue;

    public event Action? HideRequested;

    public FloatingCompanionWindow(AgentStateStore store)
    {
        InitializeComponent();
        _store = store;

        _bubbleView = new NotificationBubbleView();
        _bubbleView.OpenRequested += n => _store.AcknowledgeAndActivate(n);
        _bubbleView.DismissRequested += n => _store.Dismiss(n);

        _liveActivityDot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        _liveActivityText = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.FromArgb(240, 255, 255, 255)),
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 10.5,
            FontWeight = FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var livePanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        livePanel.Children.Add(_liveActivityDot);
        livePanel.Children.Add(_liveActivityText);
        _liveActivityPill = new Border
        {
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(9, 4, 9, 4),
            Background = new SolidColorBrush(Color.FromArgb(208, 22, 27, 38)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
            BorderThickness = new Thickness(0.9),
            Child = livePanel
        };

        _snapTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        _snapTimer.Tick += (_, _) =>
        {
            _snapTimer.Stop();
            PerformMagneticSnap();
        };

        SourceInitialized += OnSourceInitialized;
    }

    public IntPtr WindowHandle => new WindowInteropHelper(this).Handle;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = WindowHandle;
        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOPMOST;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));

        if (HwndSource.FromHwnd(hwnd) is { } source)
        {
            source.AddHook(WndProc);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }

    public void RefreshVisualsAndLayout()
    {
        var state = _store.EffectiveVisualState;
        var source = _store.PrimarySource;
        var (r, g, b) = source.AccentRgb();
        var accent = Color.FromRgb(r, g, b);

        var isPet = _store.DisplayMode == DisplayMode.Pet;
        RobotView.Visibility = isPet ? Visibility.Visible : Visibility.Collapsed;
        CapsuleStatus.Visibility = isPet ? Visibility.Collapsed : Visibility.Visible;

        RobotView.VisualState = state;
        RobotView.AccentColor = accent;
        RobotView.RobotSize = _store.RobotSize.DipSize();
        RobotView.Width = _store.RobotSize.DipSize();
        RobotView.Height = _store.RobotSize.DipSize();
        RobotView.UnreadCount = _store.UnreadNotifications.Count;
        RobotView.IsHovered = _store.IsHovered;

        CapsuleStatus.UpdateView(state, source, _store.CapsuleStatusText, _store.UnreadNotifications.Count);

        var hotKeyHint = _store.HotKeyPreset == HotKeyPreset.Disabled ? "" : $" ({_store.HotKeyPreset.ShortDisplay()})";
        QuickHideButton.ToolTip = $"隐藏小机器人 {BrandNames.RobotName}{hotKeyHint}";
        CompanionHost.ToolTip = isPet
            ? $"小机器人 {BrandNames.RobotName} · 拖拽停靠边缘 · 双击唤起窗口 · 左上角按钮或 {_store.HotKeyPreset.ShortDisplay()} 隐藏"
            : $"{BrandNames.ProjectName} · 拖拽停靠顶部或角落 · 点击唤起窗口";

        var hAlign = _store.AlignLeading ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        CompanionHost.HorizontalAlignment = hAlign;
        TopOverlayHost.HorizontalAlignment = hAlign;
        BottomOverlayHost.HorizontalAlignment = hAlign;
        LayoutStack.VerticalAlignment = _store.BubbleBelow ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        LayoutStack.HorizontalAlignment = hAlign;

        object? overlay = null;
        if (_store.ShouldShowBubbleStack && _store.UnreadNotifications.Count > 0)
        {
            _bubbleView.Bind(_store.UnreadNotifications[0]);
            overlay = _bubbleView;
        }
        else if (isPet && !string.IsNullOrWhiteSpace(_store.LiveActivitySubtitle))
        {
            _liveActivityDot.Fill = new SolidColorBrush(accent);
            _liveActivityText.Text = _store.LiveActivitySubtitle;
            overlay = _liveActivityPill;
        }

        if (_store.BubbleBelow)
        {
            TopOverlayHost.Content = null;
            TopOverlayHost.Visibility = Visibility.Collapsed;
            BottomOverlayHost.Content = overlay;
            BottomOverlayHost.Visibility = overlay is not null ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            BottomOverlayHost.Content = null;
            BottomOverlayHost.Visibility = Visibility.Collapsed;
            TopOverlayHost.Content = overlay;
            TopOverlayHost.Visibility = overlay is not null ? Visibility.Visible : Visibility.Collapsed;
        }

        UpdateSizeKeepingAnchor();
    }

    public void RestoreOrDockDefault()
    {
        UpdateSizeKeepingAnchor();
        var saved = _store.LoadSavedOrigin();
        if (saved is not null && IsRectVisibleOnAnyScreen(new Rect(saved.Value.X, saved.Value.Y, Width, Height)))
        {
            Left = saved.Value.X;
            Top = saved.Value.Y;
            UpdateAlignmentFromPosition();
            RefreshVisualsAndLayout();
        }
        else
        {
            DockTo(DockPreset.BottomRight);
        }
    }

    public void DockTo(DockPreset preset)
    {
        var work = GetCurrentMonitorWorkAreaDip();
        const double margin = 18;
        UpdateSizeKeepingAnchor();

        var (x, y) = preset switch
        {
            DockPreset.BottomRight => (work.Right - Width - margin, work.Bottom - Height - margin),
            DockPreset.BottomLeft => (work.Left + margin, work.Bottom - Height - margin),
            DockPreset.TopRight => (work.Right - Width - margin, work.Top + margin),
            DockPreset.TopLeft => (work.Left + margin, work.Top + margin),
            DockPreset.TopCenter => (work.Left + (work.Width - Width) / 2.0, work.Top + 8),
            _ => (work.Right - Width - margin, work.Bottom - Height - margin)
        };

        Left = x;
        Top = y;
        UpdateAlignmentFromPosition();
        _store.SaveOrigin(Left, Top);
        RefreshVisualsAndLayout();
    }

    public void ApplyVisibility(bool userHidden, bool fullScreenHidden)
    {
        var shouldHide = userHidden || fullScreenHidden;
        if (shouldHide)
        {
            _store.IsHovered = false;
            QuickHideButton.Visibility = Visibility.Collapsed;
            if (IsVisible) Hide();
        }
        else
        {
            RefreshVisualsAndLayout();
            if (!IsVisible) Show();
            Topmost = true;
        }
    }

    private (double Width, double Height) ComputeDesiredSize()
    {
        const double padding = 16;
        double compW, compH;
        if (_store.DisplayMode == DisplayMode.Pet)
        {
            compW = _store.RobotSize.DipSize() + 12;
            compH = _store.RobotSize.DipSize() + 8;
        }
        else
        {
            compW = 224;
            compH = 40;
        }

        if (_store.ShouldShowBubbleStack)
        {
            const double bubbleW = 296;
            const double cardH = 98;
            return (Math.Max(compW, bubbleW) + padding, compH + 10 + cardH + padding);
        }

        if (_store.DisplayMode == DisplayMode.Pet && !string.IsNullOrWhiteSpace(_store.LiveActivitySubtitle))
        {
            return (Math.Max(compW, 188) + padding, compH + 34 + padding);
        }

        return (compW + padding, compH + padding);
    }

    private void UpdateSizeKeepingAnchor()
    {
        var (newW, newH) = ComputeDesiredSize();
        var oldW = double.IsNaN(Width) || Width <= 0 ? newW : Width;
        var oldH = double.IsNaN(Height) || Height <= 0 ? newH : Height;

        var alignRight = !_store.AlignLeading;
        var alignBottom = !_store.BubbleBelow;

        var newLeft = alignRight ? (Left + oldW - newW) : Left;
        var newTop = alignBottom ? (Top + oldH - newH) : Top;

        var work = GetCurrentMonitorWorkAreaDip();
        newLeft = Math.Clamp(newLeft, work.Left + 6, Math.Max(work.Left + 6, work.Right - newW - 6));
        newTop = Math.Clamp(newTop, work.Top + 6, Math.Max(work.Top + 6, work.Bottom - newH - 6));

        Width = newW;
        Height = newH;
        if (!double.IsNaN(Left) && !double.IsNaN(Top))
        {
            Left = newLeft;
            Top = newTop;
        }
    }

    private void PerformMagneticSnap()
    {
        var work = GetCurrentMonitorWorkAreaDip();
        const double threshold = 28;
        const double edgeInset = 14;

        var x = Left;
        var y = Top;
        var centerX = x + Width / 2.0;
        var workMidX = work.Left + work.Width / 2.0;

        var nearTopBand = Math.Abs(y - work.Top) < 36;
        if (nearTopBand && Math.Abs(centerX - workMidX) < 90)
        {
            x = workMidX - Width / 2.0;
            y = work.Top + 8;
        }
        else
        {
            if (Math.Abs(x - work.Left) < threshold) x = work.Left + edgeInset;
            else if (Math.Abs((x + Width) - work.Right) < threshold) x = work.Right - Width - edgeInset;

            if (Math.Abs(y - work.Top) < threshold) y = work.Top + edgeInset;
            else if (Math.Abs((y + Height) - work.Bottom) < threshold) y = work.Bottom - Height - edgeInset;
        }

        x = Math.Clamp(x, work.Left + 6, Math.Max(work.Left + 6, work.Right - Width - 6));
        y = Math.Clamp(y, work.Top + 6, Math.Max(work.Top + 6, work.Bottom - Height - 6));

        Left = x;
        Top = y;
        UpdateAlignmentFromPosition();
        _store.SaveOrigin(Left, Top);
        RefreshVisualsAndLayout();
    }

    private void UpdateAlignmentFromPosition()
    {
        var work = GetCurrentMonitorWorkAreaDip();
        var midX = Left + Width / 2.0;
        var midY = Top + Height / 2.0;
        _store.BubbleBelow = midY < (work.Top + work.Height / 2.0);
        _store.AlignLeading = midX < (work.Left + work.Width / 2.0);
    }

    private Rect GetCurrentMonitorWorkAreaDip()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        var scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

        var px = (int)((double.IsNaN(Left) ? 100 : Left + Width / 2) * scaleX);
        var py = (int)((double.IsNaN(Top) ? 100 : Top + Height / 2) * scaleY);
        var screen = Screen.FromPoint(new System.Drawing.Point(px, py));
        var w = screen.WorkingArea;
        return new Rect(w.Left / scaleX, w.Top / scaleY, w.Width / scaleX, w.Height / scaleY);
    }

    private bool IsRectVisibleOnAnyScreen(Rect dipRect)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        var scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
        var pxRect = new System.Drawing.Rectangle(
            (int)(dipRect.X * scaleX),
            (int)(dipRect.Y * scaleY),
            Math.Max(1, (int)(dipRect.Width * scaleX)),
            Math.Max(1, (int)(dipRect.Height * scaleY)));

        return Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(pxRect));
    }

    private Point GetCursorDip()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var pos = System.Windows.Forms.Cursor.Position;
        return new Point(pos.X / dpi.DpiScaleX, pos.Y / dpi.DpiScaleY);
    }

    private void Window_OnMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _store.IsHovered = true;
        RobotView.IsHovered = true;
        QuickHideButton.Visibility = Visibility.Visible;
    }

    private void Window_OnMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_isDragging) return;
        _store.IsHovered = false;
        RobotView.IsHovered = false;
        QuickHideButton.Visibility = Visibility.Collapsed;
    }

    private void Companion_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (Equals(e.OriginalSource, QuickHideButton)) return;
        _isMouseDown = true;
        _isDragging = false;
        _dragStartScreenDip = GetCursorDip();
        _windowStartLeft = Left;
        _windowStartTop = Top;
        CompanionHost.CaptureMouse();
        e.Handled = true;
    }

    private void Companion_OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isMouseDown) return;
        var current = GetCursorDip();
        var dx = current.X - _dragStartScreenDip.X;
        var dy = current.Y - _dragStartScreenDip.Y;
        if (!_isDragging && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
        {
            _isDragging = true;
        }
        if (_isDragging)
        {
            Left = _windowStartLeft + dx;
            Top = _windowStartTop + dy;
        }
    }

    private void Companion_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isMouseDown) return;
        _isMouseDown = false;
        CompanionHost.ReleaseMouseCapture();

        if (_isDragging)
        {
            _isDragging = false;
            _snapTimer.Stop();
            _snapTimer.Start();
            return;
        }

        var now = DateTime.UtcNow;
        if (_store.DisplayMode == DisplayMode.Capsule)
        {
            _store.ActivatePrimaryOrAntigravity();
        }
        else if ((now - _lastClickTime).TotalMilliseconds <= 380)
        {
            _lastClickTime = DateTime.MinValue;
            _store.ActivatePrimaryOrAntigravity();
        }
        else
        {
            _lastClickTime = now;
        }
    }

    private void Companion_OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu();
        var hk = _store.HotKeyPreset == HotKeyPreset.Disabled ? "" : $" ({_store.HotKeyPreset.ShortDisplay()})";

        var hideItem = new MenuItem { Header = $"隐藏小机器人 {BrandNames.RobotName}{hk}" };
        hideItem.Click += (_, _) => HideRequested?.Invoke();
        menu.Items.Add(hideItem);

        var switchMode = new MenuItem
        {
            Header = _store.DisplayMode == DisplayMode.Pet ? "切换为极简悬浮胶囊" : $"切换为像素小机器人 {BrandNames.RobotName}"
        };
        switchMode.Click += (_, _) => _store.DisplayMode = _store.DisplayMode == DisplayMode.Pet ? DisplayMode.Capsule : DisplayMode.Pet;
        menu.Items.Add(switchMode);

        if (_store.UnreadNotifications.Count > 0)
        {
            var clearItem = new MenuItem { Header = "关闭当前提醒" };
            clearItem.Click += (_, _) => _store.DismissAllUnread();
            menu.Items.Add(clearItem);
        }

        menu.Items.Add(new Separator());

        var dockRoot = new MenuItem { Header = "快速停靠位置" };
        foreach (var preset in Enum.GetValues<DockPreset>())
        {
            var p = preset;
            var item = new MenuItem { Header = p.Label() };
            item.Click += (_, _) => DockTo(p);
            dockRoot.Items.Add(item);
        }
        menu.Items.Add(dockRoot);

        var testRoot = new MenuItem { Header = "模拟测试事件" };
        (string Title, AgentSource Src, AgentVisualState St)[] tests =
        [
            ("模拟 Antigravity 完成", AgentSource.Antigravity, AgentVisualState.Done),
            ("模拟 Antigravity 思考中", AgentSource.Antigravity, AgentVisualState.Thinking),
            ("模拟 Claude 等待审批", AgentSource.Claude, AgentVisualState.Waiting),
            ("模拟 Codex 报错", AgentSource.Codex, AgentVisualState.Error)
        ];
        foreach (var t in tests)
        {
            var item = new MenuItem { Header = t.Title };
            item.Click += (_, _) => _store.TriggerTestEvent(t.Src, t.St);
            testRoot.Items.Add(item);
        }
        menu.Items.Add(testRoot);

        menu.PlacementTarget = CompanionHost;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void QuickHideButton_OnClick(object sender, RoutedEventArgs e)
    {
        HideRequested?.Invoke();
        e.Handled = true;
    }
}
```

- [ ] **Step 2: Implement `TrayIconController.cs`**

```csharp
using System.Drawing;
using System.Windows.Forms;
using Seekinward.App.Models;
using Seekinward.App.Platform;
using Seekinward.App.State;
using Seekinward.SharedProtocol;

namespace Seekinward.App.Views;

public sealed class TrayIconController : IDisposable
{
    private readonly AgentStateStore _store;
    private readonly Action _onToggleVisibility;
    private readonly Action<DockPreset> _onDockPreset;
    private readonly Action<SoundOption> _onPreviewSound;
    private readonly Action _onQuit;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private Icon? _currentIcon;

    public TrayIconController(
        AgentStateStore store,
        Action onToggleVisibility,
        Action<DockPreset> onDockPreset,
        Action<SoundOption> onPreviewSound,
        Action onQuit)
    {
        _store = store;
        _onToggleVisibility = onToggleVisibility;
        _onDockPreset = onDockPreset;
        _onPreviewSound = onPreviewSound;
        _onQuit = onQuit;

        _menu = new ContextMenuStrip();
        _notifyIcon = new NotifyIcon
        {
            Text = BrandNames.TrayTooltip.Length > 63 ? BrandNames.TrayTooltip[..63] : BrandNames.TrayTooltip,
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                _onToggleVisibility();
            }
        };

        RebuildMenu();
    }

    public void RebuildMenu()
    {
        UpdateTrayIcon();
        _menu.Items.Clear();

        var header = new ToolStripMenuItem(BrandNames.ProjectName) { Enabled = false };
        _menu.Items.Add(header);

        var hkSuffix = _store.HotKeyPreset == HotKeyPreset.Disabled ? "" : $" ({_store.HotKeyPreset.ShortDisplay()})";
        var toggleLabel = _store.IsPanelHidden
            ? $"显示小机器人 {BrandNames.RobotName}{hkSuffix}"
            : $"隐藏小机器人 {BrandNames.RobotName}{hkSuffix}";
        _menu.Items.Add(toggleLabel, null, (_, _) => _onToggleVisibility());

        var hiddenHint = _store.IsPanelHidden ? "（已隐藏）" : "";
        _menu.Items.Add(new ToolStripMenuItem($"状态：{_store.CapsuleStatusText}{hiddenHint}") { Enabled = false });

        if (_store.UnreadNotifications.Count > 0)
        {
            _menu.Items.Add("清除当前提醒气泡", null, (_, _) => _store.DismissAllUnread());
        }

        _menu.Items.Add(new ToolStripSeparator());

        _menu.Items.Add(new ToolStripMenuItem("显示形态") { Enabled = false });
        foreach (var mode in Enum.GetValues<DisplayMode>())
        {
            var m = mode;
            var item = new ToolStripMenuItem(m.Label(), null, (_, _) => _store.DisplayMode = m)
            {
                Checked = _store.DisplayMode == m
            };
            _menu.Items.Add(item);
        }

        var sizeRoot = new ToolStripMenuItem("小机器人尺寸");
        foreach (var size in Enum.GetValues<RobotSizePreset>())
        {
            var s = size;
            sizeRoot.DropDownItems.Add(new ToolStripMenuItem(s.Label(), null, (_, _) => _store.RobotSize = s)
            {
                Checked = _store.RobotSize == s
            });
        }
        _menu.Items.Add(sizeRoot);

        var dockRoot = new ToolStripMenuItem("快速停靠位置");
        foreach (var preset in Enum.GetValues<DockPreset>())
        {
            var p = preset;
            dockRoot.DropDownItems.Add(new ToolStripMenuItem(p.Label(), null, (_, _) => _onDockPreset(p)));
        }
        _menu.Items.Add(dockRoot);

        var soundRoot = new ToolStripMenuItem($"提示音效 ({_store.SoundOption.Label()})");
        foreach (var opt in Enum.GetValues<SoundOption>())
        {
            var o = opt;
            soundRoot.DropDownItems.Add(new ToolStripMenuItem(o.Label(), null, (_, _) =>
            {
                _store.SoundOption = o;
                _onPreviewSound(o);
            }) { Checked = _store.SoundOption == o });
        }
        _menu.Items.Add(soundRoot);

        var targetRoot = new ToolStripMenuItem("点击气泡唤起应用");
        foreach (var source in new[] { AgentSource.Antigravity, AgentSource.Claude, AgentSource.Codex })
        {
            var src = source;
            var srcMenu = new ToolStripMenuItem(src.DisplayName());
            var currentTarget = _store.ResolveTargetAppId(src, null);
            foreach (var app in TargetAppOption.CommonOptions)
            {
                var a = app;
                srcMenu.DropDownItems.Add(new ToolStripMenuItem(a.Label, null, (_, _) => _store.SetTargetApp(src, a.AppId))
                {
                    Checked = string.Equals(currentTarget, a.AppId, StringComparison.OrdinalIgnoreCase)
                });
            }
            targetRoot.DropDownItems.Add(srcMenu);
        }
        _menu.Items.Add(targetRoot);

        var conflictTag = _store.HotKeyRegistrationFailed ? " [已被占用]" : "";
        var hotKeyRoot = new ToolStripMenuItem($"隐藏/呼出快捷键 ({_store.HotKeyPreset.ShortDisplay()}){conflictTag}");
        foreach (var hk in Enum.GetValues<HotKeyPreset>())
        {
            var preset = hk;
            hotKeyRoot.DropDownItems.Add(new ToolStripMenuItem(preset.Label(), null, (_, _) => _store.HotKeyPreset = preset)
            {
                Checked = _store.HotKeyPreset == preset
            });
        }
        _menu.Items.Add(hotKeyRoot);

        _menu.Items.Add(new ToolStripMenuItem("隐藏时有新提醒自动现身", null, (_, _) => _store.AutoShowOnAlertWhenHidden = !_store.AutoShowOnAlertWhenHidden)
        {
            Checked = _store.AutoShowOnAlertWhenHidden
        });

        _menu.Items.Add(new ToolStripMenuItem("全屏应用时自动隐藏", null, (_, _) => _store.HideInFullScreen = !_store.HideInFullScreen)
        {
            Checked = _store.HideInFullScreen
        });

        _menu.Items.Add(new ToolStripSeparator());

        var historyRoot = new ToolStripMenuItem("最近通知记录");
        if (_store.RecentHistory.Count == 0)
        {
            historyRoot.DropDownItems.Add(new ToolStripMenuItem("暂无历史记录") { Enabled = false });
        }
        else
        {
            foreach (var entry in _store.RecentHistory.Take(10))
            {
                var e = entry;
                var localTime = e.CreatedAt.ToLocalTime().ToString("HH:mm:ss");
                historyRoot.DropDownItems.Add(new ToolStripMenuItem($"[{e.Source.ShortTag()}] {localTime} · {e.Summary}", null, (_, _) => _store.AcknowledgeAndActivate(e)));
            }
        }
        _menu.Items.Add(historyRoot);

        var testRoot = new ToolStripMenuItem("模拟测试通知");
        (string Title, AgentSource Src, AgentVisualState St)[] testSpecs =
        [
            ("Antigravity · 任务完成", AgentSource.Antigravity, AgentVisualState.Done),
            ("Antigravity · 思考中", AgentSource.Antigravity, AgentVisualState.Thinking),
            ("Antigravity · 执行工具", AgentSource.Antigravity, AgentVisualState.Working),
            ("Claude Code · 等待审批", AgentSource.Claude, AgentVisualState.Waiting),
            ("Codex · 任务出错", AgentSource.Codex, AgentVisualState.Error)
        ];
        foreach (var spec in testSpecs)
        {
            var s = spec;
            testRoot.DropDownItems.Add(new ToolStripMenuItem(s.Title, null, (_, _) => _store.TriggerTestEvent(s.Src, s.St)));
        }
        _menu.Items.Add(testRoot);

        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("退出小管家", null, (_, _) => _onQuit());
    }

    private void UpdateTrayIcon()
    {
        var state = _store.EffectiveVisualState;
        var (r, g, b) = _store.PrimarySource.AccentRgb();
        var glow = state switch
        {
            AgentVisualState.Error => System.Drawing.Color.FromArgb(255, 77, 77),
            AgentVisualState.Waiting => System.Drawing.Color.FromArgb(255, 199, 51),
            AgentVisualState.Done => System.Drawing.Color.FromArgb(56, 235, 148),
            _ => System.Drawing.Color.FromArgb(r, g, b)
        };

        using var bmp = new Bitmap(16, 16);
        using (var gfx = Graphics.FromImage(bmp))
        {
            gfx.Clear(System.Drawing.Color.Transparent);
            using var outline = new SolidBrush(System.Drawing.Color.FromArgb(28, 33, 46));
            using var body = new SolidBrush(_store.IsPanelHidden ? System.Drawing.Color.FromArgb(140, 150, 168) : System.Drawing.Color.FromArgb(215, 228, 245));
            using var visor = new SolidBrush(System.Drawing.Color.FromArgb(26, 36, 56));
            using var glowBrush = new SolidBrush(glow);

            gfx.FillRectangle(glowBrush, 7, 1, 2, 2);
            gfx.FillRectangle(outline, 2, 3, 12, 9);
            gfx.FillRectangle(body, 3, 4, 10, 7);
            gfx.FillRectangle(visor, 4, 5, 8, 4);
            gfx.FillRectangle(glowBrush, 5, 6, 2, 2);
            gfx.FillRectangle(glowBrush, 9, 6, 2, 2);
            gfx.FillRectangle(outline, 4, 12, 8, 3);
            gfx.FillRectangle(glowBrush, 7, 12, 2, 2);

            if (_store.UnreadNotifications.Count > 0)
            {
                using var badgeBrush = new SolidBrush(System.Drawing.Color.FromArgb(245, 72, 66));
                gfx.FillEllipse(badgeBrush, 10, 0, 6, 6);
            }
        }

        var hIcon = bmp.GetHicon();
        try
        {
            var nextIcon = (Icon)Icon.FromHandle(hIcon).Clone();
            _notifyIcon.Icon = nextIcon;
            _currentIcon?.Dispose();
            _currentIcon = nextIcon;
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _currentIcon?.Dispose();
    }
}
```

- [ ] **Step 3: Implement `App.xaml` & `App.xaml.cs`**

`windows/src/Seekinward.App/App.xaml`:
```xml
<Application x:Class="Seekinward.App.App"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             ShutdownMode="OnExplicitShutdown">
</Application>
```

`windows/src/Seekinward.App/App.xaml.cs`:
```csharp
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Seekinward.App.Platform;
using Seekinward.App.State;
using Seekinward.App.Views;
using Seekinward.SharedProtocol;
using Application = System.Windows.Application;

namespace Seekinward.App;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\Seekinward.DesktopCompanion.SingleInstance";
    private Mutex? _singleInstanceMutex;
    private ForegroundMonitor? _foregroundMonitor;
    private GlobalHotKeyManager? _hotKeyManager;
    private SoundPlayerService? _soundPlayer;
    private AgentStateStore? _store;
    private PipeServer? _pipeServer;
    private FloatingCompanionWindow? _window;
    private TrayIconController? _tray;
    private DispatcherTimer? _housekeepingTimer;
    private bool _fullScreenHidden;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            // Ask running instance to unhide and exit gracefully.
            PipeClient.TrySend(new AgentEvent
            {
                Source = AgentSource.Custom,
                SessionId = "single-instance-wake",
                Event = AgentEventKind.Ping,
                Status = AgentVisualState.Idle
            }, timeoutMs: 150);
            Shutdown(0);
            return;
        }

        _soundPlayer = new SoundPlayerService();
        _foregroundMonitor = new ForegroundMonitor(() => _window?.WindowHandle ?? IntPtr.Zero);
        var activator = new WindowActivator();
        var prefs = new PreferencesRepository();

        _store = new AgentStateStore(_foregroundMonitor, activator, _soundPlayer, prefs);
        _window = new FloatingCompanionWindow(_store);
        _window.HideRequested += () => SetUserHidden(true);

        _tray = new TrayIconController(
            store: _store,
            onToggleVisibility: () => SetUserHidden(!_store.IsPanelHidden),
            onDockPreset: preset => _window.DockTo(preset),
            onPreviewSound: opt => _soundPlayer.Play(opt),
            onQuit: () => Shutdown(0));

        _store.OnStateChanged += () => Dispatcher.BeginInvoke(() => _window?.RefreshVisualsAndLayout());
        _store.OnMenuNeedsUpdate += () => Dispatcher.BeginInvoke(() => _tray?.RebuildMenu());
        _store.OnAutoShowRequested += () => Dispatcher.BeginInvoke(() => SetUserHidden(false));
        _store.OnFullScreenBehaviorChanged += hide => Dispatcher.BeginInvoke(() =>
        {
            _fullScreenHidden = hide && (_foregroundMonitor?.IsForegroundFullScreen() ?? false);
            _window?.ApplyVisibility(_store.IsPanelHidden, _fullScreenHidden);
        });
        _store.OnHotKeyPresetChanged += preset => Dispatcher.BeginInvoke(() => ApplyHotKey(preset));

        _foregroundMonitor.ForegroundAppChanged += appId =>
            Dispatcher.BeginInvoke(() => _store?.HandleActivatedApplication(appId));
        _foregroundMonitor.FullScreenStateChanged += isFullScreen =>
            Dispatcher.BeginInvoke(() =>
            {
                if (_store is null || _window is null) return;
                _fullScreenHidden = _store.HideInFullScreen && isFullScreen;
                _window.ApplyVisibility(_store.IsPanelHidden, _fullScreenHidden);
            });
        _foregroundMonitor.Start();

        _window.SourceInitialized += (_, _) =>
        {
            if (HwndSource.FromHwnd(_window.WindowHandle) is { } source)
            {
                _hotKeyManager = new GlobalHotKeyManager();
                _hotKeyManager.HotKeyPressed += () => Dispatcher.BeginInvoke(() => SetUserHidden(!_store.IsPanelHidden));
                _hotKeyManager.Attach(source);
                ApplyHotKey(_store.HotKeyPreset);
            }
        };

        _pipeServer = new PipeServer(SeekinwardPaths.DefaultPipeName, ev =>
            Dispatcher.BeginInvoke(() => _store?.HandleIncomingEvent(ev)));
        _pipeServer.Start();

        _housekeepingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _housekeepingTimer.Tick += (_, _) =>
        {
            _store?.ExpireStaleActiveSessions();
            _foregroundMonitor?.PollFullScreenChange();
        };
        _housekeepingTimer.Start();

        _window.RestoreOrDockDefault();
        _window.Show();
        _tray.RebuildMenu();
    }

    private void ApplyHotKey(Models.HotKeyPreset preset)
    {
        if (_hotKeyManager is null || _store is null) return;
        _hotKeyManager.Register(preset);
        _store.HotKeyRegistrationFailed = _hotKeyManager.LastRegistrationFailed;
        _tray?.RebuildMenu();
    }

    private void SetUserHidden(bool hidden)
    {
        if (_store is null || _window is null) return;
        _store.IsPanelHidden = hidden;
        _window.ApplyVisibility(hidden, _fullScreenHidden);
        _tray?.RebuildMenu();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _housekeepingTimer?.Stop();
        _foregroundMonitor?.Dispose();
        _hotKeyManager?.Dispose();
        _tray?.Dispose();
        if (_pipeServer is not null)
        {
            _pipeServer.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
```

- [ ] **Step 4: Run full build & tests**

Run: `dotnet test windows/Seekinward.sln`
Expected: PASS, 0 warnings/errors.

- [ ] **Step 5: Commit**

```powershell
git add windows/src/Seekinward.App/Views/FloatingCompanionWindow.* windows/src/Seekinward.App/Views/TrayIconController.cs windows/src/Seekinward.App/App.xaml windows/src/Seekinward.App/App.xaml.cs
git commit -m "feat(windows): 实现无焦点透明置顶悬浮窗、多屏磁吸停靠、系统托盘与单实例入口"
```

---

## Task 9: Windows Build, Hook Installer, and Startup Scripts (`windows/scripts/`)

**Files:**
- Create: `windows/scripts/build-app.ps1`
- Create: `windows/scripts/install-hooks.ps1`
- Create: `windows/scripts/install-startup.ps1`

- [ ] **Step 1: Create `windows/scripts/build-app.ps1`**

```powershell
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Seekinward')
)

$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$winRoot = Split-Path -Parent $scriptDir
$appProj = Join-Path $winRoot 'src\Seekinward.App\Seekinward.App.csproj'
$hookProj = Join-Path $winRoot 'src\Seekinward.Hook\Seekinward.Hook.csproj'

Write-Host "==> Publishing Seekinward (AI Agent 桌面伴侣与统一通知小管家) to $InstallDir ..."
New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null

# Stop existing running instance cleanly before replacing binaries
Get-Process -Name 'Seekinward' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

dotnet publish $appProj -c Release -o $InstallDir --nologo
if ($LASTEXITCODE -ne 0) { throw "Seekinward.App publish failed with exit code $LASTEXITCODE" }

dotnet publish $hookProj -c Release -o $InstallDir --nologo
if ($LASTEXITCODE -ne 0) { throw "Seekinward.Hook publish failed with exit code $LASTEXITCODE" }

$appExe = Join-Path $InstallDir 'Seekinward.exe'
$hookExe = Join-Path $InstallDir 'seekinward-hook.exe'
if (-not (Test-Path $appExe) -or -not (Test-Path $hookExe)) {
    throw "Expected binaries not found in $InstallDir"
}

Write-Host "==> Done!"
Write-Host "App:  $appExe"
Write-Host "Hook: $hookExe"
```

- [ ] **Step 2: Create `windows/scripts/install-hooks.ps1`**

```powershell
[CmdletBinding()]
param(
    [switch]$All,
    [switch]$Antigravity,
    [switch]$Claude,
    [switch]$Codex,
    [string]$HookExe = (Join-Path $env:LOCALAPPDATA 'Seekinward\seekinward-hook.exe')
)

$ErrorActionPreference = 'Stop'

if (-not $All -and -not $Antigravity -and -not $Claude -and -not $Codex) {
    $Antigravity = $true
}
if ($All) {
    $Antigravity = $true
    $Claude = $true
    $Codex = $true
}

if (-not (Test-Path $HookExe)) {
    throw "Hook binary not found at $HookExe. Run .\windows\scripts\build-app.ps1 first."
}

$ts = Get-Date -Format 'yyyyMMdd-HHmmss'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Backup-ConfigFile([string]$Path) {
    if (Test-Path $Path) {
        $bak = "$Path.bak-$ts"
        Copy-Item -LiteralPath $Path -Destination $bak -Force
        Write-Host "  Backed up $Path -> $bak"
    }
}

function Read-JsonObject([string]$Path) {
    if (-not (Test-Path $Path)) { return @{} }
    $raw = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    if ([string]::IsNullOrWhiteSpace($raw)) { return @{} }
    $obj = $raw | ConvertFrom-Json
    return Convert-PsObjectToHashtable $obj
}

function Convert-PsObjectToHashtable($InputObject) {
    if ($null -eq $InputObject) { return $null }
    if ($InputObject -is [System.Collections.IDictionary]) { return $InputObject }
    if ($InputObject -is [pscustomobject]) {
        $ht = [ordered]@{}
        foreach ($prop in $InputObject.PSObject.Properties) {
            $ht[$prop.Name] = Convert-PsObjectToHashtable $prop.Value
        }
        return $ht
    }
    if ($InputObject -is [System.Collections.IEnumerable] -and -not ($InputObject -is [string])) {
        $list = New-Object System.Collections.ArrayList
        foreach ($item in $InputObject) {
            [void]$list.Add((Convert-PsObjectToHashtable $item))
        }
        return ,$list.ToArray()
    }
    return $InputObject
}

function Write-JsonFile([string]$Path, $Data) {
    $parent = Split-Path -Parent $Path
    if (-not (Test-Path $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
    $json = ($Data | ConvertTo-Json -Depth 16) + "`n"
    [System.IO.File]::WriteAllText($Path, $json, $utf8NoBom)
}

function Has-SeekinwardMarker($Entry) {
    if ($null -eq $Entry -or -not ($Entry -is [System.Collections.IDictionary])) { return $false }
    if (-not $Entry.Contains('hooks')) { return $false }
    foreach ($h in $Entry['hooks']) {
        if ($h -is [System.Collections.IDictionary] -and $h.Contains('command')) {
            $cmd = [string]$h['command']
            if ($cmd -match 'seekinward-hook|agentbuddy-hook') { return $true }
        }
    }
    return $false
}

# 1. Antigravity (%USERPROFILE%\.gemini\config\hooks.json) — deliberately omits PreToolUse
if ($Antigravity) {
    $agyPath = Join-Path $env:USERPROFILE '.gemini\config\hooks.json'
    Write-Host "==> Configuring Antigravity hooks at $agyPath"
    Backup-ConfigFile $agyPath
    $data = Read-JsonObject $agyPath
    if ($data.Contains('agentbuddy')) { $data.Remove('agentbuddy') }
    $cmdBase = "`"$HookExe`" --source antigravity"
    $data['seekinward'] = [ordered]@{
        enabled = $true
        SessionStart = @([ordered]@{ type = 'command'; command = "$cmdBase --event SessionStart"; timeout = 5 })
        PreInvocation = @([ordered]@{ type = 'command'; command = "$cmdBase --event PreInvocation"; timeout = 5 })
        PostToolUse = @([ordered]@{
            matcher = '*'
            hooks = @([ordered]@{ type = 'command'; command = "$cmdBase --event PostToolUse"; timeout = 5 })
        })
        Stop = @([ordered]@{ type = 'command'; command = "$cmdBase --event Stop"; timeout = 5 })
    }
    Write-JsonFile $agyPath $data
    Write-Host "  Installed 'seekinward' hook group for Antigravity."
}

# 2. Claude Code (%USERPROFILE%\.claude\settings.json)
if ($Claude) {
    $claudePath = Join-Path $env:USERPROFILE '.claude\settings.json'
    Write-Host "==> Configuring Claude Code hooks at $claudePath"
    Backup-ConfigFile $claudePath
    $data = Read-JsonObject $claudePath
    if (-not $data.Contains('hooks') -or -not ($data['hooks'] -is [System.Collections.IDictionary])) {
        $data['hooks'] = [ordered]@{}
    }
    $hooks = $data['hooks']

    foreach ($spec in @(
        @{ Name = 'UserPromptSubmit'; Matcher = $false },
        @{ Name = 'PostToolUse'; Matcher = $true },
        @{ Name = 'Notification'; Matcher = $false },
        @{ Name = 'Stop'; Matcher = $false }
    )) {
        $evName = $spec.Name
        $existing = @()
        if ($hooks.Contains($evName) -and $null -ne $hooks[$evName]) {
            $existing = @($hooks[$evName] | Where-Object { -not (Has-SeekinwardMarker $_) })
        }
        $entry = [ordered]@{
            hooks = @([ordered]@{
                type = 'command'
                command = "`"$HookExe`" --source claude --event $evName"
                timeout = 5
            })
        }
        if ($spec.Matcher) { $entry['matcher'] = '*' }
        $hooks[$evName] = @($existing) + @($entry)
    }

    Write-JsonFile $claudePath $data
    Write-Host "  Merged Seekinward hooks into Claude Code settings.json."
}

# 3. Codex (%USERPROFILE%\.codex\hooks.json)
if ($Codex) {
    $codexPath = Join-Path $env:USERPROFILE '.codex\hooks.json'
    Write-Host "==> Configuring Codex hooks at $codexPath"
    Backup-ConfigFile $codexPath
    $data = Read-JsonObject $codexPath
    if (-not $data.Contains('hooks') -or -not ($data['hooks'] -is [System.Collections.IDictionary])) {
        $data['hooks'] = [ordered]@{}
    }
    $hooks = $data['hooks']
    $existing = @()
    if ($hooks.Contains('Stop') -and $null -ne $hooks['Stop']) {
        $existing = @($hooks['Stop'] | Where-Object { -not (Has-SeekinwardMarker $_) })
    }
    $entry = [ordered]@{
        hooks = @([ordered]@{
            type = 'command'
            command = "`"$HookExe`" --source codex --event Stop"
            statusMessage = 'Notifying Seekinward'
        })
    }
    $hooks['Stop'] = @($existing) + @($entry)
    Write-JsonFile $codexPath $data
    Write-Host "  Merged Seekinward hooks into Codex hooks.json."
    Write-Host "  Note: ensure [features] codex_hooks = true is enabled in %USERPROFILE%\.codex\config.toml if using Codex CLI hooks."
}
```

- [ ] **Step 3: Create `windows/scripts/install-startup.ps1`**

```powershell
[CmdletBinding()]
param(
    [switch]$Uninstall,
    [string]$AppExe = (Join-Path $env:LOCALAPPDATA 'Seekinward\Seekinward.exe')
)

$ErrorActionPreference = 'Stop'
$runKeyPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$valueName = 'Seekinward'

if ($Uninstall) {
    if (Test-Path $runKeyPath) {
        Remove-ItemProperty -Path $runKeyPath -Name $valueName -ErrorAction SilentlyContinue
    }
    Write-Host "Removed Windows startup entry '$valueName'."
    exit 0
}

if (-not (Test-Path $AppExe)) {
    throw "App executable not found at $AppExe. Run .\windows\scripts\build-app.ps1 first."
}

if (-not (Test-Path $runKeyPath)) {
    New-Item -Path $runKeyPath -Force | Out-Null
}
Set-ItemProperty -Path $runKeyPath -Name $valueName -Value "`"$AppExe`""
Write-Host "Registered Windows startup entry '$valueName' -> `"$AppExe`""
```

- [ ] **Step 4: Syntax-check PowerShell scripts & commit**

Run:
```powershell
foreach ($s in Get-ChildItem 'windows/scripts/*.ps1') {
  $errors = $null
  [System.Management.Automation.Language.Parser]::ParseFile($s.FullName, [ref]$null, [ref]$errors) | Out-Null
  if ($errors.Count -gt 0) { throw "Syntax error in $($s.Name): $($errors -join '; ')" }
  Write-Host "OK: $($s.Name)"
}
```
Expected: `OK` for all 3 scripts.

Commit:
```powershell
git add windows/scripts
git commit -m "feat(windows): 添加构建发布、三端 Hook 幂等安装与登录自启脚本"
```

---

## Task 10: Naming Alignment (macOS Display Copy + Dual-Platform `README.md`), E2E Verification, and GitHub Push

**Files:**
- Modify: `Sources/SeekinwardApp/AppDelegate.swift`
- Modify: `Sources/SeekinwardApp/Views/CompanionRootView.swift`
- Modify: `Sources/SeekinwardApp/State/AgentStateStore.swift`
- Modify: `README.md`

- [ ] **Step 1: Update macOS display strings cleanly (zero changes to paths/bundle IDs/UserDefaults keys)**

In `Sources/SeekinwardApp/AppDelegate.swift`:
- Line 198: `accessibilityDescription: "AI Agent 桌面伴侣与统一通知小管家 · Seekinward"`
- Top of `rebuildMenu()`: add disabled header item `"AI Agent 桌面伴侣与统一通知小管家"`, change toggle title to `"显示小机器人 Seekinward\(hotkeySuffix)"` / `"隐藏小机器人 Seekinward\(hotkeySuffix)"`, and quit item title to `"退出小管家"`.

In `Sources/SeekinwardApp/Views/CompanionRootView.swift`:
- `hideMenuTitle`: `"隐藏小机器人 Seekinward"` / `"隐藏小机器人 Seekinward (\(store.hotKeyPreset.shortDisplay))"`.

In `Sources/SeekinwardApp/State/AgentStateStore.swift`:
- `triggerTestEvent` `.done` summary: `"小机器人 Seekinward 已完成原生桌面通知验证，点击气泡直接回到窗口"`.

- [ ] **Step 2: Update `README.md` for project name `AI Agent 桌面伴侣与统一通知小管家` (mascot `Seekinward`) and dual-platform instructions**

Rewrite `README.md` clearly documenting:
- Title: `# AI Agent 桌面伴侣与统一通知小管家`
- Intro: 跨平台原生桌面应用（macOS Swift + SwiftUI / Windows .NET 8 WPF），内置 16×16 像素小机器人 **Seekinward**，统一接收并管理 **Antigravity、Claude Code、Codex** 的任务状态与通知。
- Core features section (aligned for macOS & Windows)
- macOS quickstart (`swift run SeekinwardTests`, `./scripts/build-app.sh`, `./scripts/install-hooks.sh --all`, `open ~/Applications/Seekinward.app`, `./scripts/install-launchagent.sh`)
- Windows quickstart (`dotnet test windows/Seekinward.sln`, `.\windows\scripts\build-app.ps1`, `.\windows\scripts\install-hooks.ps1 -All`, launching `%LOCALAPPDATA%\Seekinward\Seekinward.exe`, `.\windows\scripts\install-startup.ps1`)
- Quick test commands for both macOS & Windows

- [ ] **Step 3: Run full verification suite (verification-before-completion)**

Run:
1. `dotnet test windows/Seekinward.sln -v normal` — verify every single unit test passes.
2. `.\windows\scripts\build-app.ps1` — verify Release binaries publish cleanly to `%LOCALAPPDATA%\Seekinward\`.
3. Launch `%LOCALAPPDATA%\Seekinward\Seekinward.exe`, test `%LOCALAPPDATA%\Seekinward\seekinward-hook.exe --source antigravity --test done --summary "Windows 增量版联调通过！"`, verify stdout is strictly `{}` and exit code is `0`, verify single-instance second launch exits `0` without spawning duplicate process.
4. Review `git status` and `git diff` on macOS Swift files to confirm syntax integrity and zero breaking changes.

- [ ] **Step 4: Commit, push to GitHub, and update repository description**

```powershell
git add Sources/ README.md
git commit -m "docs: 统一项目名称为 AI Agent 桌面伴侣与统一通知小管家并补充 Windows 指南"
git push origin main
gh repo edit Gooddaybro/Seekinward --description "AI Agent 桌面伴侣与统一通知小管家（内置像素小机器人 Seekinward），原生支持 macOS & Windows，适配 Antigravity / Claude Code / Codex"
```
