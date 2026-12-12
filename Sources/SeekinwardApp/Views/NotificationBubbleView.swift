import SharedProtocol
import SwiftUI

struct NotificationBubbleStackView: View {
    let notifications: [AgentNotification]
    let onOpen: (AgentNotification) -> Void
    let onDismiss: (AgentNotification) -> Void
    let onDismissAll: () -> Void

    var body: some View {
        let visibleItems = Array(notifications.prefix(3))
        VStack(alignment: .leading, spacing: 6) {
            if notifications.count > 1 {
                HStack(spacing: 6) {
                    Text("\(notifications.count) 条待处理提醒")
                        .font(.system(size: 10, weight: .semibold))
                        .foregroundStyle(.secondary)
                    Spacer()
                    Button("全部已读") {
                        onDismissAll()
                    }
                    .buttonStyle(.plain)
                    .font(.system(size: 10, weight: .medium))
                    .foregroundStyle(.secondary)
                    .padding(.horizontal, 6)
                    .padding(.vertical, 2)
                    .background(Capsule().fill(Color.white.opacity(0.08)))
                }
                .padding(.horizontal, 4)
            }

            ForEach(visibleItems) { item in
                NotificationCardView(
                    notification: item,
                    onOpen: { onOpen(item) },
                    onDismiss: { onDismiss(item) }
                )
            }

            if notifications.count > 3 {
                Text("还有 \(notifications.count - 3) 条，点击顶部菜单栏查看")
                    .font(.system(size: 10))
                    .foregroundStyle(.secondary)
                    .padding(.horizontal, 8)
            }
        }
        .frame(width: 288)
    }
}

private struct NotificationCardView: View {
    let notification: AgentNotification
    let onOpen: () -> Void
    let onDismiss: () -> Void
    @State private var hovering = false

    private var accent: Color {
        switch notification.status {
        case .error: return Color(red: 1.0, green: 0.34, blue: 0.34)
        case .waiting: return Color(red: 1.0, green: 0.72, blue: 0.18)
        default: return notification.source.accentColor
        }
    }

    private var statusSymbol: String {
        switch notification.status {
        case .error: return "exclamationmark.triangle.fill"
        case .waiting: return "hand.raised.fill"
        default: return "checkmark.circle.fill"
        }
    }

    var body: some View {
        HStack(alignment: .top, spacing: 9) {
            // Left vertical accent indicator
            RoundedRectangle(cornerRadius: 2)
                .fill(accent)
                .frame(width: 3)
                .padding(.vertical, 2)

            VStack(alignment: .leading, spacing: 4) {
                HStack(spacing: 5) {
                    Image(systemName: statusSymbol)
                        .font(.system(size: 11, weight: .bold))
                        .foregroundStyle(accent)

                    Text(notification.source.shortTag)
                        .font(.system(size: 9.5, weight: .bold, design: .monospaced))
                        .foregroundStyle(accent)
                        .padding(.horizontal, 5)
                        .padding(.vertical, 1)
                        .background(Capsule().fill(accent.opacity(0.16)))

                    Text(notification.title)
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundStyle(.primary)
                        .lineLimit(1)

                    Spacer(minLength: 4)

                    Button(action: onDismiss) {
                        Image(systemName: "xmark")
                            .font(.system(size: 9, weight: .bold))
                            .foregroundStyle(.secondary)
                            .frame(width: 18, height: 18)
                            .background(Circle().fill(Color.white.opacity(hovering ? 0.12 : 0.05)))
                    }
                    .buttonStyle(.plain)
                    .help("仅关闭提醒")
                }

                Text(notification.summary)
                    .font(.system(size: 11.5))
                    .foregroundStyle(.primary.opacity(0.86))
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)

                HStack(spacing: 6) {
                    if let ws = notification.workspaceName, !ws.isEmpty {
                        Label(ws, systemImage: "folder")
                            .font(.system(size: 10))
                            .foregroundStyle(.secondary)
                            .lineLimit(1)
                    }
                    if let dur = notification.formattedDuration {
                        Text("· \(dur)")
                            .font(.system(size: 10, design: .monospaced))
                            .foregroundStyle(.secondary)
                    }
                    Spacer()
                    Text("点击切回 ↗")
                        .font(.system(size: 10, weight: .medium))
                        .foregroundStyle(accent)
                }
            }
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 9)
        .background(
            ZStack {
                VisualEffectBackdrop(material: .hudWindow, blendingMode: .behindWindow)
                RoundedRectangle(cornerRadius: 13, style: .continuous)
                    .fill(Color.black.opacity(hovering ? 0.42 : 0.34))
            }
            .clipShape(RoundedRectangle(cornerRadius: 13, style: .continuous))
        )
        .overlay(
            RoundedRectangle(cornerRadius: 13, style: .continuous)
                .strokeBorder(accent.opacity(hovering ? 0.72 : 0.42), lineWidth: 1)
        )
        .shadow(color: .black.opacity(0.32), radius: 12, y: 5)
        .contentShape(RoundedRectangle(cornerRadius: 13, style: .continuous))
        .onHover { inside in
            withAnimation(.easeOut(duration: 0.15)) {
                hovering = inside
            }
        }
        .onTapGesture {
            onOpen()
        }
    }
}
