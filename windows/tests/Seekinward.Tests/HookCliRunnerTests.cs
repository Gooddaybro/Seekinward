using System.IO;
using System.Text;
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
            "--bundle", "Code",
            "--title", "标题",
            "--summary", "摘要",
            "--test", "waiting"
        ]);

        Assert.Equal(AgentSource.Claude, opts.Source);
        Assert.Equal("Notification", opts.EventHint);
        Assert.Equal("my-custom-pipe", opts.PipeName);
        Assert.Equal("code", opts.TargetOverride);
        Assert.Equal("标题", opts.TestTitle);
        Assert.Equal("摘要", opts.TestSummary);
        Assert.Equal("waiting", opts.TestStatus);
        Assert.Null(opts.PositionalJson);

        var pipeAndTarget = HookCliRunner.ParseArgs([
            "--pipe", @"\\.\pipe\Seekinward-Pipe",
            "--target", "  Windsurf  "
        ]);
        Assert.Equal("Seekinward-Pipe", pipeAndTarget.PipeName);
        Assert.Equal("windsurf", pipeAndTarget.TargetOverride);

        var prefixOnly = HookCliRunner.ParseArgs(["--pipe", @"\\.\pipe\"]);
        Assert.Equal(SeekinwardPaths.DefaultPipeName, prefixOnly.PipeName);
    }

    [Fact]
    public void Execute_AntigravityAlwaysWritesEmptyJsonObjectAndReturnsZeroEvenWhenSendFails()
    {
        AgentEvent? capturedEvent = null;
        string? capturedPipe = null;
        using var stdout = new StringWriter();

        var exitCode = HookCliRunner.Execute(
            ["--source", "antigravity", "--test", "done", "--summary", "构建通过"],
            stdinReader: () => Array.Empty<byte>(),
            sendEvent: (ev, pipe) =>
            {
                capturedEvent = ev;
                capturedPipe = pipe;
                return false;
            },
            stdoutWriter: stdout);

        Assert.Equal(0, exitCode);
        Assert.Equal("{}\n", stdout.ToString());
        Assert.Equal(SeekinwardPaths.DefaultPipeName, capturedPipe);
        Assert.NotNull(capturedEvent);
        Assert.Equal(AgentSource.Antigravity, capturedEvent.Source);
        Assert.StartsWith("test-", capturedEvent.SessionId);
        Assert.Equal(AgentEventKind.Stop, capturedEvent.Event);
        Assert.Equal(AgentVisualState.Done, capturedEvent.Status);
        Assert.Equal("Antigravity 测试通知", capturedEvent.Title);
        Assert.Equal("构建通过", capturedEvent.Summary);
        Assert.Null(capturedEvent.ToolName);
        Assert.Equal("Seekinward", capturedEvent.WorkspaceName);
        Assert.Equal("antigravity", capturedEvent.TargetBundleId);
    }

    [Fact]
    public void Execute_CodexPositionalJson_ParsesWithoutReadingStdin()
    {
        var stdinRead = false;
        AgentEvent? capturedEvent = null;
        using var stdout = new StringWriter();

        var exitCode = HookCliRunner.Execute(
            ["--source", "codex", """{"type":"agent-turn-complete","thread-id":"t1","input-messages":["hello"]}"""],
            stdinReader: () =>
            {
                stdinRead = true;
                return Array.Empty<byte>();
            },
            sendEvent: (ev, _) =>
            {
                capturedEvent = ev;
                return true;
            },
            stdoutWriter: stdout);

        Assert.False(stdinRead);
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, stdout.ToString());
        Assert.NotNull(capturedEvent);
        Assert.Equal(AgentSource.Codex, capturedEvent.Source);
        Assert.Equal("t1", capturedEvent.SessionId);
        Assert.Equal(AgentEventKind.Stop, capturedEvent.Event);
        Assert.Equal(AgentVisualState.Done, capturedEvent.Status);
        Assert.Equal("hello", capturedEvent.Summary);
    }

    [Fact]
    public void Execute_ReadsStdinAndFailsOpenWhenStdinOrSenderThrows()
    {
        AgentEvent? validEvent = null;
        using var validStdout = new StringWriter();

        var validExit = HookCliRunner.Execute(
            ["--source", "claude"],
            stdinReader: () => Encoding.UTF8.GetBytes("""{"hook_event_name":"UserPromptSubmit","session_id":"s1","prompt":"check build"}"""),
            sendEvent: (ev, _) =>
            {
                validEvent = ev;
                return true;
            },
            stdoutWriter: validStdout);

        Assert.Equal(0, validExit);
        Assert.Equal(string.Empty, validStdout.ToString());
        Assert.NotNull(validEvent);
        Assert.Equal(AgentSource.Claude, validEvent.Source);
        Assert.Equal("s1", validEvent.SessionId);
        Assert.Equal(AgentVisualState.Thinking, validEvent.Status);
        Assert.Equal("check build", validEvent.Summary);

        using var stdinThrowStdout = new StringWriter();
        var stdinThrowSendCalled = false;
        var stdinThrowExit = HookCliRunner.Execute(
            ["--source", "antigravity"],
            stdinReader: () => throw new IOException("broken stdin"),
            sendEvent: (_, _) =>
            {
                stdinThrowSendCalled = true;
                return true;
            },
            stdoutWriter: stdinThrowStdout);

        Assert.Equal(0, stdinThrowExit);
        Assert.True(stdinThrowSendCalled);
        Assert.Equal("{}\n", stdinThrowStdout.ToString());

        using var senderThrowStdout = new StringWriter();
        var senderThrowExit = HookCliRunner.Execute(
            ["--source", "antigravity", "--test", "working"],
            stdinReader: () => Array.Empty<byte>(),
            sendEvent: (_, _) => throw new InvalidOperationException("pipe failure"),
            stdoutWriter: senderThrowStdout);

        Assert.Equal(0, senderThrowExit);
        Assert.Equal("{}\n", senderThrowStdout.ToString());
    }

    [Fact]
    public void Execute_ClaudeStopHookActive_SkipsSendAndReturnsZero()
    {
        var sendCalled = false;
        using var stdout = new StringWriter();

        var exitCode = HookCliRunner.Execute(
            ["--source", "claude"],
            stdinReader: () => Encoding.UTF8.GetBytes("""{"hook_event_name":"Stop","session_id":"s1","stop_hook_active":true}"""),
            sendEvent: (_, _) =>
            {
                sendCalled = true;
                return true;
            },
            stdoutWriter: stdout);

        Assert.False(sendCalled);
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, stdout.ToString());
    }

    [Fact]
    public void ParseArgs_DefaultsToAntigravityAndIgnoresUnrecognizedSource()
    {
        var omitted = HookCliRunner.ParseArgs([]);
        Assert.Equal(AgentSource.Antigravity, omitted.Source);

        var unknownOnly = HookCliRunner.ParseArgs(["--source", "unknown"]);
        Assert.Equal(AgentSource.Antigravity, unknownOnly.Source);

        var unknownAfterValid = HookCliRunner.ParseArgs(["--source", "claude", "--source", "unknown"]);
        Assert.Equal(AgentSource.Claude, unknownAfterValid.Source);
    }

    [Fact]
    public void Execute_TestWorking_SetsRunCommandToolAndDefaultSummary()
    {
        AgentEvent? capturedEvent = null;
        using var stdout = new StringWriter();

        var exitCode = HookCliRunner.Execute(
            ["--test", "working"],
            stdinReader: () => Array.Empty<byte>(),
            sendEvent: (ev, _) =>
            {
                capturedEvent = ev;
                return true;
            },
            stdoutWriter: stdout);

        Assert.Equal(0, exitCode);
        Assert.Equal("{}\n", stdout.ToString());
        Assert.NotNull(capturedEvent);
        Assert.Equal(AgentSource.Antigravity, capturedEvent.Source);
        Assert.Equal(AgentEventKind.ToolUse, capturedEvent.Event);
        Assert.Equal(AgentVisualState.Working, capturedEvent.Status);
        Assert.Equal("run_command", capturedEvent.ToolName);
        Assert.Contains("Seekinward", capturedEvent.Summary);
    }
}
