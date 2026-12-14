import AppKit
import Foundation
import Observation
import SharedProtocol

struct AgentSession: Identifiable, Sendable {
    let id: String // "<source>:<sessionId>"
    let source: AgentSource
    let sessionId: String
    var status: AgentVisualState
    var lastTitle: String
    var lastSummary: String
    var lastToolName: String?
    var workspaceName: String?
    var targetBundleId: String?
    var startedAt: Date
    var updatedAt: Date
}

struct AgentNotification: Identifiable, Sendable, Equatable {
    let id: UUID
    let sessionKey: String
    let source: AgentSource
    let status: AgentVisualState
    let title: String
    let summary: String
    let workspaceName: String?
    let targetBundleId: String
    let durationSeconds: TimeInterval?
    let createdAt: Date

    var formattedDuration: String? {
        guard let durationSeconds, durationSeconds >= 1 else { return nil }
        let total = Int(durationSeconds.rounded())
        if total < 60 {
            return "\(total)s"
        }
        let mins = total / 60
        let secs = total % 60
        return "\(mins)m \(secs)s"
    }
}

@Observable
@MainActor
final class AgentStateStore {
    // Live multi-session state
    var sessions: [String: AgentSession] = [:]
    /// Persistent completion/error/waiting bubbles — stay visible until clicked or dismissed!
    var unreadNotifications: [AgentNotification] = []
    /// Last 20 notifications for menu bar history.
    var recentHistory: [AgentNotification] = []

    // Layout orientation determined by panel position
    var bubbleBelow: Bool = false
    var alignLeading: Bool = false
    var isHovered: Bool = false
    var isExpandedInCapsule: Bool = false
    var isPanelHidden: Bool = false

    // Persisted user preferences
    var displayMode: DisplayMode {
        didSet {
            UserDefaults.standard.set(displayMode.rawValue, forKey: Keys.displayMode)
            onLayoutNeedsUpdate?()
        }
    }

    var robotSize: RobotSizePreset {
        didSet {
            UserDefaults.standard.set(robotSize.rawValue, forKey: Keys.robotSize)
            onLayoutNeedsUpdate?()
        }
    }

    var soundOption: SoundOption {
        didSet {
            UserDefaults.standard.set(soundOption.rawValue, forKey: Keys.soundOption)
        }
    }

    var hideInFullScreen: Bool {
        didSet {
            UserDefaults.standard.set(hideInFullScreen, forKey: Keys.hideInFullScreen)
            onFullScreenBehaviorChanged?(hideInFullScreen)
        }
    }

    var hotKeyPreset: HotKeyPreset {
        didSet {
            UserDefaults.standard.set(hotKeyPreset.rawValue, forKey: Keys.hotKeyPreset)
            onHotKeyPresetChanged?(hotKeyPreset)
        }
    }

    var autoShowOnAlertWhenHidden: Bool {
        didSet {
            UserDefaults.standard.set(autoShowOnAlertWhenHidden, forKey: Keys.autoShowOnAlertWhenHidden)
        }
    }

    /// Optional per-source bundle ID overrides for click-to-activate.
    var targetBundleOverrides: [AgentSource: String] = [:]

    var onLayoutNeedsUpdate: (() -> Void)?
    var onMenuBarNeedsUpdate: (() -> Void)?
    var onFullScreenBehaviorChanged: ((Bool) -> Void)?
    var onHotKeyPresetChanged: ((HotKeyPreset) -> Void)?
    var onAutoShowRequested: (() -> Void)?

    private var cleanupTimer: Timer?

    private enum Keys {
        static let displayMode = "Seekinward.displayMode"
        static let robotSize = "Seekinward.robotSize"
        static let soundOption = "Seekinward.soundOption"
        static let hideInFullScreen = "Seekinward.hideInFullScreen"
        static let hotKeyPreset = "Seekinward.hotKeyPreset"
        static let autoShowOnAlertWhenHidden = "Seekinward.autoShowOnAlertWhenHidden"
        static let targetPrefix = "Seekinward.targetBundle."
        static let savedOriginX = "Seekinward.originX"
        static let savedOriginY = "Seekinward.originY"
        static let hasSavedOrigin = "Seekinward.hasSavedOrigin"
    }

