import Foundation

public enum HookAdapter {
    /// Normalizes a raw hook payload from Antigravity, Claude Code, or Codex into a unified `AgentEvent`.
    /// Returns `nil` when the payload should intentionally be ignored (e.g. duplicate continuation).
    public static func parse(
        source: AgentSource,
        eventHint: String? = nil,
        payloadData: Data,
        targetBundleOverride: String? = nil,
        now: Date = Date()
    ) -> AgentEvent? {
        let jsonObject = (try? JSONSerialization.jsonObject(with: payloadData)) as? [String: Any] ?? [:]

        switch source {
        case .antigravity:
            return parseAntigravity(
                json: jsonObject,
                eventHint: eventHint,
                targetBundleOverride: targetBundleOverride,
                now: now
            )
        case .claude:
            return parseClaude(
                json: jsonObject,
                eventHint: eventHint,
                targetBundleOverride: targetBundleOverride,
                now: now
            )
        case .codex:
            return parseCodex(
                json: jsonObject,
                eventHint: eventHint,
                targetBundleOverride: targetBundleOverride,
                now: now
            )
        case .custom:
            return parseCustom(
                json: jsonObject,
                eventHint: eventHint,
                targetBundleOverride: targetBundleOverride,
                now: now
            )
        }
    }

    // MARK: - Antigravity

    private static func parseAntigravity(
        json: [String: Any],
        eventHint: String?,
        targetBundleOverride: String?,
        now: Date
    ) -> AgentEvent? {
        let rawEvent = (json["hookEventName"] as? String) ?? eventHint ?? "Stop"
        let sessionId = nonEmptyString(json["conversationId"]) ?? "antigravity-default"
        let workspacePath = extractWorkspacePath(
            cwd: json["cwd"] as? String,
            workspacePaths: json["workspacePaths"] as? [String]
        )
        let workspaceName = workspacePath.map { URL(fileURLWithPath: $0).lastPathComponent }
        let lastUserInput = summarizeText(json["lastUserInput"] as? String)
        let bundleId = targetBundleOverride ?? AgentSource.antigravity.defaultBundleIdentifier

        switch rawEvent {
        case "SessionStart":
            return AgentEvent(
                source: .antigravity,
                sessionId: sessionId,
                event: .sessionStart,
                status: .thinking,
                title: "Antigravity 已启动",
                summary: workspaceName.map { "工作区：\($0)" } ?? "新会话开始",
                workspaceName: workspaceName,
                workspacePath: workspacePath,
                targetBundleId: bundleId,
                timestamp: now
            )

        case "PreInvocation":
            return AgentEvent(
                source: .antigravity,
                sessionId: sessionId,
                event: .thinking,
                status: .thinking,
                title: "Antigravity 思考中",
                summary: lastUserInput ?? workspaceName.map { "正在处理 \($0)" } ?? "正在分析任务...",
                workspaceName: workspaceName,
                workspacePath: workspacePath,
                targetBundleId: bundleId,
                timestamp: now
            )

        case "PostToolUse", "PreToolUse":
            let toolCall = json["toolCall"] as? [String: Any]
            let toolName = nonEmptyString(toolCall?["name"]) ?? "tool"
            let toolError = nonEmptyString(json["error"])
            let summary: String
            if let toolError {
                summary = "\(friendlyToolName(toolName)) 失败：\(summarizeText(toolError, maxLength: 60) ?? toolError)"
            } else {
                summary = "执行：\(friendlyToolName(toolName))"
            }
            return AgentEvent(
                source: .antigravity,
                sessionId: sessionId,
                event: .toolUse,
                status: .working,
                title: "Antigravity 干活中",
                summary: summary,
                toolName: toolName,
                workspaceName: workspaceName,
                workspacePath: workspacePath,
                targetBundleId: bundleId,
                timestamp: now
            )

        case "PostInvocation":
            return AgentEvent(
                source: .antigravity,
                sessionId: sessionId,
                event: .thinking,
                status: .thinking,
                title: "Antigravity 整理结果",
                summary: lastUserInput ?? "正在继续处理...",
                workspaceName: workspaceName,
                workspacePath: workspacePath,
                targetBundleId: bundleId,
                timestamp: now
            )

        case "Stop":
            let reason = nonEmptyString(json["terminationReason"]) ?? "NO_TOOL_CALL"
            let errorText = nonEmptyString(json["error"])
            let fullyIdle = json["fullyIdle"] as? Bool

            if reason == "USER_CANCELED" {
                return AgentEvent(
                    source: .antigravity,
                    sessionId: sessionId,
                    event: .stop,
                    status: .idle,
                    title: "Antigravity 已取消",
                    summary: lastUserInput ?? "已手动停止当前任务",
                    workspaceName: workspaceName,
                    workspacePath: workspacePath,
                    terminationReason: reason,
                    fullyIdle: fullyIdle,
                    targetBundleId: bundleId,
                    timestamp: now
                )
            }

            if reason == "ERROR" || errorText != nil {
                return AgentEvent(
                    source: .antigravity,
                    sessionId: sessionId,
                    event: .error,
                    status: .error,
                    title: "Antigravity 任务出错",
                    summary: summarizeText(errorText) ?? lastUserInput ?? "执行异常终止（\(reason)）",
                    workspaceName: workspaceName,
                    workspacePath: workspacePath,
                    terminationReason: reason,
                    fullyIdle: fullyIdle,
                    targetBundleId: bundleId,
                    timestamp: now
                )
            }

            return AgentEvent(
                source: .antigravity,
                sessionId: sessionId,
                event: .stop,
                status: .done,
                title: "Antigravity 任务完成",
                summary: lastUserInput ?? workspaceName.map { "\($0) 任务已完成" } ?? "本轮任务已完成",
                workspaceName: workspaceName,
                workspacePath: workspacePath,
                terminationReason: reason,
                fullyIdle: fullyIdle,
                targetBundleId: bundleId,
                timestamp: now
            )

        default:
            return AgentEvent(
                source: .antigravity,
                sessionId: sessionId,
                event: .thinking,
                status: .thinking,
                title: "Antigravity 活动中",
                summary: lastUserInput ?? rawEvent,
                workspaceName: workspaceName,
                workspacePath: workspacePath,
                targetBundleId: bundleId,
                timestamp: now
            )
        }
    }

