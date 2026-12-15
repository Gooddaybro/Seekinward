using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using Seekinward.SharedProtocol;
using Xunit;

namespace Seekinward.Tests;

public sealed class PipeTransportTests
{
    private static string UniquePipeName(string tag) => $"seekinward-test-{tag}-{Guid.NewGuid():N}";

    private static AgentEvent CreateSampleEvent(string sessionId, string summary = "已完成代码检查") => new()
    {
        SchemaVersion = 1,
        Source = AgentSource.Claude,
        SessionId = sessionId,
        Event = AgentEventKind.Stop,
        Status = AgentVisualState.Done,
        Title = "Claude Code 完成",
        Summary = summary,
        WorkspaceName = "Seekinward-工作区",
        TargetBundleId = "claude"
    };

    [Fact]
    public void PipeClient_FailsFastWhenServerDoesNotExist()
    {
        var pipeName = UniquePipeName("missing");
        var ev = CreateSampleEvent("missing-1");
        var sw = Stopwatch.StartNew();

        var sent = PipeClient.TrySend(ev, pipeName, timeoutMs: 100);

        sw.Stop();
        Assert.False(sent);
        Assert.True(sw.ElapsedMilliseconds < 500, $"Expected fast failure (< 500ms), took {sw.ElapsedMilliseconds}ms");
    }

