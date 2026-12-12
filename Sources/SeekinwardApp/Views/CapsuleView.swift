import AppKit
import SharedProtocol
import SwiftUI

struct VisualEffectBackdrop: NSViewRepresentable {
    let material: NSVisualEffectView.Material
    let blendingMode: NSVisualEffectView.BlendingMode

    init(
        material: NSVisualEffectView.Material = .hudWindow,
        blendingMode: NSVisualEffectView.BlendingMode = .behindWindow
    ) {
        self.material = material
        self.blendingMode = blendingMode
    }

    func makeNSView(context: Context) -> NSVisualEffectView {
        let view = NSVisualEffectView()
        view.material = material
        view.blendingMode = blendingMode
        view.state = .active
        view.wantsLayer = true
        return view
    }

    func updateNSView(_ nsView: NSVisualEffectView, context: Context) {
        nsView.material = material
        nsView.blendingMode = blendingMode
    }
}

/// Minimalist notch/island-style floating capsule view.
struct CapsuleStatusView: View {
    let state: AgentVisualState
    let primarySource: AgentSource
    let statusText: String
    let unreadCount: Int
    let isHovered: Bool
    let onTap: () -> Void

    var body: some View {
        HStack(spacing: 8) {
            // Mini pixel robot icon inside the pill
            PixelRobotView(
                state: state,
                accentColor: primarySource.accentColor,
                size: 22,
                unreadCount: 0,
                isHovered: false
            )

            // Source pill tag
            Text(primarySource.shortTag)
                .font(.system(size: 10, weight: .bold, design: .monospaced))
                .foregroundStyle(primarySource.accentColor)
                .padding(.horizontal, 5)
                .padding(.vertical, 2)
                .background(
                    Capsule().fill(primarySource.accentColor.opacity(0.16))
                )

            // Status summary
            Text(statusText)
                .font(.system(size: 12, weight: .medium))
                .foregroundStyle(.primary)
                .lineLimit(1)
                .truncationMode(.tail)

            Spacer(minLength: 2)

            if unreadCount > 0 {
                Text("\(unreadCount)")
                    .font(.system(size: 10, weight: .bold, design: .rounded))
                    .foregroundStyle(.white)
                    .padding(.horizontal, 6)
                    .padding(.vertical, 2)
                    .background(
                        Capsule().fill(state == .error ? Color.red : primarySource.accentColor)
                    )
            } else {
                Circle()
                    .fill(statusDotColor)
                    .frame(width: 7, height: 7)
            }
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 6)
        .frame(minWidth: 178, maxWidth: 230, minHeight: 34)
        .background(
            ZStack {
                VisualEffectBackdrop(material: .hudWindow, blendingMode: .behindWindow)
                Capsule()
                    .fill(Color.black.opacity(0.28))
            }
            .clipShape(Capsule())
        )
        .overlay(
            Capsule()
                .strokeBorder(borderColor, lineWidth: unreadCount > 0 ? 1.2 : 0.8)
        )
        .shadow(color: .black.opacity(0.28), radius: 10, y: 4)
        .scaleEffect(isHovered ? 1.02 : 1.0)
        .animation(.spring(response: 0.25, dampingFraction: 0.78), value: isHovered)
        .contentShape(Capsule())
        .onTapGesture {
            onTap()
        }
    }

    private var statusDotColor: Color {
        switch state {
        case .idle: return .secondary.opacity(0.5)
        case .thinking: return primarySource.accentColor
        case .working: return .cyan
        case .waiting: return .orange
        case .done: return .green
        case .error: return .red
        }
    }

    private var borderColor: Color {
        if state == .error {
            return Color.red.opacity(0.75)
        }
        if unreadCount > 0 {
            return primarySource.accentColor.opacity(0.75)
        }
        return Color.white.opacity(0.18)
    }
}