    init() {
        let defaults = UserDefaults.standard
        self.displayMode = DisplayMode(rawValue: defaults.string(forKey: Keys.displayMode) ?? "") ?? .pet
        self.robotSize = RobotSizePreset(rawValue: defaults.string(forKey: Keys.robotSize) ?? "") ?? .medium
        self.soundOption = SoundOption(rawValue: defaults.string(forKey: Keys.soundOption) ?? "") ?? .glass
        self.hideInFullScreen = defaults.bool(forKey: Keys.hideInFullScreen)
        self.hotKeyPreset = HotKeyPreset(rawValue: defaults.string(forKey: Keys.hotKeyPreset) ?? "") ?? .optionCommandP
        self.autoShowOnAlertWhenHidden = defaults.bool(forKey: Keys.autoShowOnAlertWhenHidden)

        for source in AgentSource.allCases {
            if let override = defaults.string(forKey: Keys.targetPrefix + source.rawValue), !override.isEmpty {
                targetBundleOverrides[source] = override
            }
        }

        cleanupTimer = Timer.scheduledTimer(withTimeInterval: 30, repeats: true) { [weak self] _ in
            Task { @MainActor [weak self] in
                self?.expireStaleActiveSessions()
            }
        }
    }

    // MARK: - Derived Visual State

    var activeSessions: [AgentSession] {
        sessions.values
            .filter { $0.status == .thinking || $0.status == .working || $0.status == .waiting }
            .sorted { $0.updatedAt > $1.updatedAt }
    }

    /// Priority: error > waiting > done (unread) > working > thinking > idle
    var effectiveVisualState: AgentVisualState {
        if unreadNotifications.contains(where: { $0.status == .error }) {
            return .error
        }
        if unreadNotifications.contains(where: { $0.status == .waiting }) {
            return .waiting
        }
        if !unreadNotifications.isEmpty {
            return .done
        }
        if activeSessions.contains(where: { $0.status == .working }) {
            return .working
        }
        if activeSessions.contains(where: { $0.status == .thinking }) {
            return .thinking
        }
        return .idle
    }

    var primarySource: AgentSource {
        if let firstUnread = unreadNotifications.first {
            return firstUnread.source
        }
        if let firstActive = activeSessions.first {
            return firstActive.source
        }
        return .antigravity
    }

    var capsuleStatusText: String {
        if let first = unreadNotifications.first {
            if unreadNotifications.count > 1 {
                return "\(unreadNotifications.count) 个任务待查看"
            }
            switch first.status {
            case .error: return "任务出错 · 点击查看"
            case .waiting: return "等待你的确认"
            default: return "任务已完成 · 点击查看"
            }
        }
        if let active = activeSessions.first {
            if activeSessions.count > 1 {
                return "\(activeSessions.count) 个任务进行中"
            }
            if active.status == .working, let tool = active.lastToolName {
                return HookAdapter.friendlyToolName(tool)
            }
            return active.status == .working ? "执行工具中..." : "思考中..."
        }
        return "待命中"
    }

    var liveActivitySubtitle: String? {
        guard unreadNotifications.isEmpty, let active = activeSessions.first else { return nil }
        if active.status == .working, let tool = active.lastToolName {
            return "\(active.source.shortTag) · \(HookAdapter.friendlyToolName(tool))"
        }
        return "\(active.source.shortTag) · 思考中..."
    }

    var shouldShowBubbleStack: Bool {
        !unreadNotifications.isEmpty
    }

    // MARK: - Event Handling

