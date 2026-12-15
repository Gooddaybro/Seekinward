using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace Seekinward.SharedProtocol;

/// <summary>
/// Fail-open Named Pipe client for sending <see cref="AgentEvent"/> payloads to the local desktop listener.
/// </summary>
public static class PipeClient
{
    private static readonly SecurityIdentifier BuiltinAdministratorsSid =
        new(WellKnownSidType.BuiltinAdministratorsSid, null);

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
            using var identity = WindowsIdentity.GetCurrent();
            var currentUser = identity.User;
            if (currentUser is null)
            {
                return false;
            }

            // Connect with PipeOptions.None and explicitly verify server pipe ownership below:
            // PipeOptions.CurrentUserOnly rejects pipes owned by BUILTIN\Administrators when Seekinward.exe
            // was launched from an elevated Administrator shell.
            using var client = new NamedPipeClientStream(".", resolvedPipeName, PipeDirection.Out, PipeOptions.None);
            client.Connect(Math.Max(10, timeoutMs));

            var ownerSid = client.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            if (!IsTrustedPipeOwner(ownerSid, currentUser))
            {
                return false;
            }

            client.Write(payload, 0, payload.Length);
            client.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static bool IsTrustedPipeOwner(SecurityIdentifier? ownerSid, SecurityIdentifier? currentUserSid)
    {
        if (ownerSid is null || currentUserSid is null)
        {
            return false;
        }

        return ownerSid.Equals(currentUserSid) || ownerSid.Equals(BuiltinAdministratorsSid);
    }
}
