import Darwin
import Foundation
import SharedProtocol

var passed = 0
var failed = 0

@MainActor
func check(_ name: String, _ body: () throws -> Void) {
    do {
        try body()
        passed += 1
        print("  [PASS] \(name)")
    } catch {
        failed += 1
        print("  [FAIL] \(name): \(error)")
    }
}

struct AssertionError: Error, CustomStringConvertible {
    let description: String
}

func expect(_ condition: Bool, _ message: String) throws {
    if !condition {
        throw AssertionError(description: message)
    }
}

print("Running Seekinward SharedProtocol & IPC Tests...")

check("Antigravity Stop normal completion maps to done") {
    let json = """
    {
      "conversationId": "conv-123",
      "workspacePaths": ["/Users/dev/Seekinward"],
      "lastUserInput": "Fix the login bug and run tests",
      "hookEventName": "Stop",
      "terminationReason": "NO_TOOL_CALL",
      "fullyIdle": true
    }
    """
    guard let event = HookAdapter.parse(source: .antigravity, payloadData: Data(json.utf8)) else {
        throw AssertionError(description: "Expected non-nil event")
    }
    try expect(event.source == .antigravity, "source mismatch")
    try expect(event.sessionId == "conv-123", "sessionId mismatch")
    try expect(event.status == .done, "status should be done")
    try expect(event.workspaceName == "Seekinward", "workspaceName mismatch")
    try expect(event.summary == "Fix the login bug and run tests", "summary mismatch")
    try expect(event.targetBundleId == "com.google.antigravity", "bundleId mismatch")
}

check("Antigravity Stop with USER_CANCELED maps to idle") {
    let json = #"{"conversationId":"conv-456","hookEventName":"Stop","terminationReason":"USER_CANCELED"}"#
    guard let event = HookAdapter.parse(source: .antigravity, payloadData: Data(json.utf8)) else {
        throw AssertionError(description: "Expected non-nil event")
    }
    try expect(event.status == .idle, "status should be idle")
}

check("Antigravity Stop with ERROR maps to error") {
    let json = #"{"conversationId":"conv-789","hookEventName":"Stop","terminationReason":"ERROR","error":"rate limit exceeded"}"#
    guard let event = HookAdapter.parse(source: .antigravity, payloadData: Data(json.utf8)) else {
        throw AssertionError(description: "Expected non-nil event")
    }
    try expect(event.status == .error, "status should be error")
    try expect(event.summary == "rate limit exceeded", "summary mismatch")
}

check("Antigravity PostToolUse extracts friendly tool name") {
    let json = #"{"conversationId":"conv-tool","hookEventName":"PostToolUse","toolCall":{"id":"t1","name":"run_command","args":{"CommandLine":"swift test"}}}"#
    guard let event = HookAdapter.parse(source: .antigravity, payloadData: Data(json.utf8)) else {
        throw AssertionError(description: "Expected non-nil event")
    }
    try expect(event.status == .working, "status should be working")
    try expect(event.toolName == "run_command", "toolName mismatch")
    try expect(event.summary.contains("运行终端命令"), "summary should contain friendly name")
}

check("Claude Code Notification permission prompt maps to waiting") {
    let json = #"{"session_id":"claude-s1","cwd":"/Users/dev/App","type":"permission_prompt","message":"Claude needs permission to run Bash"}"#
    guard let event = HookAdapter.parse(source: .claude, eventHint: "Notification", payloadData: Data(json.utf8)) else {
        throw AssertionError(description: "Expected non-nil event")
    }
    try expect(event.source == .claude, "source mismatch")
    try expect(event.status == .waiting, "status should be waiting")
    try expect(event.title == "Claude Code 等待审批", "title mismatch")
}

check("Claude Code Stop ignores stop_hook_active re-entry") {
    let json = #"{"session_id":"claude-s2","stop_hook_active":true}"#
    let event = HookAdapter.parse(source: .claude, eventHint: "Stop", payloadData: Data(json.utf8))
    try expect(event == nil, "should ignore duplicate stop hook")
}

