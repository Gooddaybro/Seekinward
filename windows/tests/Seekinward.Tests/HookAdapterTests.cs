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

    [Fact]
    public void CustomPayload_AndHelpers_WorkAcrossEdgeCases()
    {
        const string json = """{"status":"working","sessionId":"c-1","title":"Build","summary":"line1\r\n  line2\tline3","toolName":"edit_file","workspaceName":"Demo","targetBundleId":"Code"}""";
        var ev = HookAdapter.Parse(AgentSource.Custom, payloadBytes: Encoding.UTF8.GetBytes(json));

        Assert.NotNull(ev);
        Assert.Equal(AgentEventKind.ToolUse, ev.Event);
        Assert.Equal(AgentVisualState.Working, ev.Status);
        Assert.Equal("line1 line2 line3", ev.Summary);
        Assert.Equal("code", ev.TargetBundleId);

        Assert.Equal("Seekinward", HookAdapter.ExtractWorkspaceName(@"D:\git\Seekinward\"));
        Assert.Equal("Seekinward", HookAdapter.ExtractWorkspaceName("/Users/dev/Seekinward/"));
        Assert.Null(HookAdapter.ExtractWorkspaceName(@"\\\"));
        Assert.Equal("abcde…", HookAdapter.SummarizeText("abcdefghij", maxLength: 6));
        Assert.Equal("…", HookAdapter.SummarizeText("abcdefghij", maxLength: 1));
        Assert.Equal(string.Empty, HookAdapter.SummarizeText("abcdefghij", maxLength: 0));
    }

    [Fact]
    public void FriendlyToolName_AndAdditionalBranches_MapCleanly()
    {
        Assert.Equal("运行终端命令", HookAdapter.FriendlyToolName("powershell_exec"));
        Assert.Equal("修改代码文件", HookAdapter.FriendlyToolName("write_to_file"));
        Assert.Equal("阅读与检索代码", HookAdapter.FriendlyToolName("grep_search"));
        Assert.Equal("检索网页信息", HookAdapter.FriendlyToolName("web_search"));
        Assert.Equal("custom_mcp", HookAdapter.FriendlyToolName("custom_mcp"));

        var claudeOtherNotif = HookAdapter.Parse(
            AgentSource.Claude,
            eventHint: "Notification",
            payloadBytes: Encoding.UTF8.GetBytes("""{"session_id":"c-n","type":"idle_prompt"}"""));
        Assert.NotNull(claudeOtherNotif);
        Assert.Equal("Claude Code 需要你的关注", claudeOtherNotif.Title);
        Assert.Equal(AgentVisualState.Waiting, claudeOtherNotif.Status);

        var codexError = HookAdapter.Parse(
            AgentSource.Codex,
            payloadBytes: Encoding.UTF8.GetBytes("""{"type":"turn_failed","last_assistant_message":"boom"}"""));
        Assert.NotNull(codexError);
        Assert.Equal(AgentVisualState.Error, codexError.Status);
        Assert.Equal("boom", codexError.Summary);

        var agyToolErr = HookAdapter.Parse(
            AgentSource.Antigravity,
            payloadBytes: Encoding.UTF8.GetBytes("""{"hookEventName":"PostToolUse","toolCall":{"name":"edit_file"},"error":"permission denied"}"""));
        Assert.NotNull(agyToolErr);
        Assert.Equal(AgentVisualState.Working, agyToolErr.Status);
        Assert.Contains("修改代码文件 失败：permission denied", agyToolErr.Summary);
    }
}
