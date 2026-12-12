import Carbon
import Foundation

/// Registers a system-wide macOS global hotkey via Carbon `RegisterEventHotKey`.
/// Does NOT require Accessibility or Input Monitoring permissions.
@MainActor
final class GlobalHotKeyManager {
    static let shared = GlobalHotKeyManager()

    var onTrigger: (() -> Void)?

    private var hotKeyRef: EventHotKeyRef?
    private var eventHandlerRef: EventHandlerRef?
    private let hotKeySignature: OSType = 0x534B5744 // 'SKWD'
    private let hotKeyID: UInt32 = 1

    private init() {
        installEventHandler()
    }

    func register(preset: HotKeyPreset) {
        unregister()
        guard let spec = preset.carbonSpec else { return }

        var ref: EventHotKeyRef?
        let id = EventHotKeyID(signature: hotKeySignature, id: hotKeyID)
        let status = RegisterEventHotKey(
            spec.keyCode,
            spec.modifiers,
            id,
            GetApplicationEventTarget(),
            0,
            &ref
        )
        if status == noErr {
            hotKeyRef = ref
        } else {
            NSLog("[Seekinward] RegisterEventHotKey failed for \(preset.rawValue) with status \(status)")
        }
    }

    func unregister() {
        if let hotKeyRef {
            UnregisterEventHotKey(hotKeyRef)
            self.hotKeyRef = nil
        }
    }

    private func installEventHandler() {
        var eventType = EventTypeSpec(
            eventClass: OSType(kEventClassKeyboard),
            eventKind: UInt32(kEventHotKeyPressed)
        )

        let callback: EventHandlerUPP = { _, event, _ in
            var pressedID = EventHotKeyID()
            let status = GetEventParameter(
                event,
                EventParamName(kEventParamDirectObject),
                EventParamType(typeEventHotKeyID),
                nil,
                MemoryLayout<EventHotKeyID>.size,
                nil,
                &pressedID
            )
            if status == noErr && pressedID.signature == 0x534B5744 && pressedID.id == 1 {
                DispatchQueue.main.async {
                    MainActor.assumeIsolated {
                        GlobalHotKeyManager.shared.onTrigger?()
                    }
                }
            }
            return noErr
        }

        InstallEventHandler(
            GetApplicationEventTarget(),
            callback,
            1,
            &eventType,
            nil,
            &eventHandlerRef
        )
    }
}
