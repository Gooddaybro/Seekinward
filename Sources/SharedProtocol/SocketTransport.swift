import Darwin
import Foundation

public enum SocketClientError: Error {
    case pathTooLong
    case socketCreationFailed(Int32)
    case connectFailed(Int32)
    case writeFailed(Int32)
}

/// Ultra-fast fire-and-forget Unix Domain Socket client for `seekinward-hook`.
/// Completes in < 2ms when connected, or fails fast within `timeoutMs` so hooks never stall agents.
public enum UnixSocketClient {
    public static func send(
        event: AgentEvent,
        socketPath: String = SeekinwardPaths.socketPath,
        timeoutMs: Int = 100
    ) throws {
        var payload = try AgentEvent.makeEncoder().encode(event)
        payload.append(0x0A) // newline-delimited JSON
        try sendRaw(data: payload, socketPath: socketPath, timeoutMs: timeoutMs)
    }

    public static func sendRaw(
        data: Data,
        socketPath: String,
        timeoutMs: Int = 100
    ) throws {
        var addr = sockaddr_un()
        addr.sun_family = sa_family_t(AF_UNIX)
        let maxLen = MemoryLayout.size(ofValue: addr.sun_path)
        let pathBytes = Array(socketPath.utf8)
        guard pathBytes.count < maxLen else {
            throw SocketClientError.pathTooLong
        }

        let fd = Darwin.socket(AF_UNIX, SOCK_STREAM, 0)
        guard fd >= 0 else {
            throw SocketClientError.socketCreationFailed(errno)
        }
        defer { Darwin.close(fd) }

        // Prevent SIGPIPE from crashing the CLI if the server closes early.
        var noSigPipe: Int32 = 1
        _ = setsockopt(fd, SOL_SOCKET, SO_NOSIGPIPE, &noSigPipe, socklen_t(MemoryLayout<Int32>.size))

        var tv = timeval(
            tv_sec: timeoutMs / 1000,
            tv_usec: __darwin_suseconds_t((timeoutMs % 1000) * 1000)
        )
        _ = setsockopt(fd, SOL_SOCKET, SO_SNDTIMEO, &tv, socklen_t(MemoryLayout<timeval>.size))
        _ = setsockopt(fd, SOL_SOCKET, SO_RCVTIMEO, &tv, socklen_t(MemoryLayout<timeval>.size))

        withUnsafeMutableBytes(of: &addr.sun_path) { buffer in
            buffer.initializeMemory(as: UInt8.self, repeating: 0)
            for (index, byte) in pathBytes.enumerated() {
                buffer[index] = byte
            }
        }

        let addrLen = socklen_t(MemoryLayout<sockaddr_un>.size)
        let connectResult = withUnsafePointer(to: &addr) { ptr in
            ptr.withMemoryRebound(to: sockaddr.self, capacity: 1) { sockPtr in
                Darwin.connect(fd, sockPtr, addrLen)
            }
        }
        guard connectResult == 0 else {
            throw SocketClientError.connectFailed(errno)
        }

        try data.withUnsafeBytes { rawBuffer in
            guard let basePtr = rawBuffer.baseAddress else { return }
            var totalWritten = 0
            while totalWritten < data.count {
                let written = Darwin.write(fd, basePtr.advanced(by: totalWritten), data.count - totalWritten)
                if written <= 0 {
                    throw SocketClientError.writeFailed(errno)
                }
                totalWritten += written
            }
        }
    }
}
