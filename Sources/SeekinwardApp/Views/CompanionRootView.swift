import SharedProtocol
import SwiftUI

struct CompanionRootView: View {
    @Bindable var store: AgentStateStore
    let onDockPreset: (DockPreset) -> Void

    private var horizontalAlignment: HorizontalAlignment {
        store.alignLeading ? .leading : .trailing
    }

    var body: some View {
        VStack(alignment: horizontalAlignment, spacing: 8) {
            if !store.bubbleBelow {
                overlayContent
            }

            mainCompanion

            if store.bubbleBelow {
                overlayContent
            }
        }
        .padding(8)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: frameAlignment)
        .onHover { hovering in
            store.isHovered = hovering
        }
        .contextMenu {
            Button(store.displayMode == .pet ? "切换为极简悬浮胶囊" : "切换为像素小机器人") {
                store.displayMode = (store.displayMode == .pet) ? .capsule : .pet
            }

            if !store.unreadNotifications.isEmpty {
                Button("全部标为已读") {
                    store.dismissAllUnread()
                }
            }

            Divider()

            Menu("快速停靠位置") {
                ForEach(DockPreset.allCases) { preset in
                    Button(preset.label) {
                        onDockPreset(preset)
                    }
                }
            }

            Menu("模拟测试事件") {
                Button("模拟 Antigravity 完成") {
                    store.triggerTestEvent(source: .antigravity, status: .done)
                }
                Button("模拟 Antigravity 思考中") {
                    store.triggerTestEvent(source: .antigravity, status: .thinking)
                }
                Button("模拟 Claude 等待审批") {
                    store.triggerTestEvent(source: .claude, status: .waiting)
                }
                Button("模拟 Codex 报错") {
                    store.triggerTestEvent(source: .codex, status: .error)
                }
            }
        }
    }

    private var frameAlignment: Alignment {
        switch (store.bubbleBelow, store.alignLeading) {
        case (true, true): return .topLeading
        case (true, false): return .topTrailing
        case (false, true): return .bottomLeading
        case (false, false): return .bottomTrailing
        }
    }

    @ViewBuilder
    private var overlayContent: some View {
        if store.shouldShowBubbleStack {
            NotificationBubbleStackView(
                notifications: store.unreadNotifications,
                onOpen: { store.acknowledgeAndActivate($0) },
                onDismiss: { store.dismiss($0) },
                onDismissAll: { store.dismissAllUnread() }
            )
            .transition(.scale(scale: 0.92, anchor: store.bubbleBelow ? .top : .bottom).combined(with: .opacity))
        } else if store.displayMode == .pet, let liveText = store.liveActivitySubtitle {
            HStack(spacing: 5) {
                Circle()
                    .fill(store.primarySource.accentColor)
                    .frame(width: 6, height: 6)
                Text(liveText)
                    .font(.system(size: 10.5, weight: .medium))
                    .foregroundStyle(.primary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 9)
            .padding(.vertical, 4)
            .background(
                ZStack {
                    VisualEffectBackdrop(material: .hudWindow, blendingMode: .behindWindow)
                    Capsule().fill(Color.black.opacity(0.32))
                }
                .clipShape(Capsule())
            )
            .overlay(Capsule().strokeBorder(Color.white.opacity(0.16), lineWidth: 0.8))
            .shadow(color: .black.opacity(0.22), radius: 6, y: 2)
        }
    }

    @ViewBuilder
    private var mainCompanion: some View {
        switch store.displayMode {
        case .pet:
            PixelRobotView(
                state: store.effectiveVisualState,
                accentColor: store.primarySource.accentColor,
                size: store.robotSize.points,
                unreadCount: store.unreadNotifications.count,
                isHovered: store.isHovered
            )
            .contentShape(Rectangle())
            .onTapGesture(count: 2) {
                store.activatePrimaryOrAntigravity()
            }
            .help("拖拽停靠边缘或刘海 · 双击唤起窗口 · 右键切换形态")

        case .capsule:
            CapsuleStatusView(
                state: store.effectiveVisualState,
                primarySource: store.primarySource,
                statusText: store.capsuleStatusText,
                unreadCount: store.unreadNotifications.count,
                isHovered: store.isHovered,
                onTap: {
                    store.activatePrimaryOrAntigravity()
                }
            )
            .help("拖拽停靠刘海下方或角落 · 点击唤起窗口 · 右键切换形态")
        }
    }
}
