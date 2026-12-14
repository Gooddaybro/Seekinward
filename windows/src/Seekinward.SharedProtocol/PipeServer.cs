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
    private CancellationTokenSource? _cts;
    private Task? _listenLoopTask;
    private bool _started;
    private bool _disposed;

    public PipeServer(string? pipeName, Action<AgentEvent> onEvent)
    {
        ArgumentNullException.ThrowIfNull(onEvent);
        _pipeName = SeekinwardPaths.ResolvePipeName(pipeName ?? SeekinwardPaths.DefaultPipeName);
        _onEvent = onEvent;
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
            var firstStream = CreateSecureServerStream(_pipeName);
            var cts = new CancellationTokenSource();
            _cts = cts;
            _started = true;
            _listenLoopTask = Task.Run(() => AcceptLoopAsync(firstStream, cts.Token), CancellationToken.None);
        }
    }

    public async ValueTask DisposeAsync()
    {
        CancellationTokenSource? cts;
        Task? listenTask;

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            cts = _cts;
            listenTask = _listenLoopTask;
            _cts = null;
            _listenLoopTask = null;
        }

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
            catch (OperationCanceledException)
            {
            }
        }

        cts?.Dispose();
    }

    private static NamedPipeServerStream CreateSecureServerStream(string pipeName)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var currentUser = identity.User
            ?? throw new InvalidOperationException("Current Windows user SID is unavailable.");

        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(currentUser, PipeAccessRights.FullControl, AccessControlType.Allow));

        // PipeOptions.CurrentUserOnly cannot be combined with a non-null PipeSecurity in NamedPipeServerStreamAcl.Create;
        // the protected ACL above already restricts full control strictly to the current user SID.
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
                currentStream ??= CreateSecureServerStream(_pipeName);

                try
                {
                    await currentStream.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (IOException)
                {
                    await currentStream.DisposeAsync().ConfigureAwait(false);
                    currentStream = null;
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    await currentStream.DisposeAsync().ConfigureAwait(false);
                    currentStream = null;
                    continue;
                }

                var connectedStream = currentStream;
                currentStream = null;

                _ = Task.Run(() => HandleClientAsync(connectedStream, cancellationToken), CancellationToken.None);

                if (!cancellationToken.IsCancellationRequested)
                {
                    currentStream = CreateSecureServerStream(_pipeName);
                }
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
                while (ms.Length < MaxPayloadBytes)
                {
                    var maxToRead = (int)Math.Min(buffer.Length, MaxPayloadBytes - ms.Length);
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

            DispatchPayload(ms.GetBuffer(), (int)ms.Length);
        }
    }

    private void DispatchPayload(byte[] rawBuffer, int length)
    {
        if (length <= 0)
        {
            return;
        }

        ReadOnlySpan<byte> payloadSpan = rawBuffer.AsSpan(0, length);
        if (payloadSpan.Length >= 3 && payloadSpan[0] == 0xEF && payloadSpan[1] == 0xBB && payloadSpan[2] == 0xBF)
        {
            payloadSpan = payloadSpan[3..];
        }

        var text = Encoding.UTF8.GetString(payloadSpan);
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim('\r').Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var ev = AgentEventJson.Deserialize(line);
            if (ev is null)
            {
                continue;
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
