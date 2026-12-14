using System.IO.Pipes;
using System.Text;

namespace Seekinward.SharedProtocol;

/// <summary>
/// Fail-open Named Pipe client for sending <see cref="AgentEvent"/> payloads to the local desktop listener.
/// </summary>
public static class PipeClient
{
    public static bool TrySend(AgentEvent ev, string? pipeName = null, int timeoutMs = 100)
    {
        if (ev is null)
        {
            return false;
        }

        var resolvedPipeName = SeekinwardPaths.NormalizePipeNameOrNull(pipeName) ?? SeekinwardPaths.DefaultPipeName;
        var payload = Encoding.UTF8.GetBytes(AgentEventJson.Serialize(ev) + "\n");
        return TrySendRaw(payload, resolvedPipeName, timeoutMs);
    }

    public static bool TrySendRaw(byte[] payload, string pipeName, int timeoutMs = 100)
    {
        var resolvedPipeName = SeekinwardPaths.NormalizePipeNameOrNull(pipeName);
        if (payload is null || payload.Length == 0 || resolvedPipeName is null)
        {
            return false;
        }

        try
        {
            using var client = new NamedPipeClientStream(".", resolvedPipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(Math.Max(10, timeoutMs));
            client.Write(payload, 0, payload.Length);
            client.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }
}
