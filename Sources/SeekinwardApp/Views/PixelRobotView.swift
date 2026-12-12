import AppKit
import SharedProtocol
import SwiftUI

/// Pure SwiftUI Canvas 16x16 pixel-art robot with crisp nearest-neighbor rendering
/// and adaptive animation cadence (near-zero CPU when idle).
struct PixelRobotView: View {
    let state: AgentVisualState
    let accentColor: Color
    let size: CGFloat
    let unreadCount: Int
    let isHovered: Bool

    var body: some View {
        let interval: TimeInterval = (state == .idle && !isHovered) ? 0.75 : 0.16
        TimelineView(.periodic(from: .now, by: interval)) { timeline in
            let tick = Int(timeline.date.timeIntervalSinceReferenceDate / interval)
            ZStack(alignment: .topTrailing) {
                Canvas { context, canvasSize in
                    drawRobot(context: &context, canvasSize: canvasSize, tick: tick)
                }
                .frame(width: size, height: size)
                .shadow(color: Color.black.opacity(0.28), radius: 6, x: 0, y: 4)

                if unreadCount > 0 {
                    Text(unreadCount > 9 ? "9+" : "\(unreadCount)")
                        .font(.system(size: max(10, size * 0.16), weight: .bold, design: .rounded))
                        .foregroundStyle(.white)
                        .padding(.horizontal, 5)
                        .padding(.vertical, 2)
                        .background(
                            Capsule()
                                .fill(state == .error ? Color.red : accentColor)
                                .shadow(color: .black.opacity(0.3), radius: 2, y: 1)
                        )
                        .offset(x: 4, y: -2)
                }
            }
            .scaleEffect(isHovered ? 1.05 : 1.0)
            .animation(.spring(response: 0.25, dampingFraction: 0.7), value: isHovered)
        }
    }