    func handleIncomingEvent(_ event: AgentEvent, bypassFrontmostSuppression: Bool = false) {
        let key = "\(event.source.rawValue):\(event.sessionId)"
        let now = event.timestamp

        let existing = sessions[key]
        let isFreshTurn = (existing == nil) || (existing?.status == .idle) || (existing?.status == .done) || (existing?.status == .error)
        let startedAt = isFreshTurn ? now : (existing?.startedAt ?? now)

        var session = AgentSession(
            id: key,
            source: event.source,
            sessionId: event.sessionId,
            status: event.status,
            lastTitle: event.title,
            lastSummary: event.summary,
            lastToolName: event.toolName ?? existing?.lastToolName,
            workspaceName: event.workspaceName ?? existing?.workspaceName,
            targetBundleId: event.targetBundleId ?? existing?.targetBundleId,
            startedAt: startedAt,
            updatedAt: now
        )

        switch event.status {
        case .thinking, .working:
            sessions[key] = session
            // If this exact session starts a new turn, clear any old unread bubble for the same session.
            unreadNotifications.removeAll { $0.sessionKey == key }

        case .idle:
            sessions[key] = session
            // User canceled or explicitly reset — clear active/unread for this session.
            unreadNotifications.removeAll { $0.sessionKey == key }

        case .done, .error, .waiting:
            let duration: TimeInterval? = existing.map { max(0, now.timeIntervalSince($0.startedAt)) }
            let resolvedBundle = targetBundleId(for: event.source, fallback: event.targetBundleId)
            let notification = AgentNotification(
                id: UUID(),
                sessionKey: key,
                source: event.source,
                status: event.status,
                title: event.title,
                summary: event.summary,
                workspaceName: event.workspaceName,
                targetBundleId: resolvedBundle,
                durationSeconds: duration,
                createdAt: now
            )

            recentHistory.insert(notification, at: 0)
            if recentHistory.count > 20 {
                recentHistory.removeLast(recentHistory.count - 20)
            }

            // Skip popup & sound when the user is already focused inside the target app (e.g. Antigravity).
            if !bypassFrontmostSuppression && isTargetAppFrontmost(bundleId: resolvedBundle) {
                session.status = .idle
                sessions[key] = session
                clearUnreadMatching(bundleId: resolvedBundle)
                onLayoutNeedsUpdate?()
                onMenuBarNeedsUpdate?()
                return
            }

            // Keep only one active alert bubble: any incoming alert overwrites the previous one.
            for replaced in unreadNotifications where replaced.sessionKey != key {
                if var prevSession = sessions[replaced.sessionKey],
                   prevSession.status == .done || prevSession.status == .error || prevSession.status == .waiting
                {
                    prevSession.status = .idle
                    sessions[replaced.sessionKey] = prevSession
                }
            }
            sessions[key] = session
            unreadNotifications = [notification]

            if isPanelHidden && (autoShowOnAlertWhenHidden || bypassFrontmostSuppression) {
                onAutoShowRequested?()
            }

            SoundPlayer.play(soundOption)
        }

        onLayoutNeedsUpdate?()
        onMenuBarNeedsUpdate?()
    }

    func handleActivatedApplication(bundleIdentifier: String?) {
        guard let bundleIdentifier, !bundleIdentifier.isEmpty else { return }
        if clearUnreadMatching(bundleId: bundleIdentifier) {
            onLayoutNeedsUpdate?()
            onMenuBarNeedsUpdate?()
        }
    }

    private func isTargetAppFrontmost(bundleId: String) -> Bool {
        guard !bundleId.isEmpty else { return false }
        return NSWorkspace.shared.frontmostApplication?.bundleIdentifier == bundleId
    }

    @discardableResult
    private func clearUnreadMatching(bundleId: String) -> Bool {
        let matching = unreadNotifications.filter { $0.targetBundleId == bundleId }
        guard !matching.isEmpty else { return false }
        unreadNotifications.removeAll { $0.targetBundleId == bundleId }
        for item in matching {
            if var session = sessions[item.sessionKey],
               session.status == .done || session.status == .error || session.status == .waiting
            {
                session.status = .idle
                sessions[item.sessionKey] = session
            }
        }
        return true
    }

    func acknowledgeAndActivate(_ notification: AgentNotification) {
        let bundle = targetBundleId(for: notification.source, fallback: notification.targetBundleId)
        dismiss(notification)
        WindowActivator.activate(bundleIdentifier: bundle, fallbackSource: notification.source)
    }

    func dismiss(_ notification: AgentNotification) {
        unreadNotifications.removeAll { $0.id == notification.id }
        if var session = sessions[notification.sessionKey],
           session.status == .done || session.status == .error || session.status == .waiting
        {
            session.status = .idle
            sessions[notification.sessionKey] = session
        }
        onLayoutNeedsUpdate?()
        onMenuBarNeedsUpdate?()
    }

