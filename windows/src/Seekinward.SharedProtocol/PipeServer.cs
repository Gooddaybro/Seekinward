using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Seekinward.SharedProtocol;

/// <summary>
/// Current-user-ACL Named Pipe server receiving newline-delimited JSON <see cref="AgentEvent"/> messages.
/// </summary>
public sealed class PipeServer : IAsyncDisposable
{
    private const int MaxPayloadBytes = 256 * 1024;
    private const int ReadTimeoutMs = 250;

    private readonly object _gate = new();
    private readonly string _pipeName;
    private readonly Action<AgentEvent> _onEvent;
    private readonly PipeSecurity _pipeSecurity;
    private readonly ConcurrentDictionary<Task, byte> _activeHandlers = new();
    private CancellationTokenSource? _cts;
    private Task? _listenLoopTask;
    private Task? _disposeTask;
    private bool _started;
    private bool _disposed;

    public PipeServer(string? pipeName, Action<AgentEvent> onEvent)
    {
        ArgumentNullException.ThrowIfNull(onEvent);
        _pipeName = SeekinwardPaths.NormalizePipeNameOrNull(pipeName) ?? SeekinwardPaths.DefaultPipeName;
        _onEvent = onEvent;
        _pipeSecurity = BuildCurrentUserPipeSecurity();
    }

    public string PipeName => _pipeName;

    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_started)
            {
                return;
            }

            // Create the first listening stream synchronously so clients can connect immediately after Start().
            var firstStream = CreateSecureServerStream(_pipeName, _pipeSecurity);
            var cts = new CancellationTokenSource();
            _cts = cts;
            _started = true;
            _listenLoopTask = Task.Run(() => AcceptLoopAsync(firstStream, cts.Token), CancellationToken.None);
        }
    }

    public ValueTask DisposeAsync()
    {
        Task disposeTask;
        lock (_gate)
        {
            if (_disposeTask is not null)
            {
                return new ValueTask(_disposeTask);
            }

            _disposed = true;
            var cts = _cts;
            var listenTask = _listenLoopTask;
            _cts = null;
            _listenLoopTask = null;

            disposeTask = DisposeCoreAsync(cts, listenTask);
            _disposeTask = disposeTask;
        }

        return new ValueTask(disposeTask);
    }

    private async Task DisposeCoreAsync(CancellationTokenSource? cts, Task? listenTask)
    {
        if (cts is not null)
        {
            try
            {
                await cts.CancelAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
            }
        }

        if (listenTask is not null)
        {
            try
            {
                await listenTask.ConfigureAwait(false);
            }
            catch
            {
            }
        }

        var handlers = _activeHandlers.Keys.ToArray();
        if (handlers.Length > 0)
        {
            try
            {
                await Task.WhenAll(handlers).ConfigureAwait(false);
            }
            catch
            {
            }
        }

        cts?.Dispose();
    }

    private static PipeSecurity BuildCurrentUserPipeSecurity()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var currentUser = identity.User
            ?? throw new InvalidOperationException("Current Windows user SID is unavailable.");

        var security = new PipeSecurity();
        security.SetOwner(currentUser);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(currentUser, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Deny));
        return security;
    }

    private static NamedPipeServerStream CreateSecureServerStream(string pipeName, PipeSecurity security)
    {
        // PipeOptions.CurrentUserOnly cannot be combined with a non-null PipeSecurity in NamedPipeServerStreamAcl.Create;
        // the protected ACL above already restricts full control strictly to the current user SID and denies network access.
        return NamedPipeServerStreamAcl.Create(
            pipeName,
            PipeDirection.In,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 16 * 1024,
            outBufferSize: 0,
            security);
    }

    private async Task AcceptLoopAsync(NamedPipeServerStream firstStream, CancellationToken cancellationToken)
    {
        NamedPipeServerStream? currentStream = firstStream;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    currentStream ??= CreateSecureServerStream(_pipeName, _pipeSecurity);
                    await currentStream.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception) when (!cancellationToken.IsCancellationRequested)
                {
                    if (currentStream is not null)
                    {
                        await currentStream.DisposeAsync().ConfigureAwait(false);
                        currentStream = null;
                    }

                    try
                    {
                        await Task.Delay(50, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    continue;
                }

                var connectedStream = currentStream;
                currentStream = null;
                DispatchClientHandler(connectedStream, cancellationToken);
            }
        }
        finally
        {
            if (currentStream is not null)
            {
                await currentStream.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private void DispatchClientHandler(NamedPipeServerStream connectedStream, CancellationToken cancellationToken)
    {
        var handlerTask = Task.Run(() => HandleClientAsync(connectedStream, cancellationToken), CancellationToken.None);
        _activeHandlers.TryAdd(handlerTask, 0);
        if (handlerTask.IsCompleted)
        {
            _activeHandlers.TryRemove(handlerTask, out _);
        }
        else
        {
            _ = handlerTask.ContinueWith(
                static (t, state) => ((ConcurrentDictionary<Task, byte>)state!).TryRemove(t, out _),
                _activeHandlers,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream stream, CancellationToken serverToken)
    {
        await using (stream.ConfigureAwait(false))
        {
            using var readCts = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
            readCts.CancelAfter(ReadTimeoutMs);

            using var ms = new MemoryStream();
            var buffer = new byte[16 * 1024];

            try
            {
                while (ms.Length <= MaxPayloadBytes)
                {
                    var maxToRead = (int)Math.Min(buffer.Length, (MaxPayloadBytes + 1) - ms.Length);
                    var bytesRead = await stream.ReadAsync(buffer.AsMemory(0, maxToRead), readCts.Token).ConfigureAwait(false);
                    if (bytesRead == 0)
                    {
                        break;
                    }

                    ms.Write(buffer, 0, bytesRead);
                }
            }
            catch (OperationCanceledException)
            {
                if (serverToken.IsCancellationRequested)
                {
                    return;
                }
            }
            catch (IOException)
            {
                return;
            }

            if (ms.Length == 0 || ms.Length > MaxPayloadBytes || serverToken.IsCancellationRequested)
            {
                return;
            }

            DispatchPayload(ms.GetBuffer(), (int)ms.Length, serverToken);
        }
    }

    private void DispatchPayload(byte[] rawBuffer, int length, CancellationToken serverToken)
    {
        if (length <= 0 || serverToken.IsCancellationRequested)
        {
            return;
        }

        var text = Encoding.UTF8.GetString(rawBuffer, 0, length);
        foreach (var rawLine in text.Split('\n'))
        {
            if (serverToken.IsCancellationRequested)
            {
                return;
            }

            var line = rawLine.Trim().TrimStart('\uFEFF').Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var ev = AgentEventJson.Deserialize(line);
            if (ev is null)
            {
                continue;
            }

            if (serverToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                _onEvent(ev);
            }
            catch
            {
                // Listener exceptions must never terminate the server accept loop.
            }
        }
    }
}
