using System.Globalization;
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

internal static class JsonReaderTokenHelper
{
    public static bool TryReadString(ref Utf8JsonReader reader, out string? value)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            value = reader.GetString();
            return true;
        }

        if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
        {
            reader.Skip();
        }

        value = null;
        return false;
    }
}

internal sealed class AgentSourceJsonConverter : JsonConverter<AgentSource>
{
    public override AgentSource Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (!JsonReaderTokenHelper.TryReadString(ref reader, out var raw))
        {
            return AgentSource.Custom;
        }

        return AgentSourceExtensions.TryParseSource(raw, out var value) ? value : AgentSource.Custom;
    }

    public override void Write(Utf8JsonWriter writer, AgentSource value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToProtocolValue());
}

internal sealed class AgentEventKindJsonConverter : JsonConverter<AgentEventKind>
{
    public override AgentEventKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (!JsonReaderTokenHelper.TryReadString(ref reader, out var raw))
        {
            return AgentEventKind.Stop;
        }

        return AgentEnumParsers.TryParseEventKind(raw, out var value) ? value : AgentEventKind.Stop;
    }

    public override void Write(Utf8JsonWriter writer, AgentEventKind value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToProtocolValue());
}

internal sealed class AgentVisualStateJsonConverter : JsonConverter<AgentVisualState>
{
    public override AgentVisualState Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (!JsonReaderTokenHelper.TryReadString(ref reader, out var raw))
        {
            return AgentVisualState.Done;
        }

        return AgentEnumParsers.TryParseVisualState(raw, out var value) ? value : AgentVisualState.Done;
    }

    public override void Write(Utf8JsonWriter writer, AgentVisualState value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToProtocolValue());
}

internal sealed class Iso8601UtcDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (JsonReaderTokenHelper.TryReadString(ref reader, out var raw) &&
            DateTimeOffset.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var dto))
        {
            return dto.ToUniversalTime();
        }
        return DateTimeOffset.UtcNow;
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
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
        opts.MakeReadOnly(populateMissingResolver: true);
        return opts;
    }

    public static string Serialize(AgentEvent ev) => JsonSerializer.Serialize(ev, Options);

    public static AgentEvent? Deserialize(string? json)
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
