import Darwin
import Foundation
import SharedProtocol

/// Ultra-fast hook bridge invoked by Antigravity, Claude Code, or Codex.
/// Usage:
///   seekinward-hook --source antigravity [--event Stop] [--socket /path] [--bundle com.google.antigravity]
///   seekinward-hook --source claude --event Stop
///   seekinward-hook --source codex [json-arg]
///   seekinward-hook --test done --summary "构建完成"
///
/// Guarantees:
/// - Always exits 0 (fail-open) so a closed app or malformed payload never stalls an AI agent.
/// - For Antigravity, writes strictly `{}\n` to stdout so protojson deserialization always succeeds.
struct CLIOptions {
    var source: AgentSource = .antigravity
    var eventHint: String?
    var socketPath: String = SeekinwardPaths.socketPath
    var targetBundleId: String?
    var testStatus: String?
    var testTitle: String?
    var testSummary: String?
    var positionalJSON: String?
}

func parseArgs(_ args: [String]) -> CLIOptions {
    var opts = CLIOptions()
    var i = 1
    while i < args.count {
        let arg = args[i]
        switch arg {
        case "--source":
            if i + 1 < args.count, let parsed = AgentSource(rawValue: args[i + 1].lowercased()) {
                opts.source = parsed
                i += 1
            }
        case "--event":
            if i + 1 < args.count {
                opts.eventHint = args[i + 1]
                i += 1
            }
        case "--socket":
            if i + 1 < args.count {
                opts.socketPath = args[i + 1]
                i += 1
            }
        case "--bundle":
            if i + 1 < args.count {
                opts.targetBundleId = args[i + 1]
                i += 1
            }
        case "--test":
            if i + 1 < args.count {
                opts.testStatus = args[i + 1]
                i += 1
            }
        case "--title":
            if i + 1 < args.count {
                opts.testTitle = args[i + 1]
                i += 1
            }
        case "--summary":
            if i + 1 < args.count {
                opts.testSummary = args[i + 1]
                i += 1
            }
        default:
            if arg.trimmingCharacters(in: .whitespacesAndNewlines).hasPrefix("{") {
                opts.positionalJSON = arg
            }
        }
        i += 1
    }
    return opts
}

func readStdinIfAvailable() -> Data {
    // Only read stdin if it's piped/redirected (not an interactive TTY).
    guard isatty(STDIN_FILENO) == 0 else {
        return Data()
    }
    return FileHandle.standardInput.readDataToEndOfFile()
}

func emitHookOutputAndExit(source: AgentSource) -> Never {
    if source == .antigravity {
        // Antigravity parses stdout strictly with protojson.
        if let data = "{}\n".data(using: .utf8) {
            FileHandle.standardOutput.write(data)
        }
    }
    exit(0)
}

let options = parseArgs(CommandLine.arguments)

let eventToSend: AgentEvent?
if let testStatus = options.testStatus {
    let status = AgentVisualState(rawValue: testStatus.lowercased()) ?? .done
    let kind: AgentEventKind = switch status {
    case .idle: .stop
    case .thinking: .thinking
    case .working: .toolUse
    case .waiting: .waiting
    case .done: .stop
    case .error: .error
    }
    eventToSend = AgentEvent(
        source: options.source,
        sessionId: "test-\(UUID().uuidString.prefix(8))",
        event: kind,
        status: status,
        title: options.testTitle ?? "\(options.source.displayName) 测试通知",
        summary: options.testSummary ?? "这是一条来自 seekinward-hook 的测试消息",
        toolName: status == .working ? "run_command" : nil,
        workspaceName: "Seekinward",
        targetBundleId: options.targetBundleId ?? options.source.defaultBundleIdentifier
    )
} else {
    let rawData: Data
    if let positional = options.positionalJSON, let data = positional.data(using: .utf8) {
        rawData = data
    } else {
        rawData = readStdinIfAvailable()
    }
    eventToSend = HookAdapter.parse(
        source: options.source,
        eventHint: options.eventHint,
        payloadData: rawData,
        targetBundleOverride: options.targetBundleId
    )
}

if let event = eventToSend {
    // Fail-open: ignore delivery failures when Seekinward.app is not running.
    try? UnixSocketClient.send(event: event, socketPath: options.socketPath, timeoutMs: 100)
}

emitHookOutputAndExit(source: options.source)
