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