    // MARK: - Claude Code

    private static func parseClaude(
        json: [String: Any],
        eventHint: String?,
        targetBundleOverride: String?,
        now: Date
    ) -> AgentEvent? {
        let rawEvent = (json["hook_event_name"] as? String) ?? eventHint ?? "Stop"
        let sessionId = nonEmptyString(json["session_id"]) ?? "claude-default"
        let cwd = nonEmptyString(json["cwd"])
        let workspaceName = cwd.map { URL(fileURLWithPath: $0).lastPathComponent }
        let bundleId = targetBundleOverride ?? AgentSource.claude.defaultBundleIdentifier

        switch rawEvent {
        case "UserPromptSubmit":
            let prompt = summarizeText(json["prompt"] as? String)
            return AgentEvent(
                source: .claude,
                sessionId: sessionId,
                event: .thinking,
                status: .thinking,
                title: "Claude Code 思考中",
                summary: prompt ?? workspaceName.map { "处理 \($0)" } ?? "收到新指令",
                workspaceName: workspaceName,
                workspacePath: cwd,
                targetBundleId: bundleId,
                timestamp: now
            )

        case "PreToolUse", "PostToolUse":
            let toolName = nonEmptyString(json["tool_name"]) ?? "tool"
            return AgentEvent(
                source: .claude,
                sessionId: sessionId,
                event: .toolUse,
                status: .working,
                title: "Claude Code 执行中",
                summary: "执行：\(friendlyToolName(toolName))",
                toolName: toolName,
                workspaceName: workspaceName,
                workspacePath: cwd,
                targetBundleId: bundleId,
                timestamp: now
            )

        case "Notification":
            let notifType = nonEmptyString(json["notification_type"]) ?? nonEmptyString(json["type"]) ?? ""
            let message = summarizeText(json["message"] as? String)
            let isPermission = notifType.contains("permission") || notifType.contains("elicitation")
            return AgentEvent(
                source: .claude,
                sessionId: sessionId,
                event: .waiting,
                status: .waiting,
                title: isPermission ? "Claude Code 等待审批" : "Claude Code 需要你的关注",
                summary: message ?? "请切回窗口确认操作",
                toolName: nonEmptyString(json["tool_name"]),
                workspaceName: workspaceName,
                workspacePath: cwd,
                targetBundleId: bundleId,
                timestamp: now
            )

        case "Stop":
            if (json["stop_hook_active"] as? Bool) == true {
                return nil
            }
            return AgentEvent(
                source: .claude,
                sessionId: sessionId,
                event: .stop,
                status: .done,
                title: "Claude Code 任务完成",
                summary: workspaceName.map { "\($0) 本轮任务已完成" } ?? "本轮任务已完成",
                workspaceName: workspaceName,
                workspacePath: cwd,
                terminationReason: "STOP",
                fullyIdle: true,
                targetBundleId: bundleId,
                timestamp: now
            )

        default:
            return AgentEvent(
                source: .claude,
                sessionId: sessionId,
                event: .thinking,
                status: .thinking,
                title: "Claude Code 活动中",
                summary: rawEvent,
                workspaceName: workspaceName,
                workspacePath: cwd,
                targetBundleId: bundleId,
                timestamp: now
            )
        }
    }

