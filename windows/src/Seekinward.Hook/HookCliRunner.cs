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

/// <summary>
/// Parses CLI arguments and executes the fail-open hook bridge workflow.
/// </summary>
public static class HookCliRunner
{
    public static HookCliOptions ParseArgs(IReadOnlyList<string> args)
    {
        if (args is null || args.Count == 0)
        {
            return new HookCliOptions();
        }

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
            if (string.IsNullOrEmpty(arg))
            {
                continue;
            }

            switch (arg)
            {
                case "--source" when i + 1 < args.Count:
                {
                    var rawSource = args[++i];
                    if (AgentSourceExtensions.TryParseSource(rawSource, out var parsedSource))
                    {
                        source = parsedSource;
                    }
                    break;
                }
                case "--event" when i + 1 < args.Count:
                    eventHint = args[++i];
                    break;
                case "--pipe" or "--socket" when i + 1 < args.Count:
                    pipeName = SeekinwardPaths.NormalizePipeNameOrNull(args[++i]) ?? SeekinwardPaths.DefaultPipeName;
                    break;
                case "--target" or "--bundle" when i + 1 < args.Count:
                    targetOverride = NormalizeTarget(args[++i]);
                    break;
                case "--test" when i + 1 < args.Count:
                    testStatus = args[++i];
                    break;
                case "--title" when i + 1 < args.Count:
                    testTitle = args[++i];
                    break;
                case "--summary" when i + 1 < args.Count:
                    testSummary = args[++i];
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

        var eventToSend = opts.TestStatus is not null
            ? BuildTestEvent(opts)
            : ParseIncomingEvent(opts, stdinReader);

        if (eventToSend is not null)
        {
            try
            {
                _ = sendEvent(eventToSend, opts.PipeName);
            }
            catch
            {
                // Fail-open: never surface transport errors to the invoking coding agent.
            }
        }

        if (opts.Source == AgentSource.Antigravity)
        {
            try
            {
                stdoutWriter.Write("{}\n");
                stdoutWriter.Flush();
            }
            catch
            {
                // Fail-open: ignore broken stdout handles.
            }
        }

        return 0;
    }

    private static AgentEvent? ParseIncomingEvent(HookCliOptions opts, Func<byte[]> stdinReader)
    {
        byte[] payloadBytes;
        if (!string.IsNullOrWhiteSpace(opts.PositionalJson))
        {
            payloadBytes = Encoding.UTF8.GetBytes(opts.PositionalJson);
        }
        else
        {
            try
            {
                payloadBytes = stdinReader() ?? Array.Empty<byte>();
            }
            catch
            {
                payloadBytes = Array.Empty<byte>();
            }
        }

        return HookAdapter.Parse(opts.Source, opts.EventHint, payloadBytes, opts.TargetOverride);
    }

    private static AgentEvent BuildTestEvent(HookCliOptions opts)
    {
        var status = AgentEnumParsers.TryParseVisualState(opts.TestStatus, out var parsedStatus)
            ? parsedStatus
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

        return new AgentEvent
        {
            Source = opts.Source,
            SessionId = $"test-{Guid.NewGuid().ToString("N")[..8]}",
            Event = kind,
            Status = status,
            Title = string.IsNullOrWhiteSpace(opts.TestTitle)
                ? $"{opts.Source.DisplayName()} 测试通知"
                : opts.TestTitle.Trim(),
            Summary = string.IsNullOrWhiteSpace(opts.TestSummary)
                ? "来自小机器人 Seekinward Hook 桥的测试消息"
                : opts.TestSummary.Trim(),
            ToolName = status == AgentVisualState.Working ? "run_command" : null,
            WorkspaceName = "Seekinward",
            TargetBundleId = opts.TargetOverride ?? opts.Source.DefaultTargetAppId(),
            Timestamp = DateTimeOffset.UtcNow
        };
    }

    private static string? NormalizeTarget(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return raw.Trim().ToLowerInvariant();
    }
}
