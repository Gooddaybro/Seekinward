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
        Assert.Equal("协调子代理", HookAdapter.FriendlyToolName("invoke_subagent"));
        Assert.Equal("custom_mcp", HookAdapter.FriendlyToolName("custom_mcp"));
    }

    [Fact]
    public void Antigravity_AllLifecycleBranches_MapCleanly()
    {
        var sessionStart = HookAdapter.Parse(
            AgentSource.Antigravity,
            payloadBytes: Encoding.UTF8.GetBytes("""{"conversationId":"c-start","hookEventName":"SessionStart","cwd":"D:\\repo\\Seekinward"}"""));
        Assert.NotNull(sessionStart);
        Assert.Equal(AgentEventKind.SessionStart, sessionStart.Event);
        Assert.Equal(AgentVisualState.Thinking, sessionStart.Status);
        Assert.Equal("Antigravity 已启动", sessionStart.Title);
        Assert.Equal("工作区：Seekinward", sessionStart.Summary);

        var preInvocation = HookAdapter.Parse(
            AgentSource.Antigravity,
            payloadBytes: Encoding.UTF8.GetBytes("""{"conversationId":"c-pre","hookEventName":"PreInvocation","lastUserInput":"Check build"}"""));
        Assert.NotNull(preInvocation);
        Assert.Equal(AgentEventKind.Thinking, preInvocation.Event);
        Assert.Equal(AgentVisualState.Thinking, preInvocation.Status);
        Assert.Equal("Antigravity 思考中", preInvocation.Title);
        Assert.Equal("Check build", preInvocation.Summary);

        var postInvocation = HookAdapter.Parse(
            AgentSource.Antigravity,
            payloadBytes: Encoding.UTF8.GetBytes("""{"conversationId":"c-post","hookEventName":"PostInvocation"}"""));
        Assert.NotNull(postInvocation);
        Assert.Equal(AgentEventKind.Thinking, postInvocation.Event);
        Assert.Equal(AgentVisualState.Thinking, postInvocation.Status);
        Assert.Equal("Antigravity 整理结果", postInvocation.Title);

        var agyToolErr = HookAdapter.Parse(
            AgentSource.Antigravity,
            payloadBytes: Encoding.UTF8.GetBytes("""{"hookEventName":"PostToolUse","toolCall":{"name":"edit_file"},"error":"permission denied"}"""));
        Assert.NotNull(agyToolErr);
        Assert.Equal(AgentVisualState.Working, agyToolErr.Status);
        Assert.Contains("修改代码文件 失败：permission denied", agyToolErr.Summary);

        var stopWithErrorField = HookAdapter.Parse(
            AgentSource.Antigravity,
            payloadBytes: Encoding.UTF8.GetBytes("""{"conversationId":"c-err2","hookEventName":"Stop","terminationReason":"NO_TOOL_CALL","error":"network timeout"}"""));
        Assert.NotNull(stopWithErrorField);
        Assert.Equal(AgentEventKind.Error, stopWithErrorField.Event);
        Assert.Equal(AgentVisualState.Error, stopWithErrorField.Status);
        Assert.Equal("network timeout", stopWithErrorField.Summary);

        var unknownEvent = HookAdapter.Parse(
            AgentSource.Antigravity,
            payloadBytes: Encoding.UTF8.GetBytes("""{"conversationId":"c-unk","hookEventName":"CustomPhase"}"""));
        Assert.NotNull(unknownEvent);
        Assert.Equal(AgentEventKind.Thinking, unknownEvent.Event);
        Assert.Equal(AgentVisualState.Thinking, unknownEvent.Status);
        Assert.Equal("CustomPhase", unknownEvent.Summary);
    }

    [Fact]
    public void Claude_AllLifecycleBranches_MapCleanly()
    {
        var promptSubmit = HookAdapter.Parse(
            AgentSource.Claude,
            payloadBytes: Encoding.UTF8.GetBytes("""{"session_id":"claude-p","hook_event_name":"UserPromptSubmit","prompt":"Add unit tests"}"""));
        Assert.NotNull(promptSubmit);
        Assert.Equal(AgentEventKind.Thinking, promptSubmit.Event);
        Assert.Equal(AgentVisualState.Thinking, promptSubmit.Status);
        Assert.Equal("Add unit tests", promptSubmit.Summary);

        var postToolUse = HookAdapter.Parse(
            AgentSource.Claude,
            payloadBytes: Encoding.UTF8.GetBytes("""{"session_id":"claude-t","hook_event_name":"PostToolUse","tool_name":"invoke_subagent"}"""));
        Assert.NotNull(postToolUse);
        Assert.Equal(AgentEventKind.ToolUse, postToolUse.Event);
        Assert.Equal(AgentVisualState.Working, postToolUse.Status);
        Assert.Equal("执行：协调子代理", postToolUse.Summary);

        var elicitation = HookAdapter.Parse(
            AgentSource.Claude,
            eventHint: "Notification",
            payloadBytes: Encoding.UTF8.GetBytes("""{"session_id":"claude-e","notification_type":"elicitation_dialog","message":"Need input"}"""));
        Assert.NotNull(elicitation);
        Assert.Equal(AgentVisualState.Waiting, elicitation.Status);
        Assert.Equal("Claude Code 等待审批", elicitation.Title);

        var claudeOtherNotif = HookAdapter.Parse(
            AgentSource.Claude,
            eventHint: "Notification",
            payloadBytes: Encoding.UTF8.GetBytes("""{"session_id":"c-n","type":"idle_prompt"}"""));
        Assert.NotNull(claudeOtherNotif);
        Assert.Equal("Claude Code 需要你的关注", claudeOtherNotif.Title);
        Assert.Equal(AgentVisualState.Waiting, claudeOtherNotif.Status);

        var normalStop = HookAdapter.Parse(
            AgentSource.Claude,
            payloadBytes: Encoding.UTF8.GetBytes("""{"session_id":"claude-done","hook_event_name":"Stop","cwd":"D:\\git\\Seekinward"}"""));
        Assert.NotNull(normalStop);
        Assert.Equal(AgentEventKind.Stop, normalStop.Event);
        Assert.Equal(AgentVisualState.Done, normalStop.Status);
        Assert.Equal("Seekinward 本轮任务已完成", normalStop.Summary);

        var unknownEvent = HookAdapter.Parse(
            AgentSource.Claude,
            payloadBytes: Encoding.UTF8.GetBytes("""{"session_id":"claude-unk","hook_event_name":"SubagentStop"}"""));
        Assert.NotNull(unknownEvent);
        Assert.Equal(AgentEventKind.Thinking, unknownEvent.Event);
        Assert.Equal(AgentVisualState.Thinking, unknownEvent.Status);
        Assert.Equal("SubagentStop", unknownEvent.Summary);
    }

    [Fact]
    public void Codex_AllKeywordBranches_And_FailOpenEdgeCases_MapCleanly()
    {
        var codexError = HookAdapter.Parse(
            AgentSource.Codex,
            payloadBytes: Encoding.UTF8.GetBytes("""{"type":"turn_failed","last_assistant_message":"boom"}"""));
        Assert.NotNull(codexError);
        Assert.Equal(AgentVisualState.Error, codexError.Status);
        Assert.Equal("boom", codexError.Summary);

        var codexTool = HookAdapter.Parse(
            AgentSource.Codex,
            payloadBytes: Encoding.UTF8.GetBytes("""{"hook_event_name":"tool_call","toolName":"read_file"}"""));
        Assert.NotNull(codexTool);
        Assert.Equal(AgentEventKind.ToolUse, codexTool.Event);
        Assert.Equal(AgentVisualState.Working, codexTool.Status);
        Assert.Equal("执行：阅读与检索代码", codexTool.Summary);

        var codexThinking = HookAdapter.Parse(
            AgentSource.Codex,
            payloadBytes: Encoding.UTF8.GetBytes("""{"type":"turn_start","input_messages":["Plan architecture"]}"""));
        Assert.NotNull(codexThinking);
        Assert.Equal(AgentEventKind.Thinking, codexThinking.Event);
        Assert.Equal(AgentVisualState.Thinking, codexThinking.Status);
        Assert.Equal("Plan architecture", codexThinking.Summary);

        var codexDefault = HookAdapter.Parse(
            AgentSource.Codex,
            payloadBytes: Encoding.UTF8.GetBytes("""{"type":"turn_completed","cwd":"D:\\repo\\App"}"""));
        Assert.NotNull(codexDefault);
        Assert.Equal(AgentEventKind.Stop, codexDefault.Event);
        Assert.Equal(AgentVisualState.Done, codexDefault.Status);
        Assert.Equal("App 任务已完成", codexDefault.Summary);

        var nullBytes = HookAdapter.Parse(AgentSource.Antigravity, eventHint: "Stop", payloadBytes: null);
        Assert.NotNull(nullBytes);
        Assert.Equal(AgentVisualState.Done, nullBytes.Status);

        var emptyBytes = HookAdapter.Parse(AgentSource.Claude, eventHint: "Stop", payloadBytes: Array.Empty<byte>());
        Assert.NotNull(emptyBytes);
        Assert.Equal(AgentVisualState.Done, emptyBytes.Status);

        var customNow = new DateTimeOffset(2026, 12, 14, 18, 0, 0, TimeSpan.FromHours(8));
        var arrayJson = HookAdapter.Parse(
            AgentSource.Codex,
            eventHint: "Stop",
            payloadBytes: Encoding.UTF8.GetBytes("[]"),
            targetOverride: "  WindowsTerminal  ",
            now: customNow);
        Assert.NotNull(arrayJson);
        Assert.Equal(AgentVisualState.Done, arrayJson.Status);
        Assert.Equal("windowsterminal", arrayJson.TargetBundleId);
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero), arrayJson.Timestamp);
    }

    [Fact]
    public void WindowsEdgeCases_BomInvalidUtf8SurrogatesAndDriveRoots_HandledSafely()
    {
        // 1. Invalid UTF-8 bytes inside a JSON string (e.g. raw GBK/CP936 bytes) must not throw and should preserve valid sibling fields.
        var prefix = Encoding.UTF8.GetBytes("""{"conversationId":"conv-bad","lastUserInput":""");
        var badUtf8String = new byte[] { (byte)'"', 0x80, 0xFF, (byte)'"' };
        var suffix = Encoding.UTF8.GetBytes(""","hookEventName":"Stop"}""");
        var invalidUtf8Payload = new byte[prefix.Length + badUtf8String.Length + suffix.Length];
        Buffer.BlockCopy(prefix, 0, invalidUtf8Payload, 0, prefix.Length);
        Buffer.BlockCopy(badUtf8String, 0, invalidUtf8Payload, prefix.Length, badUtf8String.Length);
        Buffer.BlockCopy(suffix, 0, invalidUtf8Payload, prefix.Length + badUtf8String.Length, suffix.Length);

        var badUtf8Event = HookAdapter.Parse(AgentSource.Antigravity, payloadBytes: invalidUtf8Payload);
        Assert.NotNull(badUtf8Event);
        Assert.Equal("conv-bad", badUtf8Event.SessionId);
        Assert.Equal(AgentVisualState.Done, badUtf8Event.Status);

        // 2. Lone surrogate escape inside JSON string must not throw.
        const string loneSurrogateJson = """{"conversationId":"conv-surr","lastUserInput":"\uD800","hookEventName":"Stop"}""";
        var loneSurrEvent = HookAdapter.Parse(AgentSource.Antigravity, payloadBytes: Encoding.UTF8.GetBytes(loneSurrogateJson));
        Assert.NotNull(loneSurrEvent);
        Assert.Equal("conv-surr", loneSurrEvent.SessionId);
        Assert.Equal(AgentVisualState.Done, loneSurrEvent.Status);

        // 3. UTF-8 BOM-prefixed JSON and BOM-only payload.
        var jsonBytes = Encoding.UTF8.GetBytes("""{"conversationId":"conv-bom","hookEventName":"Stop","terminationReason":"USER_CANCELED"}""");
        var bomPayload = new byte[3 + jsonBytes.Length];
        bomPayload[0] = 0xEF;
        bomPayload[1] = 0xBB;
        bomPayload[2] = 0xBF;
        Buffer.BlockCopy(jsonBytes, 0, bomPayload, 3, jsonBytes.Length);

        var bomEvent = HookAdapter.Parse(AgentSource.Antigravity, payloadBytes: bomPayload);
        Assert.NotNull(bomEvent);
        Assert.Equal("conv-bom", bomEvent.SessionId);
        Assert.Equal(AgentVisualState.Idle, bomEvent.Status);

        var bomOnlyEvent = HookAdapter.Parse(AgentSource.Antigravity, payloadBytes: [0xEF, 0xBB, 0xBF]);
        Assert.NotNull(bomOnlyEvent);
        Assert.Equal(AgentVisualState.Done, bomOnlyEvent.Status);

        // 4. Emoji surrogate pair truncation must never emit a lone high surrogate.
        Assert.Equal("a…", HookAdapter.SummarizeText("a\U0001F600b", maxLength: 3));
        Assert.Equal("…", HookAdapter.SummarizeText("\U0001F600\U0001F600", maxLength: 2));

        // 5. Windows drive roots and root slash must return null; drive-relative path extracts folder name.
        Assert.Null(HookAdapter.ExtractWorkspaceName(@"C:\"));
        Assert.Null(HookAdapter.ExtractWorkspaceName("C:/"));
        Assert.Null(HookAdapter.ExtractWorkspaceName("C:"));
        Assert.Null(HookAdapter.ExtractWorkspaceName(@"D:\\\"));
        Assert.Null(HookAdapter.ExtractWorkspaceName("/"));
        Assert.Equal("repo", HookAdapter.ExtractWorkspaceName("C:repo"));

        // 6. FriendlyToolName guards null/whitespace.
        Assert.Equal("tool", HookAdapter.FriendlyToolName(null));
        Assert.Equal("tool", HookAdapter.FriendlyToolName("   "));
    }
}
