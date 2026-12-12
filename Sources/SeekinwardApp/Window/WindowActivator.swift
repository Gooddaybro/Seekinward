import AppKit
import Foundation
import SharedProtocol

@MainActor
enum WindowActivator {
    /// Reliably brings the target application to the foreground even when invoked
    /// from a non-activating LSUIElement floating panel on macOS 14–26.
    static func activate(bundleIdentifier: String, fallbackSource: AgentSource) {
        let candidates = orderedCandidates(primary: bundleIdentifier, source: fallbackSource)

        for candidate in candidates {
            if let running = NSRunningApplication.runningApplications(withBundleIdentifier: candidate).first {
                running.unhide()
                let activated = running.activate(options: [.activateAllWindows])
                if let appURL = running.bundleURL {
                    let config = NSWorkspace.OpenConfiguration()
                    config.activates = true
                    NSWorkspace.shared.openApplication(at: appURL, configuration: config)
                } else if !activated {
                    // Best-effort fallback
                    _ = running.activate()
                }
                return
            }
        }

        // Not currently running — try launching the primary app URL.
        for candidate in candidates {
            if let appURL = NSWorkspace.shared.urlForApplication(withBundleIdentifier: candidate) {
                let config = NSWorkspace.OpenConfiguration()
                config.activates = true
                NSWorkspace.shared.openApplication(at: appURL, configuration: config)
                return
            }
        }
    }

    private static func orderedCandidates(primary: String, source: AgentSource) -> [String] {
        var list: [String] = []
        if !primary.isEmpty {
            list.append(primary)
        }
        let defaultId = source.defaultBundleIdentifier
        if !list.contains(defaultId) {
            list.append(defaultId)
        }
        switch source {
        case .antigravity:
            break
        case .claude:
            for extra in ["com.anthropic.claudefordesktop", "com.microsoft.VSCode", "com.googlecode.iterm2", "com.apple.Terminal"] where !list.contains(extra) {
                list.append(extra)
            }
        case .codex:
            for extra in ["com.openai.chat", "com.microsoft.VSCode", "com.googlecode.iterm2", "com.apple.Terminal"] where !list.contains(extra) {
                list.append(extra)
            }
        case .custom:
            for extra in ["com.apple.Terminal", "com.microsoft.VSCode"] where !list.contains(extra) {
                list.append(extra)
            }
        }
        return list
    }
}