check("Codex legacy notify JSON payload parses cleanly") {
    let json = #"{"type":"agent-turn-complete","thread-id":"th-99","cwd":"/Users/dev/CodexProj","input-messages":["Refactor parser module"],"last-assistant-message":"Done refactoring."}"#
    guard let event = HookAdapter.parse(source: .codex, payloadData: Data(json.utf8)) else {
        throw AssertionError(description: "Expected non-nil event")
    }
    try expect(event.source == .codex, "source mismatch")
    try expect(event.sessionId == "th-99", "sessionId mismatch")
    try expect(event.status == .done, "status should be done")
    try expect(event.summary == "Refactor parser module", "summary mismatch")
}

check("Malformed JSON fails open cleanly") {
    guard let event = HookAdapter.parse(source: .antigravity, eventHint: "Stop", payloadData: Data("not-json".utf8)) else {
        throw AssertionError(description: "Expected fallback event")
    }
    try expect(event.status == .done, "fallback status should be done")
}

check("UnixSocketClient fails fast when socket does not exist") {
    let start = Date()
    let event = AgentEvent(
        source: .antigravity,
        sessionId: "test",
        event: .stop,
        status: .done,
        title: "Done",
        summary: "Test"
    )
    var didThrow = false
    do {
        try UnixSocketClient.send(
            event: event,
            socketPath: "/tmp/seekinward-nonexistent-\(UUID().uuidString).sock",
            timeoutMs: 100
        )
    } catch {
        didThrow = true
    }
    try expect(didThrow, "expected connect error")
    try expect(Date().timeIntervalSince(start) < 0.5, "should fail fast")
}

check("UnixSocketClient round-trip over real AF_UNIX socket") {
    let sockPath = "/tmp/ab-test-\(getpid()).sock"
    unlink(sockPath)
    defer { unlink(sockPath) }

    let serverFD = Darwin.socket(AF_UNIX, SOCK_STREAM, 0)
    try expect(serverFD >= 0, "failed to create server socket")
    defer { Darwin.close(serverFD) }

    var addr = sockaddr_un()
    addr.sun_family = sa_family_t(AF_UNIX)
    let pathBytes = Array(sockPath.utf8)
    withUnsafeMutableBytes(of: &addr.sun_path) { buf in
        buf.initializeMemory(as: UInt8.self, repeating: 0)
        for (i, b) in pathBytes.enumerated() { buf[i] = b }
    }
    let bindRes = withUnsafePointer(to: &addr) { ptr in
        ptr.withMemoryRebound(to: sockaddr.self, capacity: 1) {
            Darwin.bind(serverFD, $0, socklen_t(MemoryLayout<sockaddr_un>.size))
        }
    }
    try expect(bindRes == 0, "bind failed")
    try expect(Darwin.listen(serverFD, 4) == 0, "listen failed")

    let expected = AgentEvent(
        source: .antigravity,
        sessionId: "roundtrip-1",
        event: .stop,
        status: .done,
        title: "Antigravity 任务完成",
        summary: "Round-trip socket ok"
    )

    let group = DispatchGroup()
    group.enter()
    DispatchQueue.global().async {
        try? UnixSocketClient.send(event: expected, socketPath: sockPath, timeoutMs: 250)
        group.leave()
    }

    let clientFD = Darwin.accept(serverFD, nil, nil)
    try expect(clientFD >= 0, "accept failed")
    defer { Darwin.close(clientFD) }

    var received = Data()
    var buf = [UInt8](repeating: 0, count: 4096)
    while true {
        let n = Darwin.read(clientFD, &buf, buf.count)
        if n > 0 { received.append(contentsOf: buf[0..<n]) } else { break }
    }
    group.wait()

    let line = Data(received.split(separator: 0x0A).first ?? Data())
    let decoded = try AgentEvent.makeDecoder().decode(AgentEvent.self, from: line)
    try expect(decoded.sessionId == expected.sessionId, "decoded sessionId mismatch")
    try expect(decoded.summary == expected.summary, "decoded summary mismatch")
}

print("\nSummary: \(passed) passed, \(failed) failed")
exit(failed == 0 ? 0 : 1)