    func dismissAllUnread() {
        let keys = Set(unreadNotifications.map(\.sessionKey))
        unreadNotifications.removeAll()
        for key in keys {
            if var session = sessions[key] {
                session.status = .idle
                sessions[key] = session
            }
        }
        onLayoutNeedsUpdate?()
        onMenuBarNeedsUpdate?()
    }

    func activatePrimaryOrAntigravity() {
        if let first = unreadNotifications.first {
            acknowledgeAndActivate(first)
            return
        }
        if let active = activeSessions.first {
            let bundle = targetBundleId(for: active.source, fallback: active.targetBundleId)
            WindowActivator.activate(bundleIdentifier: bundle, fallbackSource: active.source)
            return
        }
        let bundle = targetBundleId(for: .antigravity, fallback: nil)
        WindowActivator.activate(bundleIdentifier: bundle, fallbackSource: .antigravity)
    }

    func setTargetBundle(_ bundleId: String, for source: AgentSource) {
        targetBundleOverrides[source] = bundleId
        UserDefaults.standard.set(bundleId, forKey: Keys.targetPrefix + source.rawValue)
    }

    func targetBundleId(for source: AgentSource, fallback: String?) -> String {
        if let override = targetBundleOverrides[source], !override.isEmpty {
            return override
        }
        if let fallback, !fallback.isEmpty {
            return fallback
        }
        return source.defaultBundleIdentifier
    }

    // MARK: - Saved Window Origin

    func saveOrigin(_ origin: CGPoint) {
        let defaults = UserDefaults.standard
        defaults.set(Double(origin.x), forKey: Keys.savedOriginX)
        defaults.set(Double(origin.y), forKey: Keys.savedOriginY)
        defaults.set(true, forKey: Keys.hasSavedOrigin)
    }

    func loadSavedOrigin() -> CGPoint? {
        let defaults = UserDefaults.standard
        guard defaults.bool(forKey: Keys.hasSavedOrigin) else { return nil }
        return CGPoint(
            x: defaults.double(forKey: Keys.savedOriginX),
            y: defaults.double(forKey: Keys.savedOriginY)
        )
    }

    // MARK: - Simulation & Housekeeping

    func triggerTestEvent(source: AgentSource = .antigravity, status: AgentVisualState) {
        let sessionId = "demo-\(source.rawValue)"
        let eventKind: AgentEventKind = switch status {
        case .idle: .stop
        case .thinking: .thinking
        case .working: .toolUse
        case .waiting: .waiting
        case .done: .stop
        case .error: .error
        }
        let title: String = switch status {
        case .done: "\(source.displayName) 任务完成"
        case .error: "\(source.displayName) 任务出错"
        case .waiting: "\(source.displayName) 等待审批"
        case .working: "\(source.displayName) 执行中"
        case .thinking: "\(source.displayName) 思考中"
        case .idle: "\(source.displayName) 已复位"
        }
        let summary: String = switch status {
        case .done: "小机器人 Seekinward 已完成原生桌面通知验证，点击气泡直接回到窗口"
        case .error: "示例报错：单元测试 exit status 1，点击切回排查"
        case .waiting: "请求运行终端命令 `swift test`，等你确认"
        case .working: "正在运行终端命令并验证编译..."
        case .thinking: "正在分析架构与代码变更..."
        case .idle: "待命中"
        }
        let event = AgentEvent(
            source: source,
            sessionId: sessionId,
            event: eventKind,
            status: status,
            title: title,
            summary: summary,
            toolName: status == .working ? "run_command" : nil,
            workspaceName: "Seekinward",
            targetBundleId: targetBundleId(for: source, fallback: nil)
        )
        handleIncomingEvent(event, bypassFrontmostSuppression: true)
    }

    private func expireStaleActiveSessions() {
        let cutoff = Date().addingTimeInterval(-600) // 10 minutes
        var changed = false
        for (key, var session) in sessions {
            if (session.status == .thinking || session.status == .working) && session.updatedAt < cutoff {
                session.status = .idle
                sessions[key] = session
                changed = true
            }
        }
        if changed {
            onLayoutNeedsUpdate?()
            onMenuBarNeedsUpdate?()
        }
    }
}