    private func drawRobot(context: inout GraphicsContext, canvasSize: CGSize, tick: Int) {
        let grid = 16
        let cell = floor(min(canvasSize.width, canvasSize.height) / CGFloat(grid))
        let originX = floor((canvasSize.width - cell * CGFloat(grid)) / 2)
        let originY = floor((canvasSize.height - cell * CGFloat(grid)) / 2)

        // Vertical bobbing offset per state
        let bobPixels: CGFloat = switch state {
        case .idle:
            (tick % 6 == 0 || tick % 6 == 1) ? -0.35 : 0
        case .thinking:
            sin(Double(tick) * 0.65) > 0 ? -0.5 : 0
        case .working:
            (tick % 2 == 0) ? -0.4 : 0.2
        case .waiting:
            sin(Double(tick) * 0.5) * 0.45
        case .done:
            [0.0, -1.2, -1.8, -1.0, 0.0, -0.5][tick % 6]
        case .error:
            0
        }

        let shakePixels: CGFloat = (state == .error && tick % 4 < 2) ? (tick % 2 == 0 ? -0.45 : 0.45) : 0

        func px(_ x: Int, _ y: Int, _ color: Color, w: Int = 1, h: Int = 1) {
            let rect = CGRect(
                x: originX + (CGFloat(x) + shakePixels) * cell,
                y: originY + (CGFloat(y) + bobPixels) * cell,
                width: CGFloat(w) * cell + 0.35,
                height: CGFloat(h) * cell + 0.35
            )
            context.fill(Path(rect), with: .color(color))
        }

        // Palette
        let outline = Color(red: 0.11, green: 0.13, blue: 0.18)
        let bodyLight = Color(red: 0.90, green: 0.94, blue: 0.99)
        let bodyMid = Color(red: 0.76, green: 0.83, blue: 0.93)
        let bodyShade = Color(red: 0.56, green: 0.64, blue: 0.78)
        let visorBg = Color(red: 0.10, green: 0.14, blue: 0.22)
        let visorRim = Color(red: 0.22, green: 0.28, blue: 0.40)

        let glowColor: Color = switch state {
        case .error: Color(red: 1.0, green: 0.30, blue: 0.30)
        case .waiting: Color(red: 1.0, green: 0.78, blue: 0.20)
        case .done: Color(red: 0.22, green: 0.92, blue: 0.58)
        default: accentColor
        }

        // Subtle ground shadow (does not bob)
        let shadowRect = CGRect(
            x: originX + 3.5 * cell,
            y: originY + 14.8 * cell,
            width: 9 * cell,
            height: 1.0 * cell
        )
        context.fill(Path(ellipseIn: shadowRect), with: .color(Color.black.opacity(0.22)))

        // Antenna stem & glowing bulb
        let antennaPulse = (state == .thinking || state == .working || state == .done || state == .waiting)
            ? (tick % 4 < 2)
            : (tick % 10 == 0)
        px(7, 2, outline, w: 2, h: 1)
        px(7, 1, antennaPulse ? glowColor : glowColor.opacity(0.55), w: 2, h: 1)
        if antennaPulse {
            px(6, 1, glowColor.opacity(0.28))
            px(9, 1, glowColor.opacity(0.28))
            px(7, 0, glowColor.opacity(0.28), w: 2, h: 1)
        }

        // Head outline (rows 3..10, cols 2..13)
        px(3, 3, outline, w: 10, h: 1)
        px(2, 4, outline, w: 1, h: 6)
        px(13, 4, outline, w: 1, h: 6)
        px(3, 10, outline, w: 10, h: 1)

        // Side ear pods
        px(1, 6, outline, w: 1, h: 2)
        px(14, 6, outline, w: 1, h: 2)
        px(2, 6, glowColor.opacity(0.85), w: 1, h: 2)
        px(13, 6, glowColor.opacity(0.85), w: 1, h: 2)

        // Head fill + shading
        px(3, 4, bodyLight, w: 10, h: 1)
        px(3, 5, bodyMid, w: 10, h: 4)
        px(3, 9, bodyShade, w: 10, h: 1)

        // Face visor
        px(4, 5, visorRim, w: 8, h: 4)
        px(4, 5, visorBg, w: 8, h: 3)
        px(5, 8, visorBg, w: 6, h: 1)

        // Eyes & expressions
        switch state {
        case .idle:
            let blinking = (tick % 11 == 0)
            if blinking {
                px(5, 6, glowColor, w: 2, h: 1)
                px(9, 6, glowColor, w: 2, h: 1)
            } else {
                px(5, 5, glowColor, w: 2, h: 2)
                px(9, 5, glowColor, w: 2, h: 2)
                px(5, 5, .white)
                px(9, 5, .white)
            }
            // Tiny smile pixel
            px(7, 8, glowColor.opacity(0.65), w: 2, h: 1)

        case .thinking:
            let shift = [0, 1, 1, 0, -1, -1][tick % 6]
            let leftEyeX = max(4, min(6, 5 + shift))
            let rightEyeX = max(8, min(10, 9 + shift))
            px(leftEyeX, 6, glowColor, w: 2, h: 1)
            px(rightEyeX, 6, glowColor, w: 2, h: 1)
            // Animated thinking dots across mouth
            let dotX = 6 + (tick % 4)
            px(dotX, 8, .white)

        case .working:
            // Focused visor scanning bar
            let scanX = 4 + (tick % 7)
            px(5, 6, glowColor, w: 2, h: 1)
            px(9, 6, glowColor, w: 2, h: 1)
            px(scanX, 7, Color.white.opacity(0.9), w: 2, h: 1)

        case .waiting:
            // Wide curious eyes + bouncing yellow ?
            px(5, 5, glowColor, w: 2, h: 2)
            px(9, 5, glowColor, w: 2, h: 2)
            px(7, 8, glowColor, w: 2, h: 1)
            if tick % 4 < 3 {
                px(13, 1, glowColor, w: 2, h: 1)
                px(14, 2, glowColor)
                px(13, 3, glowColor)
                px(13, 4, glowColor)
            }

        case .done:
            // Happy ^ ^ eyes + bright smile + pixel confetti
            px(5, 6, glowColor)
            px(6, 5, glowColor)
            px(9, 5, glowColor)
            px(10, 6, glowColor)
            px(6, 8, glowColor, w: 4, h: 1)
            // Sparkle confetti around head
            let cOffset = tick % 3
            px(1, 2 + cOffset, Color(red: 1.0, green: 0.84, blue: 0.25))
            px(14, 1 + (2 - cOffset), Color(red: 0.35, green: 0.85, blue: 1.0))
            px(2, 11 - cOffset, Color(red: 1.0, green: 0.45, blue: 0.65))
            px(13, 10 + (cOffset % 2), Color(red: 0.30, green: 0.95, blue: 0.62))

        case .error:
            // X X eyes + rising smoke pixels
            px(5, 5, glowColor)
            px(6, 6, glowColor)
            px(6, 5, glowColor)
            px(5, 6, glowColor)
            px(9, 5, glowColor)
            px(10, 6, glowColor)
            px(10, 5, glowColor)
            px(9, 6, glowColor)
            px(6, 8, glowColor, w: 4, h: 1)
            // Smoke puff
            let smokeY = max(0, 2 - (tick % 3))
            px(11 + (tick % 2), smokeY, Color.gray.opacity(0.65), w: 2, h: 1)
        }

        // Body torso (rows 11..13, cols 4..11)
        px(4, 11, outline, w: 8, h: 3)
        px(5, 11, bodyMid, w: 6, h: 2)
        px(5, 13, bodyShade, w: 6, h: 1)

        // Glowing chest core
        px(7, 11, glowColor, w: 2, h: 2)
        px(7, 11, Color.white.opacity(0.75))

        // Little arms (animated when working or done!)
        if state == .done {
            // Arms raised in celebration!
            px(3, 10, outline)
            px(2, 9, bodyLight)
            px(12, 10, outline)
            px(13, 9, bodyLight)
        } else if state == .working {
            // Typing alternating arms
            let leftUp = (tick % 2 == 0)
            px(3, leftUp ? 11 : 12, bodyLight)
            px(12, leftUp ? 12 : 11, bodyLight)
        } else {
            px(3, 12, bodyShade)
            px(12, 12, bodyShade)
        }

        // Feet (row 14)
        px(5, 14, outline, w: 2, h: 1)
        px(9, 14, outline, w: 2, h: 1)
    }
}