    // MARK: - Codex

    private static func parseCodex(
        json: [String: Any],
        eventHint: String?,
        targetBundleOverride: String?,
        now: Date
    ) -> AgentEvent? {
        let rawType = nonEmptyString(json["type"])
            ?? nonEmptyString(json["hook_event_name"])
            ?? eventHint
            ?? "Stop"
        let sessionId = nonEmptyString(json["thread-id"])
            ?? nonEmptyString(json["thread_id"])
            ?? nonEmptyString(json["session_id"])
            ?? "codex-default"
        let cwd = nonEmptyString(json["cwd"])
        let workspaceName = cwd.map { URL(fileURLWithPath: $0).lastPathComponent }
        let bundleId = targetBundleOverride ?? AgentSource.codex.defaultBundleIdentifier

        let inputMessages = (json["input-messages"] as? [String]) ?? (json["input_messages"] as? [String])
        let lastAssistant = summarizeText(
            (json["last-assistant-message"] as? String) ?? (json["last_assistant_message"] as? String)
        )
        let firstPrompt = summarizeText(inputMessages?.last)

        let normalized = rawType.lowercased()
        if normalized.contains("error") || normalized.contains("fail") {
            return AgentEvent(
                source: .codex,
                sessionId: sessionId,
                event: .error,
                status: .error,
                title: "Codex 执行出错",
                summary: lastAssistant ?? firstPrompt ?? "任务异常结束",
                workspaceName: workspaceName,
                workspacePath: cwd,
                targetBundleId: bundleId,
                timestamp: now
            )
        }

        if normalized.contains("approval") || normalized.contains("permission") || normalized.contains("waiting") {
            return AgentEvent(
                source: .codex,
                sessionId: sessionId,
                event: .waiting,
                status: .waiting,
                title: "Codex 等待确认",
                summary: firstPrompt ?? "需要你的审批",
                workspaceName: workspaceName,
                workspacePath: cwd,
                targetBundleId: bundleId,
                timestamp: now
            )
        }

        if normalized.contains("tool") {
            let toolName = nonEmptyString(json["tool_name"]) ?? nonEmptyString(json["toolName"]) ?? "tool"
            return AgentEvent(
                source: .codex,
                sessionId: sessionId,
                event: .toolUse,
                status: .working,
                title: "Codex 执行中",
                summary: "执行：\(friendlyToolName(toolName))",
                toolName: toolName,
                workspaceName: workspaceName,
                workspacePath: cwd,
                targetBundleId: bundleId,
                timestamp: now
            )
        }

        if normalized.contains("start") || normalized.contains("prompt") || normalized.contains("think") {
            return AgentEvent(
                source: .codex,
                sessionId: sessionId,
                event: .thinking,
                status: .thinking,
                title: "Codex 思考中",
                summary: firstPrompt ?? workspaceName.map { "处理 \($0)" } ?? "开始执行任务",
                workspaceName: workspaceName,
                workspacePath: cwd,
                targetBundleId: bundleId,
                timestamp: now
            )
        }

        // Default / `agent-turn-complete` / `Stop`
        return AgentEvent(
            source: .codex,
            sessionId: sessionId,
            event: .stop,
            status: .done,
            title: "Codex 任务完成",
            summary: firstPrompt ?? lastAssistant ?? workspaceName.map { "\($0) 任务已完成" } ?? "本轮任务已完成",
            workspaceName: workspaceName,
            workspacePath: cwd,
            terminationReason: rawType,
            fullyIdle: true,
            targetBundleId: bundleId,
            timestamp: now
        )
    }

