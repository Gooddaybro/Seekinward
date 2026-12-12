import AppKit
import Carbon
import Foundation
import SharedProtocol
import SwiftUI

public enum DisplayMode: String, CaseIterable, Identifiable, Sendable {
    case pet
    case capsule

    public var id: String { rawValue }

    public var label: String {
        switch self {
        case .pet: return "像素小机器人"
        case .capsule: return "极简悬浮胶囊"
        }
    }
}

public enum RobotSizePreset: String, CaseIterable, Identifiable, Sendable {
    case small
    case medium
    case large

    public var id: String { rawValue }

    public var label: String {
        switch self {
        case .small: return "小 (56pt)"
        case .medium: return "中 (72pt)"
        case .large: return "大 (88pt)"
        }
    }

    public var points: CGFloat {
        switch self {
        case .small: return 56
        case .medium: return 72
        case .large: return 88
        }
    }
}

public enum SoundOption: String, CaseIterable, Identifiable, Sendable {
    case glass = "Glass"
    case pop = "Pop"
    case tink = "Tink"
    case hero = "Hero"
    case ping = "Ping"
    case submarine = "Submarine"
    case mute = "Mute"

    public var id: String { rawValue }

    public var label: String {
        self == .mute ? "静音" : rawValue
    }
}

public enum HotKeyPreset: String, CaseIterable, Identifiable, Sendable {
    case optionCommandP
    case controlOptionS
    case optionShiftS
    case disabled

    public var id: String { rawValue }

    public var shortDisplay: String {
        switch self {
        case .optionCommandP: return "⌥⌘P"
        case .controlOptionS: return "⌃⌥S"
        case .optionShiftS: return "⌥⇧S"
        case .disabled: return "无"
        }
    }

    public var label: String {
        switch self {
        case .optionCommandP: return "⌥⌘P（推荐，同 Codex）"
        case .controlOptionS: return "⌃⌥S"
        case .optionShiftS: return "⌥⇧S"
        case .disabled: return "关闭全局快捷键"
        }
    }

    public var carbonSpec: (keyCode: UInt32, modifiers: UInt32)? {
        switch self {
        case .optionCommandP:
            return (UInt32(kVK_ANSI_P), UInt32(optionKey | cmdKey))
        case .controlOptionS:
            return (UInt32(kVK_ANSI_S), UInt32(controlKey | optionKey))
        case .optionShiftS:
            return (UInt32(kVK_ANSI_S), UInt32(optionKey | shiftKey))
        case .disabled:
            return nil
        }
    }
}

public enum DockPreset: String, CaseIterable, Identifiable, Sendable {
    case bottomRight
    case notchRight
    case notchLeft
    case topRight
    case bottomLeft

    public var id: String { rawValue }

    public var label: String {
        switch self {
        case .bottomRight: return "停靠右下角"
        case .notchRight: return "贴近刘海右侧"
        case .notchLeft: return "贴近刘海左侧"
        case .topRight: return "停靠右上角"
        case .bottomLeft: return "停靠左下角"
        }
    }
}

public struct TargetAppOption: Identifiable, Hashable, Sendable {
    public let bundleId: String
    public let label: String
    public var id: String { bundleId }

    public static let commonOptions: [TargetAppOption] = [
        TargetAppOption(bundleId: "com.google.antigravity", label: "Antigravity"),
        TargetAppOption(bundleId: "com.anthropic.claudefordesktop", label: "Claude Desktop"),
        TargetAppOption(bundleId: "com.openai.chat", label: "ChatGPT / Codex"),
        TargetAppOption(bundleId: "com.apple.Terminal", label: "Terminal"),
        TargetAppOption(bundleId: "com.googlecode.iterm2", label: "iTerm2"),
        TargetAppOption(bundleId: "com.microsoft.VSCode", label: "VS Code")
    ]
}

extension AgentSource {
    public var accentColor: Color {
        switch self {
        case .antigravity: return Color(red: 0.24, green: 0.62, blue: 1.0)
        case .codex: return Color(red: 0.16, green: 0.80, blue: 0.56)
        case .claude: return Color(red: 0.95, green: 0.52, blue: 0.28)
        case .custom: return Color(red: 0.66, green: 0.48, blue: 1.0)
        }
    }
}
