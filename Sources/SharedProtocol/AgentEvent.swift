import Foundation

public enum AgentSource: String, Codable, Sendable, CaseIterable, Identifiable {
    case antigravity
    case codex
    case claude
    case custom

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .antigravity: return "Antigravity"
        case .codex: return "Codex"
        case .claude: return "Claude Code"
        case .custom: return "Agent"
        }
    }

    public var shortTag: String {
        switch self {
        case .antigravity: return "AGY"
        case .codex: return "CDX"
        case .claude: return "CLD"
        case .custom: return "AI"
        }
    }

    public var defaultBundleIdentifier: String {
        switch self {
        case .antigravity: return "com.google.antigravity"
        case .codex: return "com.openai.chat"
        case .claude: return "com.anthropic.claudefordesktop"
        case .custom: return "com.apple.Terminal"
        }
    }
}

public enum AgentEventKind: String, Codable, Sendable {
    case sessionStart = "session_start"
    case thinking = "thinking"
    case toolUse = "tool_use"
    case waiting = "waiting"
    case stop = "stop"
    case error = "error"
    case ping = "ping"
}

public enum AgentVisualState: String, Codable, Sendable {
    case idle
    case thinking
    case working
    case waiting
    case done
    case error
}

public struct AgentEvent: Codable, Sendable, Equatable {
    public var schemaVersion: Int
    public var source: AgentSource
    public var sessionId: String
    public var event: AgentEventKind
    public var status: AgentVisualState
    public var title: String
    public var summary: String
    public var toolName: String?
    public var workspaceName: String?
    public var workspacePath: String?
    public var terminationReason: String?
    public var fullyIdle: Bool?
    public var targetBundleId: String?
    public var timestamp: Date

    public init(
        schemaVersion: Int = 1,
        source: AgentSource,
        sessionId: String,
        event: AgentEventKind,
        status: AgentVisualState,
        title: String,
        summary: String,
        toolName: String? = nil,
        workspaceName: String? = nil,
        workspacePath: String? = nil,
        terminationReason: String? = nil,
        fullyIdle: Bool? = nil,
        targetBundleId: String? = nil,
        timestamp: Date = Date()
    ) {
        self.schemaVersion = schemaVersion
        self.source = source
        self.sessionId = sessionId
        self.event = event
        self.status = status
        self.title = title
        self.summary = summary
        self.toolName = toolName
        self.workspaceName = workspaceName
        self.workspacePath = workspacePath
        self.terminationReason = terminationReason
        self.fullyIdle = fullyIdle
        self.targetBundleId = targetBundleId
        self.timestamp = timestamp
    }

    public static func makeEncoder() -> JSONEncoder {
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        return encoder
    }

    public static func makeDecoder() -> JSONDecoder {
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        return decoder
    }
}

public enum SeekinwardPaths {
    public static var supportDirectory: URL {
        let home = FileManager.default.homeDirectoryForCurrentUser
        return home
            .appendingPathComponent("Library", isDirectory: true)
            .appendingPathComponent("Application Support", isDirectory: true)
            .appendingPathComponent("Seekinward", isDirectory: true)
    }

    /// Keep path short to stay well under macOS `sockaddr_un.sun_path` 104-byte limit.
    public static var socketPath: String {
        if let override = ProcessInfo.processInfo.environment["SEEKINWARD_SOCKET"], !override.isEmpty {
            return override
        }
        return supportDirectory.appendingPathComponent("seekinward.sock").path
    }

    public static func ensureSupportDirectory() throws {
        try FileManager.default.createDirectory(
            at: supportDirectory,
            withIntermediateDirectories: true,
            attributes: [.posixPermissions: 0o700]
        )
    }
}
