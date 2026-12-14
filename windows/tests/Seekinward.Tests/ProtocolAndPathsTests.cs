using System.Globalization;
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

    [Fact]
    public void AgentEventJson_Deserialize_HandlesNullWhitespaceMalformedUnknownAndNonStringTokens()
    {
        Assert.Null(AgentEventJson.Deserialize(null));
        Assert.Null(AgentEventJson.Deserialize("   "));
        Assert.Null(AgentEventJson.Deserialize("{not-valid-json"));

        var nonStringJson = """
            {
              "schemaVersion": 1,
              "source": 123,
              "sessionId": "s1",
              "event": { "nested": [1, 2] },
              "status": ["working"],
              "title": "t",
              "summary": "s",
              "timestamp": { "bad": 1 }
            }
            """;
        var nonStringResult = AgentEventJson.Deserialize(nonStringJson);
        Assert.NotNull(nonStringResult);
        Assert.Equal(AgentSource.Custom, nonStringResult.Source);
        Assert.Equal(AgentEventKind.Stop, nonStringResult.Event);
        Assert.Equal(AgentVisualState.Done, nonStringResult.Status);
        Assert.Equal("s1", nonStringResult.SessionId);

        var boolAndNullJson = """
            {
              "schemaVersion": 1,
              "source": true,
              "sessionId": "s1b",
              "event": false,
              "status": null,
              "title": "t",
              "summary": "s",
              "timestamp": null
            }
            """;
        var boolAndNullResult = AgentEventJson.Deserialize(boolAndNullJson);
        Assert.NotNull(boolAndNullResult);
        Assert.Equal(AgentSource.Custom, boolAndNullResult.Source);
        Assert.Equal(AgentEventKind.Stop, boolAndNullResult.Event);
        Assert.Equal(AgentVisualState.Done, boolAndNullResult.Status);
        Assert.Equal("s1b", boolAndNullResult.SessionId);

        var unknownEnumJson = """
            {
              "schemaVersion": 1,
              "source": "unknown_agent",
              "sessionId": "s2",
              "event": "unknown_event",
              "status": "unknown_status",
              "title": "t",
              "summary": "s",
              "timestamp": "2026-12-14T08:30:00Z"
            }
            """;
        var unknownEnumResult = AgentEventJson.Deserialize(unknownEnumJson);
        Assert.NotNull(unknownEnumResult);
        Assert.Equal(AgentSource.Custom, unknownEnumResult.Source);
        Assert.Equal(AgentEventKind.Stop, unknownEnumResult.Event);
        Assert.Equal(AgentVisualState.Done, unknownEnumResult.Status);
    }

    [Fact]
    public void AgentEventJson_OmitsNullFields_AndHandlesOffsetAndNonInvariantCulture()
    {
        var ev = new AgentEvent
        {
            SchemaVersion = 1,
            Source = AgentSource.Codex,
            SessionId = "s3",
            Event = AgentEventKind.Waiting,
            Status = AgentVisualState.Waiting,
            Title = "Codex 等待中",
            Summary = "等待确认",
            TerminationReason = null,
            Timestamp = new DateTimeOffset(2026, 12, 14, 16, 30, 0, TimeSpan.FromHours(8))
        };

        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fi-FI");
            var json = AgentEventJson.Serialize(ev);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            Assert.False(root.TryGetProperty("terminationReason", out _));
            Assert.Equal("2026-12-14T08:30:00Z", root.GetProperty("timestamp").GetString());

            var roundTrip = AgentEventJson.Deserialize(json);
            Assert.NotNull(roundTrip);
            Assert.Equal(new DateTimeOffset(2026, 12, 14, 8, 30, 0, TimeSpan.Zero), roundTrip.Timestamp);

            var offsetJson = """
                {
                  "schemaVersion": 1,
                  "source": "codex",
                  "sessionId": "s3",
                  "event": "waiting",
                  "status": "waiting",
                  "title": "Codex 等待中",
                  "summary": "等待确认",
                  "timestamp": "2026-12-14T16:30:00+08:00"
                }
                """;
            var parsedOffset = AgentEventJson.Deserialize(offsetJson);
            Assert.NotNull(parsedOffset);
            Assert.Equal(new DateTimeOffset(2026, 12, 14, 8, 30, 0, TimeSpan.Zero), parsedOffset.Timestamp);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public void SeekinwardPaths_ResolvePipeNameHandlesPrefixWhitespaceAndNullUser()
    {
        Assert.Equal("custom-pipe", SeekinwardPaths.ResolvePipeName(@"\\.\pipe\  custom-pipe  "));

        var expectedDefault = SeekinwardPaths.BuildPipeNameForUser(Environment.UserName);
        Assert.Equal(expectedDefault, SeekinwardPaths.ResolvePipeName(@"\\.\pipe\   "));

        Assert.Equal("seekinward-default", SeekinwardPaths.BuildPipeNameForUser(null));
    }
}
