import AppKit
import Foundation

/// Borderless, transparent, non-activating floating NSPanel that supports smooth dragging
/// and magnetic snapping to screen edges and the MacBook Air camera notch.
@MainActor
final class FloatingPanel: NSPanel {
    var onSnapComplete: ((NSPoint, EdgeAlignment) -> Void)?
    private var dragMonitorWorkItem: DispatchWorkItem?
    private var isProgrammaticMove = false

    struct EdgeAlignment: Equatable {
        var bubbleBelow: Bool
        var alignLeading: Bool
    }

    init(contentRect: NSRect) {
        super.init(
            contentRect: contentRect,
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )

        isFloatingPanel = true
        level = .floating
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        hidesOnDeactivate = false
        isMovableByWindowBackground = true
        ignoresMouseEvents = false
        animationBehavior = .none
    }

    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }

    func setHideInFullScreen(_ hide: Bool) {
        if hide {
            collectionBehavior = [.canJoinAllSpaces, .stationary]
        } else {
            collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        }
    }

    func setWindowSizeKeepingAnchor(_ newSize: NSSize, alignBottom: Bool, alignRight: Bool) {
        let oldFrame = frame
        let newX = alignRight ? (oldFrame.maxX - newSize.width) : oldFrame.minX
        let newY = alignBottom ? oldFrame.minY : (oldFrame.maxY - newSize.height)
        var target = NSRect(x: newX, y: newY, width: newSize.width, height: newSize.height)

        if let screen = screen ?? NSScreen.main {
            let bounds = screen.frame
            target.origin.x = max(bounds.minX + 6, min(target.origin.x, bounds.maxX - target.width - 6))
            target.origin.y = max(bounds.minY + 6, min(target.origin.y, bounds.maxY - target.height - 6))
        }

        guard abs(target.origin.x - oldFrame.origin.x) > 0.5
            || abs(target.origin.y - oldFrame.origin.y) > 0.5
            || abs(target.width - oldFrame.width) > 0.5
            || abs(target.height - oldFrame.height) > 0.5
        else { return }

        isProgrammaticMove = true
        setFrame(target, display: true, animate: false)
        isProgrammaticMove = false
    }

    func moveProgrammatically(to origin: NSPoint) {
        isProgrammaticMove = true
        setFrameOrigin(origin)
        isProgrammaticMove = false
        updateWindowLevelForPosition()
        onSnapComplete?(frame.origin, computeAlignment())
    }

    func dock(to preset: DockPreset, mode: DisplayMode) {
        guard let screen = screen ?? NSScreen.main else { return }
        let visible = screen.visibleFrame
        let full = screen.frame
        let margin: CGFloat = 18
        let size = frame.size

        let targetOrigin: NSPoint
        switch preset {
        case .bottomRight:
            targetOrigin = NSPoint(x: visible.maxX - size.width - margin, y: visible.minY + margin)
        case .bottomLeft:
            targetOrigin = NSPoint(x: visible.minX + margin, y: visible.minY + margin)
        case .topRight:
            targetOrigin = NSPoint(x: visible.maxX - size.width - margin, y: visible.maxY - size.height - margin)
        case .notchRight:
            if let notch = notchRect(for: screen) {
                if mode == .capsule {
                    // Center capsule neatly right underneath the camera notch
                    targetOrigin = NSPoint(
                        x: notch.midX - size.width / 2,
                        y: notch.minY - size.height - 6
                    )
                } else {
                    // Perch robot right at the bottom-right corner of the notch
                    targetOrigin = NSPoint(
                        x: min(notch.maxX + 4, full.maxX - size.width - 8),
                        y: notch.minY - size.height - 2
                    )
                }
            } else {
                targetOrigin = NSPoint(x: visible.midX - size.width / 2, y: visible.maxY - size.height - 8)
            }
        case .notchLeft:
            if let notch = notchRect(for: screen) {
                if mode == .capsule {
                    targetOrigin = NSPoint(
                        x: notch.midX - size.width / 2,
                        y: notch.minY - size.height - 6
                    )
                } else {
                    targetOrigin = NSPoint(
                        x: max(notch.minX - size.width - 4, full.minX + 8),
                        y: notch.minY - size.height - 2
                    )
                }
            } else {
                targetOrigin = NSPoint(x: visible.midX - size.width / 2, y: visible.maxY - size.height - 8)
            }
        }

        moveProgrammatically(to: targetOrigin)
    }

    func scheduleSnapAfterUserDrag(mode: DisplayMode) {
        guard !isProgrammaticMove else { return }
        dragMonitorWorkItem?.cancel()
        let item = DispatchWorkItem { [weak self] in
            self?.performMagneticSnap(mode: mode)
        }
        dragMonitorWorkItem = item
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.16, execute: item)
    }

    func computeAlignment() -> EdgeAlignment {
        guard let screen = screen ?? NSScreen.main else {
            return EdgeAlignment(bubbleBelow: false, alignLeading: false)
        }
        let bubbleBelow = frame.midY > screen.frame.midY
        let alignLeading = frame.midX < screen.frame.midX
        return EdgeAlignment(bubbleBelow: bubbleBelow, alignLeading: alignLeading)
    }

    private func performMagneticSnap(mode: DisplayMode) {
        guard let screen = screen ?? NSScreen.main else { return }
        let visible = screen.visibleFrame
        let threshold: CGFloat = 28
        let edgeInset: CGFloat = 14

        var origin = frame.origin
        var snapped = false

        // 1. Check magnetic snap to MacBook notch first
        if let notch = notchRect(for: screen) {
            let nearTopBand = abs(frame.maxY - notch.minY) < 42 || frame.maxY > visible.maxY - 24
            if nearTopBand {
                if mode == .capsule, abs(frame.midX - notch.midX) < 90 {
                    origin.x = notch.midX - frame.width / 2
                    origin.y = notch.minY - frame.height - 6
                    snapped = true
                } else if abs(frame.minX - notch.maxX) < 46 {
                    origin.x = notch.maxX + 4
                    origin.y = notch.minY - frame.height - 2
                    snapped = true
                } else if abs(frame.maxX - notch.minX) < 46 {
                    origin.x = notch.minX - frame.width - 4
                    origin.y = notch.minY - frame.height - 2
                    snapped = true
                }
            }
        }

        // 2. Otherwise snap to outer screen edges
        if !snapped {
            if abs(origin.x - visible.minX) < threshold {
                origin.x = visible.minX + edgeInset
                snapped = true
            } else if abs((origin.x + frame.width) - visible.maxX) < threshold {
                origin.x = visible.maxX - frame.width - edgeInset
                snapped = true
            }

            if abs(origin.y - visible.minY) < threshold {
                origin.y = visible.minY + edgeInset
                snapped = true
            } else if abs((origin.y + frame.height) - visible.maxY) < threshold {
                origin.y = visible.maxY - frame.height - edgeInset
                snapped = true
            }
        }

        // Keep comfortably on screen
        origin.x = max(visible.minX + 6, min(origin.x, visible.maxX - frame.width - 6))
        origin.y = max(visible.minY + 6, min(origin.y, screen.frame.maxY - frame.height - 6))

        if snapped {
            NSHapticFeedbackManager.defaultPerformer.perform(.alignment, performanceTime: .now)
            isProgrammaticMove = true
            NSAnimationContext.runAnimationGroup { ctx in
                ctx.duration = 0.16
                ctx.timingFunction = CAMediaTimingFunction(name: .easeOut)
                self.animator().setFrameOrigin(origin)
            } completionHandler: { [weak self] in
                Task { @MainActor in
                    guard let self else { return }
                    self.isProgrammaticMove = false
                    self.updateWindowLevelForPosition()
                    self.onSnapComplete?(self.frame.origin, self.computeAlignment())
                }
            }
        } else {
            updateWindowLevelForPosition()
            onSnapComplete?(origin, computeAlignment())
        }
    }

    private func updateWindowLevelForPosition() {
        guard let screen = screen ?? NSScreen.main else { return }
        if frame.maxY >= screen.visibleFrame.maxY - 8 {
            level = .statusBar
        } else {
            level = .floating
        }
    }

    private func notchRect(for screen: NSScreen) -> NSRect? {
        let topInset = screen.safeAreaInsets.top
        guard topInset > 0,
              let left = screen.auxiliaryTopLeftArea,
              let right = screen.auxiliaryTopRightArea
        else {
            return nil
        }
        let width = right.minX - left.maxX
        guard width > 0 else { return nil }
        return NSRect(
            x: left.maxX,
            y: screen.frame.maxY - topInset,
            width: width,
            height: topInset
        )
    }
}