    // MARK: - Custom / Test

    private static func parseCustom(
        json: [String: Any],
        eventHint: String?,
        targetBundleOverride: String?,
        now: Date
    ) -> AgentEvent {
        let statusRaw = nonEmptyString(json["status"]) ?? eventHint ?? "done"
        let status = AgentVisualState(rawValue: statusRaw.lowercased()) ?? .done
        let eventKind: AgentEventKind = switch status {
        case .idle: .stop
        case .thinking: .thinking
        case .working: .toolUse
        case .waiting: .waiting
        case .done: .stop
        case .error: .error
        }
        return AgentEvent(
            source: .custom,
            sessionId: nonEmptyString(json["sessionId"]) ?? "custom-session",
            event: eventKind,
            status: status,
            title: nonEmptyString(json["title"]) ?? "Agent 通知",
            summary: summarizeText(json["summary"] as? String) ?? "收到自定义测试事件",
            toolName: nonEmptyString(json["toolName"]),
            workspaceName: nonEmptyString(json["workspaceName"]),
            targetBundleId: targetBundleOverride ?? nonEmptyString(json["targetBundleId"]),
            timestamp: now
        )
    }

    // MARK: - Helpers

    private static func nonEmptyString(_ value: Any?) -> String? {
        guard let str = value as? String else { return nil }
        let trimmed = str.trimmingCharacters(in: .whitespacesAndNewlines)
        return trimmed.isEmpty ? nil : trimmed
    }

    private static func extractWorkspacePath(cwd: String?, workspacePaths: [String]?) -> String? {
        if let first = workspacePaths?.first, !first.isEmpty {
            return first
        }
        if let cwd, !cwd.isEmpty {
            return cwd
        }
        return nil
    }

    public static func summarizeText(_ raw: String?, maxLength: Int = 72) -> String? {
        guard let raw else { return nil }
        let singleLine = raw
            .replacingOccurrences(of: "\r\n", with: " ")
            .replacingOccurrences(of: "\n", with: " ")
            .replacingOccurrences(of: "\t", with: " ")
            .split(separator: " ", omittingEmptySubsequences: true)
            .joined(separator: " ")
            .trimmingCharacters(in: .whitespacesAndNewlines)
        guard !singleLine.isEmpty else { return nil }
        if singleLine.count <= maxLength {
            return singleLine
        }
        let endIndex = singleLine.index(singleLine.startIndex, offsetBy: maxLength - 1)
        return String(singleLine[..<endIndex]) + "…"
    }

    public static func friendlyToolName(_ raw: String) -> String {
        let lower = raw.lowercased()
        if lower.contains("command") || lower == "bash" || lower.contains("shell") {
            return "运行终端命令"
        }
        if lower.contains("edit") || lower.contains("write") || lower.contains("replace") {
            return "修改代码文件"
        }
        if lower.contains("read") || lower.contains("view") || lower.contains("grep") || lower.contains("find") {
            return "阅读与检索代码"
        }
        if lower.contains("browser") || lower.contains("web") || lower.contains("search") {
            return "检索网页信息"
        }
        if lower.contains("subagent") {
            return "协调子代理"
        }
        return raw
    }
}