    [Theory]
    [InlineData(@"\\.\pipe\")]
    [InlineData(@"\\.\pipe\   ")]
    [InlineData("   ")]
    [InlineData("")]
    public void PipeClient_TrySendRaw_ReturnsFalseForPrefixOnlyOrEmptyPipeName(string pipeName)
    {
        var payload = Encoding.UTF8.GetBytes("{}\n");
        Assert.False(PipeClient.TrySendRaw(payload, pipeName, timeoutMs: 100));
    }

    [Fact]
    public async Task PipeServerAndClient_RoundTripUtf8Event()
    {
        var pipeName = UniquePipeName("roundtrip");
        var tcs = new TaskCompletionSource<AgentEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new PipeServer(pipeName, ev => tcs.TrySetResult(ev));
        server.Start();

        var expected = CreateSampleEvent("utf8-session-1", "已完成测试：中文摘要 🚀");
        var sent = PipeClient.TrySend(expected, pipeName);
        Assert.True(sent);

        var received = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(expected.SessionId, received.SessionId);
        Assert.Equal(expected.Summary, received.Summary);
        Assert.Equal(expected.Source, received.Source);
        Assert.Equal(expected.Status, received.Status);
        Assert.Equal(expected.WorkspaceName, received.WorkspaceName);
        Assert.Equal(expected.TargetBundleId, received.TargetBundleId);
    }

    [Fact]
    public async Task PipeServer_HandlesConcurrentBurst()
    {
        var pipeName = UniquePipeName("burst");
        var received = new ConcurrentBag<AgentEvent>();
        var allReceived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var server = new PipeServer(pipeName, ev =>
        {
            received.Add(ev);
            if (received.Count >= 5)
            {
                allReceived.TrySetResult(true);
            }
        });
        server.Start();

        var sendTasks = Enumerable.Range(0, 5)
            .Select(i => Task.Run(() => PipeClient.TrySend(CreateSampleEvent($"burst-{i}"), pipeName, timeoutMs: 500)))
            .ToArray();

        var results = await Task.WhenAll(sendTasks);
        Assert.All(results, Assert.True);

        await allReceived.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var sessions = received.Select(e => e.SessionId).Distinct().OrderBy(s => s).ToArray();
        Assert.Equal(["burst-0", "burst-1", "burst-2", "burst-3", "burst-4"], sessions);
    }

    [Fact]
    public async Task PipeServer_SkipsMalformedLinesAndDeliversValidNeighbors()
    {
        var pipeName = UniquePipeName("malformed");
        var received = new ConcurrentQueue<AgentEvent>();
        var twoReceived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var server = new PipeServer(pipeName, ev =>
        {
            received.Enqueue(ev);
            if (received.Count >= 2)
            {
                twoReceived.TrySetResult(true);
            }
        });
        server.Start();

        var ev1 = CreateSampleEvent("valid-1", "第一条合法消息");
        var ev2 = CreateSampleEvent("valid-2", "第二条合法消息");
        var ndjson = $"not-json\n{AgentEventJson.Serialize(ev1)}\n\n{{bad}}\n{AgentEventJson.Serialize(ev2)}\n";
        var payload = Encoding.UTF8.GetBytes(ndjson);

        var sent = PipeClient.TrySendRaw(payload, pipeName);
        Assert.True(sent);

        await twoReceived.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var list = received.ToArray();
        Assert.Equal(2, list.Length);
        Assert.Equal("valid-1", list[0].SessionId);
        Assert.Equal("valid-2", list[1].SessionId);
    }

    [Fact]
    public async Task PipeServer_HandlesUtf8BomAndCrLfMultiLineNdjson()
    {
        var pipeName = UniquePipeName("bom-crlf");
        var received = new ConcurrentQueue<AgentEvent>();
        var twoReceived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var server = new PipeServer(pipeName, ev =>
        {
            received.Enqueue(ev);
            if (received.Count >= 2)
            {
                twoReceived.TrySetResult(true);
            }
        });
        server.Start();

        var ev1 = CreateSampleEvent("bom-1", "带BOM第一行");
        var ev2 = CreateSampleEvent("bom-2", "带BOM第二行");
        var ndjson = $"\uFEFF{AgentEventJson.Serialize(ev1)}\r\n\uFEFF{AgentEventJson.Serialize(ev2)}\r\n";
        var bomBytes = Encoding.UTF8.GetPreamble();
        var bodyBytes = Encoding.UTF8.GetBytes(ndjson);
        var payload = new byte[bomBytes.Length + bodyBytes.Length];
        Buffer.BlockCopy(bomBytes, 0, payload, 0, bomBytes.Length);
        Buffer.BlockCopy(bodyBytes, 0, payload, bomBytes.Length, bodyBytes.Length);

        Assert.True(PipeClient.TrySendRaw(payload, pipeName));

        await twoReceived.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var list = received.ToArray();
        Assert.Equal(2, list.Length);
        Assert.Equal("bom-1", list[0].SessionId);
        Assert.Equal("bom-2", list[1].SessionId);
    }

    [Fact]
    public async Task PipeServer_RejectsOversizedPayloadStartingWithValidLineAndStaysHealthy()
    {
        var pipeName = UniquePipeName("maxpayload");
        var deliveredSessions = new ConcurrentQueue<string>();
        var firstReceived = new TaskCompletionSource<AgentEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondReceived = new TaskCompletionSource<AgentEvent>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var server = new PipeServer(pipeName, ev =>
        {
            deliveredSessions.Enqueue(ev.SessionId);
            if (ev.SessionId == "session-before")
            {
                firstReceived.TrySetResult(ev);
            }
            else if (ev.SessionId == "session-after")
            {
                secondReceived.TrySetResult(ev);
            }
        });
        server.Start();

        Assert.True(PipeClient.TrySend(CreateSampleEvent("session-before"), pipeName));
        var before = await firstReceived.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("session-before", before.SessionId);

        var oversizedPrefix = Encoding.UTF8.GetBytes(AgentEventJson.Serialize(CreateSampleEvent("oversized-valid-prefix")) + "\n");
        var oversized = new byte[300 * 1024];
        Buffer.BlockCopy(oversizedPrefix, 0, oversized, 0, oversizedPrefix.Length);
        Array.Fill(oversized, (byte)'x', oversizedPrefix.Length, oversized.Length - oversizedPrefix.Length);
        _ = PipeClient.TrySendRaw(oversized, pipeName, timeoutMs: 200);

        Assert.True(PipeClient.TrySend(CreateSampleEvent("session-after"), pipeName, timeoutMs: 500));
        var after = await secondReceived.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("session-after", after.SessionId);
        Assert.DoesNotContain("oversized-valid-prefix", deliveredSessions);
    }

    [Fact]
    public async Task PipeServer_DisposeAsync_WaitsForInFlightHandlerAndStopsCallbacksAfterShutdown()
    {
        var pipeName = UniquePipeName("dispose");
        var handlerEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseHandler = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handlerCompleted = false;
        var disposed = 0;
        var callbackAfterDispose = false;

        var server = new PipeServer(pipeName, _ =>
        {
            if (Volatile.Read(ref disposed) == 1)
            {
                callbackAfterDispose = true;
                return;
            }

            handlerEntered.TrySetResult(true);
            releaseHandler.Task.GetAwaiter().GetResult();
            handlerCompleted = true;
        });
        server.Start();

        Assert.True(PipeClient.TrySend(CreateSampleEvent("in-flight"), pipeName));
        await handlerEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var disposeTask1 = server.DisposeAsync().AsTask();
        var disposeTask2 = server.DisposeAsync().AsTask();

        Assert.False(disposeTask1.IsCompleted);
        releaseHandler.TrySetResult(true);

        await Task.WhenAll(disposeTask1, disposeTask2).WaitAsync(TimeSpan.FromSeconds(2));
        Volatile.Write(ref disposed, 1);

        Assert.True(handlerCompleted);
        Assert.False(PipeClient.TrySend(CreateSampleEvent("after-dispose"), pipeName, timeoutMs: 100));
        Assert.False(callbackAfterDispose);
    }

    [Fact]
    public void PipeClient_IsTrustedPipeOwner_AcceptsCurrentUserAndBuiltinAdmins_RejectsOthers()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var currentUser = identity.User!;
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var everyone = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
        var network = new SecurityIdentifier(WellKnownSidType.NetworkSid, null);

        Assert.True(PipeClient.IsTrustedPipeOwner(currentUser, currentUser));
        Assert.True(PipeClient.IsTrustedPipeOwner(admins, currentUser));
        Assert.False(PipeClient.IsTrustedPipeOwner(everyone, currentUser));
        Assert.False(PipeClient.IsTrustedPipeOwner(network, currentUser));
        Assert.False(PipeClient.IsTrustedPipeOwner(null, currentUser));
        Assert.False(PipeClient.IsTrustedPipeOwner(currentUser, null));
    }

    [Fact]
    public async Task PipeServer_SetsPipeOwnerToCurrentUser()
    {
        var pipeName = UniquePipeName("owner");
        await using var server = new PipeServer(pipeName, _ => { });
        server.Start();

        using var identity = WindowsIdentity.GetCurrent();
        var currentUser = identity.User!;
        using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.None);
        client.Connect(500);
        var owner = client.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;

        Assert.Equal(currentUser, owner);
    }
}
