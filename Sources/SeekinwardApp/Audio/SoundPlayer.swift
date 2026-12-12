import AppKit
import Foundation

@MainActor
enum SoundPlayer {
    static func play(_ option: SoundOption) {
        guard option != .mute else { return }
        if let sound = NSSound(named: NSSound.Name(option.rawValue)) {
            sound.stop()
            sound.play()
            return
        }
        let path = "/System/Library/Sounds/\(option.rawValue).aiff"
        if FileManager.default.fileExists(atPath: path), let sound = NSSound(contentsOfFile: path, byReference: true) {
            sound.play()
        }
    }
}
