import AppKit
import Foundation
import SharedProtocol
import SwiftUI

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    private let store = AgentStateStore()
    private var panel: FloatingPanel!
    private var statusItem: NSStatusItem!
    private var socketServer: SocketServer?
    private var workspaceObserver: NSObjectProtocol?

    func applicationDidFinishLaunching(_ notification: Notification) {
        setupPanel()
        setupMenuBar()
        setupCallbacks()
        observeFrontmostAppChanges()
        startSocketServer()

        panel.setHideInFullScreen(store.hideInFullScreen)
        updatePanelSize()

        if let saved = store.loadSavedOrigin() {
            panel.moveProgrammatically(to: saved)
        } else {
            panel.dock(to: .bottomRight, mode: store.displayMode)
        }
        panel.orderFrontRegardless()
        rebuildMenu()
    }

    func applicationWillTerminate(_ notification: Notification) {
        if let workspaceObserver {
            NSWorkspace.shared.notificationCenter.removeObserver(workspaceObserver)
            self.workspaceObserver = nil
        }
        socketServer?.stop()
    }

    private func observeFrontmostAppChanges() {
        workspaceObserver = NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.didActivateApplicationNotification,
            object: nil,
            queue: .main
        ) { [weak self] notification in
            let app = notification.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication
            let bundleId = app?.bundleIdentifier
            Task { @MainActor [weak self] in
                self?.store.handleActivatedApplication(bundleIdentifier: bundleId)
            }
        }
    }

    // MARK: - Window & UI Setup

    private func setupPanel() {
        let initialSize = desiredPanelSize()
        panel = FloatingPanel(contentRect: NSRect(origin: .zero, size: initialSize))
        panel.delegate = self

        let rootView = CompanionRootView(store: store) { [weak self] preset in
            guard let self else { return }
            self.panel.dock(to: preset, mode: self.store.displayMode)
        }
        let hostingView = NSHostingView(rootView: rootView)
        hostingView.wantsLayer = true
        hostingView.layer?.backgroundColor = NSColor.clear.cgColor
        panel.contentView = hostingView

        panel.onSnapComplete = { [weak self] origin, alignment in
            guard let self else { return }
            self.store.bubbleBelow = alignment.bubbleBelow
            self.store.alignLeading = alignment.alignLeading
            self.store.saveOrigin(origin)
        }
    }

    private func setupCallbacks() {
        store.onLayoutNeedsUpdate = { [weak self] in
            self?.updatePanelSize()
        }
        store.onMenuBarNeedsUpdate = { [weak self] in
            self?.rebuildMenu()
        }
        store.onFullScreenBehaviorChanged = { [weak self] hide in
            self?.panel.setHideInFullScreen(hide)
        }
    }

    private func startSocketServer() {
        let server = SocketServer { [weak self] event in
            Task { @MainActor [weak self] in
                self?.store.handleIncomingEvent(event)
            }
        }
        do {
            try server.start()
            self.socketServer = server
        } catch {
            NSLog("[Seekinward] Failed to start socket server: \(error)")
        }
    }

    private func desiredPanelSize() -> NSSize {
        let padding: CGFloat = 16
        let companionWidth: CGFloat
        let companionHeight: CGFloat

        switch store.displayMode {
        case .pet:
            companionWidth = store.robotSize.points + 12
            companionHeight = store.robotSize.points + 8
        case .capsule:
            companionWidth = 224
            companionHeight = 40
        }

        if store.shouldShowBubbleStack {
            let bubbleWidth: CGFloat = 296
            let cardHeight: CGFloat = 92
            return NSSize(
                width: max(companionWidth, bubbleWidth) + padding,
                height: companionHeight + 10 + cardHeight + padding
            )
        }

        if store.displayMode == .pet && store.liveActivitySubtitle != nil {
            return NSSize(
                width: max(companionWidth, 184) + padding,
                height: companionHeight + 34 + padding
            )
        }

        return NSSize(
            width: companionWidth + padding,
            height: companionHeight + padding
        )
    }

    private func updatePanelSize() {
        guard panel != nil else { return }
        let targetSize = desiredPanelSize()
        // Keep the companion anchored at the corner/edge it is docked to!
        let alignBottom = !store.bubbleBelow
        let alignRight = !store.alignLeading
        panel.setWindowSizeKeepingAnchor(targetSize, alignBottom: alignBottom, alignRight: alignRight)
    }

    // MARK: - NSWindowDelegate

    func windowDidMove(_ notification: Notification) {
        panel.scheduleSnapAfterUserDrag(mode: store.displayMode)
    }

    // MARK: - Menu Bar

    private func setupMenuBar() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        updateStatusItemAppearance()
    }

    private func updateStatusItemAppearance() {
        guard let button = statusItem.button else { return }
        let symbolName: String = switch store.effectiveVisualState {
        case .error: "exclamationmark.bubble.fill"
        case .waiting: "hand.raised.fill"
        case .done: "sparkles"
        case .working, .thinking: "cpu.fill"
        case .idle: "cpu"
        }
        if let image = NSImage(systemSymbolName: symbolName, accessibilityDescription: "Seekinward") {
            image.isTemplate = true
            button.image = image
        }
        let unread = store.unreadNotifications.count
        button.title = unread > 0 ? " \(unread)" : ""
    }

    private func rebuildMenu() {
        updateStatusItemAppearance()
        let menu = NSMenu()

        // Status Header
        let statusTitle = "状态：\(store.capsuleStatusText)"
        let statusMenuItem = NSMenuItem(title: statusTitle, action: nil, keyEquivalent: "")
        statusMenuItem.isEnabled = false
        menu.addItem(statusMenuItem)

        if !store.unreadNotifications.isEmpty {
            let clearItem = NSMenuItem(
                title: "清除当前提醒气泡",
                action: #selector(clearAllUnread),
                keyEquivalent: ""
            )
            clearItem.target = self
            menu.addItem(clearItem)
        }

        menu.addItem(.separator())

        // Display Mode
        let modeHeader = NSMenuItem(title: "显示形态", action: nil, keyEquivalent: "")
        modeHeader.isEnabled = false
        menu.addItem(modeHeader)

        for mode in DisplayMode.allCases {
            let item = NSMenuItem(title: mode.label, action: #selector(selectDisplayMode(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = mode.rawValue
            item.state = (store.displayMode == mode) ? .on : .off
            menu.addItem(item)
        }

        // Robot Size Submenu
        let sizeMenu = NSMenu()
        for preset in RobotSizePreset.allCases {
            let item = NSMenuItem(title: preset.label, action: #selector(selectRobotSize(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = preset.rawValue
            item.state = (store.robotSize == preset) ? .on : .off
            sizeMenu.addItem(item)
        }
        let sizeRoot = NSMenuItem(title: "小机器人尺寸", action: nil, keyEquivalent: "")
        sizeRoot.submenu = sizeMenu
        menu.addItem(sizeRoot)

        // Dock Presets Submenu
        let dockMenu = NSMenu()
        for preset in DockPreset.allCases {
            let item = NSMenuItem(title: preset.label, action: #selector(selectDockPreset(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = preset.rawValue
            dockMenu.addItem(item)
        }
        let dockRoot = NSMenuItem(title: "快速停靠位置", action: nil, keyEquivalent: "")
        dockRoot.submenu = dockMenu
        menu.addItem(dockRoot)

        // Sound Submenu
        let soundMenu = NSMenu()
        for opt in SoundOption.allCases {
            let item = NSMenuItem(title: opt.label, action: #selector(selectSoundOption(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = opt.rawValue
            item.state = (store.soundOption == opt) ? .on : .off
            soundMenu.addItem(item)
        }
        let soundRoot = NSMenuItem(title: "提示音效 (\(store.soundOption.label))", action: nil, keyEquivalent: "")
        soundRoot.submenu = soundMenu
        menu.addItem(soundRoot)

        // Target App Mapping Submenu
        let targetRootMenu = NSMenu()
        for source in [AgentSource.antigravity, .claude, .codex] {
            let sub = NSMenu()
            let currentTarget = store.targetBundleId(for: source, fallback: nil)
            for app in TargetAppOption.commonOptions {
                let item = NSMenuItem(title: app.label, action: #selector(selectTargetApp(_:)), keyEquivalent: "")
                item.target = self
                item.representedObject = ["source": source.rawValue, "bundleId": app.bundleId]
                item.state = (currentTarget == app.bundleId) ? .on : .off
                sub.addItem(item)
            }
            let srcItem = NSMenuItem(title: source.displayName, action: nil, keyEquivalent: "")
            srcItem.submenu = sub
            targetRootMenu.addItem(srcItem)
        }
        let targetRoot = NSMenuItem(title: "点击气泡唤起应用", action: nil, keyEquivalent: "")
        targetRoot.submenu = targetRootMenu
        menu.addItem(targetRoot)

        // Fullscreen toggle
        let fsItem = NSMenuItem(title: "全屏应用时自动隐藏", action: #selector(toggleHideInFullScreen), keyEquivalent: "")
        fsItem.target = self
        fsItem.state = store.hideInFullScreen ? .on : .off
        menu.addItem(fsItem)

        menu.addItem(.separator())

        // Recent Notifications History
        let historyMenu = NSMenu()
        if store.recentHistory.isEmpty {
            let empty = NSMenuItem(title: "暂无历史记录", action: nil, keyEquivalent: "")
            empty.isEnabled = false
            historyMenu.addItem(empty)
        } else {
            let df = DateFormatter()
            df.dateFormat = "HH:mm:ss"
            for entry in store.recentHistory.prefix(10) {
                let label = "[\(entry.source.shortTag)] \(df.string(from: entry.createdAt)) · \(entry.summary)"
                let item = NSMenuItem(title: label, action: #selector(openHistoryItem(_:)), keyEquivalent: "")
                item.target = self
                item.representedObject = entry.id.uuidString
                historyMenu.addItem(item)
            }
        }
        let historyRoot = NSMenuItem(title: "最近通知记录", action: nil, keyEquivalent: "")
        historyRoot.submenu = historyMenu
        menu.addItem(historyRoot)

        // Test Events Submenu
        let testMenu = NSMenu()
        let testSpecs: [(String, AgentSource, AgentVisualState)] = [
            ("Antigravity · 任务完成", .antigravity, .done),
            ("Antigravity · 思考中", .antigravity, .thinking),
            ("Antigravity · 执行工具", .antigravity, .working),
            ("Claude Code · 等待审批", .claude, .waiting),
            ("Codex · 任务出错", .codex, .error)
        ]
        for (title, src, state) in testSpecs {
            let item = NSMenuItem(title: title, action: #selector(triggerTest(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = ["source": src.rawValue, "status": state.rawValue]
            testMenu.addItem(item)
        }
        let testRoot = NSMenuItem(title: "模拟测试通知", action: nil, keyEquivalent: "")
        testRoot.submenu = testMenu
        menu.addItem(testRoot)

        menu.addItem(.separator())

        let togglePanelItem = NSMenuItem(
            title: panel.isVisible ? "隐藏桌面悬浮窗" : "显示桌面悬浮窗",
            action: #selector(togglePanelVisibility),
            keyEquivalent: "h"
        )
        togglePanelItem.target = self
        menu.addItem(togglePanelItem)

        let quitItem = NSMenuItem(title: "退出 Seekinward", action: #selector(quitApp), keyEquivalent: "q")
        quitItem.target = self
        menu.addItem(quitItem)

        statusItem.menu = menu
    }

    // MARK: - Actions

    @objc private func clearAllUnread() {
        store.dismissAllUnread()
    }

    @objc private func selectDisplayMode(_ sender: NSMenuItem) {
        guard let raw = sender.representedObject as? String, let mode = DisplayMode(rawValue: raw) else { return }
        store.displayMode = mode
        rebuildMenu()
    }

    @objc private func selectRobotSize(_ sender: NSMenuItem) {
        guard let raw = sender.representedObject as? String, let size = RobotSizePreset(rawValue: raw) else { return }
        store.robotSize = size
        rebuildMenu()
    }

    @objc private func selectDockPreset(_ sender: NSMenuItem) {
        guard let raw = sender.representedObject as? String, let preset = DockPreset(rawValue: raw) else { return }
        panel.dock(to: preset, mode: store.displayMode)
    }

    @objc private func selectSoundOption(_ sender: NSMenuItem) {
        guard let raw = sender.representedObject as? String, let opt = SoundOption(rawValue: raw) else { return }
        store.soundOption = opt
        SoundPlayer.play(opt)
        rebuildMenu()
    }

    @objc private func selectTargetApp(_ sender: NSMenuItem) {
        guard let dict = sender.representedObject as? [String: String],
              let srcRaw = dict["source"],
              let source = AgentSource(rawValue: srcRaw),
              let bundleId = dict["bundleId"]
        else { return }
        store.setTargetBundle(bundleId, for: source)
        rebuildMenu()
    }

    @objc private func toggleHideInFullScreen() {
        store.hideInFullScreen.toggle()
        rebuildMenu()
    }

    @objc private func openHistoryItem(_ sender: NSMenuItem) {
        guard let idStr = sender.representedObject as? String,
              let uuid = UUID(uuidString: idStr),
              let entry = store.recentHistory.first(where: { $0.id == uuid })
        else { return }
        store.acknowledgeAndActivate(entry)
    }

    @objc private func triggerTest(_ sender: NSMenuItem) {
        guard let dict = sender.representedObject as? [String: String],
              let srcRaw = dict["source"],
              let statusRaw = dict["status"],
              let source = AgentSource(rawValue: srcRaw),
              let status = AgentVisualState(rawValue: statusRaw)
        else { return }
        store.triggerTestEvent(source: source, status: status)
    }

    @objc private func togglePanelVisibility() {
        if panel.isVisible {
            panel.orderOut(nil)
        } else {
            panel.orderFrontRegardless()
        }
        rebuildMenu()
    }

    @objc private func quitApp() {
        NSApplication.shared.terminate(nil)
    }
}
