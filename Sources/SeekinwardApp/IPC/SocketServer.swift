import Darwin
import Foundation
import SharedProtocol

/// Local Unix Domain Socket server (0600 permissions) that receives newline-delimited
/// `AgentEvent` JSON payloads from `seekinward-hook`.
final class SocketServer: @unchecked Sendable {
    private let socketPath: String
    private let queue = DispatchQueue(label: "com.seekinward.socket.server", qos: .utility)
    private let onEvent: @Sendable (AgentEvent) -> Void

    private var serverFD: Int32 = -1
    private var acceptSource: DispatchSourceRead?

    init(
        socketPath: String = SeekinwardPaths.socketPath,
        onEvent: @escaping @Sendable (AgentEvent) -> Void
    ) {
        self.socketPath = socketPath
        self.onEvent = onEvent
    }

    func start() throws {
        try SeekinwardPaths.ensureSupportDirectory()

        // Remove any stale socket file left over from a previous run.
        unlink(socketPath)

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

        // Non-blocking listen socket so accept loop never blocks the dispatch queue.
        let flags = fcntl(fd, F_GETFL, 0)
        _ = fcntl(fd, F_SETFL, flags | O_NONBLOCK)

        withUnsafeMutableBytes(of: &addr.sun_path) { buffer in
            buffer.initializeMemory(as: UInt8.self, repeating: 0)
            for (index, byte) in pathBytes.enumerated() {
                buffer[index] = byte
            }
        }

        let addrLen = socklen_t(MemoryLayout<sockaddr_un>.size)
        let bindResult = withUnsafePointer(to: &addr) { ptr in
            ptr.withMemoryRebound(to: sockaddr.self, capacity: 1) { sockPtr in
                Darwin.bind(fd, sockPtr, addrLen)
            }
        }
        guard bindResult == 0 else {
            let err = errno
            Darwin.close(fd)
            throw SocketClientError.connectFailed(err)
        }

        // Restrict socket access to the current user only.
        _ = chmod(socketPath, 0o600)

        guard Darwin.listen(fd, 32) == 0 else {
            let err = errno
            Darwin.close(fd)
            throw SocketClientError.connectFailed(err)
        }

        self.serverFD = fd

        let source = DispatchSource.makeReadSource(fileDescriptor: fd, queue: queue)
        source.setEventHandler { [weak self] in
            self?.acceptPendingConnections()
        }
        source.setCancelHandler { [weak self] in
            guard let self else { return }
            if self.serverFD >= 0 {
                Darwin.close(self.serverFD)
                self.serverFD = -1
            }
            unlink(self.socketPath)
        }
        self.acceptSource = source
        source.resume()
    }

    func stop() {
        queue.sync {
            acceptSource?.cancel()
            acceptSource = nil
        }
    }

    private func acceptPendingConnections() {
        while serverFD >= 0 {
            let clientFD = Darwin.accept(serverFD, nil, nil)
            if clientFD < 0 {
                if errno == EAGAIN || errno == EWOULDBLOCK {
                    break
                }
                break
            }
            handleClient(fd: clientFD)
        }
    }

    private func handleClient(fd: Int32) {
        defer { Darwin.close(fd) }

        var tv = timeval(tv_sec: 0, tv_usec: 250_000)
        _ = setsockopt(fd, SOL_SOCKET, SO_RCVTIMEO, &tv, socklen_t(MemoryLayout<timeval>.size))

        var collected = Data()
        var buffer = [UInt8](repeating: 0, count: 4096)
        let maxBytes = 256 * 1024

        while collected.count < maxBytes {
            let count = Darwin.read(fd, &buffer, buffer.count)
            if count > 0 {
                collected.append(contentsOf: buffer[0..<count])
            } else {
                break
            }
        }

        guard !collected.isEmpty else { return }
        let decoder = AgentEvent.makeDecoder()
        let lines = collected.split(separator: 0x0A)
        for lineSlice in lines where !lineSlice.isEmpty {
            let lineData = Data(lineSlice)
            if let event = try? decoder.decode(AgentEvent.self, from: lineData) {
                onEvent(event)
            }
        }
    }
}
