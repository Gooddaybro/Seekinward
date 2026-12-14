using System.Text.Json;

namespace Seekinward.SharedProtocol;

/// <summary>
/// Normalizes raw hook payloads from Antigravity, Claude Code, Codex, and Custom sources into unified <see cref="AgentEvent"/> instances.
/// </summary>
public static class HookAdapter
{
    /// <summary>
    /// Parses a raw JSON payload for the given <paramref name="source"/> into an <see cref="AgentEvent"/>.
    /// Returns <see langword="null"/> when the payload should intentionally be ignored (e.g. Claude <c>stop_hook_active</c>).
    /// </summary>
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
            ReadOnlyMemory<byte> memory = payloadBytes;
            if (memory.Length >= 3
                && memory.Span[0] == 0xEF
                && memory.Span[1] == 0xBB
                && memory.Span[2] == 0xBF)
            {
                memory = memory[3..];
            }

            if (memory.Length > 0)
            {
                try
                {
                    doc = JsonDocument.Parse(memory);
                }
                catch (JsonException)
                {
                    doc = null;
                }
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

    /// <summary>
    /// Collapses whitespace into single spaces and truncates text to <paramref name="maxLength"/> characters.
    /// </summary>
    public static string? SummarizeText(string? raw, int maxLength = 72)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (maxLength <= 0)
        {
            return string.Empty;
        }

        var parts = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var singleLine = string.Join(' ', parts);
        if (singleLine.Length <= maxLength)
        {
            return singleLine;
        }

        var prefixLen = maxLength - 1;
        if (prefixLen > 0 && char.IsHighSurrogate(singleLine[prefixLen - 1]))
        {
            prefixLen--;
        }

        return prefixLen <= 0
            ? "…"
            : string.Concat(singleLine.AsSpan(0, prefixLen), "…");
    }

    /// <summary>
    /// Maps a raw tool identifier to a human-friendly Chinese label.
    /// </summary>
    public static string FriendlyToolName(string? raw)
    {
        var trimmed = NonEmpty(raw);
        if (trimmed is null)
        {
            return "tool";
        }

        var lower = trimmed.ToLowerInvariant();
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
        if (lower.Contains("subagent"))
        {
            return "协调子代理";
        }
        return trimmed;
    }

    /// <summary>
    /// Extracts the final folder name from a Windows or POSIX workspace path.
    /// </summary>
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
        var segment = idx >= 0
            ? trimmed[(idx + 1)..]
            : (trimmed.Length >= 2 && char.IsAsciiLetter(trimmed[0]) && trimmed[1] == ':' ? trimmed[2..] : trimmed);

        return string.IsNullOrWhiteSpace(segment) || segment.EndsWith(':') ? null : segment;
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

    private static string? TryReadJsonString(JsonElement elem)
    {
        if (elem.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return NonEmpty(elem.GetString());
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string? GetString(JsonElement? root, string property)
    {
        if (root is null || !root.Value.TryGetProperty(property, out var prop))
        {
            return null;
        }
        return TryReadJsonString(prop);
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
            var str = TryReadJsonString(item);
            if (str is not null)
            {
                list.Add(str);
            }
        }
        return list.Count > 0 ? list : null;
    }
}
