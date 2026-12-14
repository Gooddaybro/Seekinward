using System.Text;
using Seekinward.Hook;
using Seekinward.SharedProtocol;

try
{
    Console.InputEncoding = Encoding.UTF8;
}
catch
{
    // Ignore console input encoding failures when stdin handle is detached or redirected oddly.
}

try
{
    Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
}
catch
{
    // Ignore console output encoding failures when stdout handle is detached or redirected oddly.
}

return HookCliRunner.Execute(
    args,
    ReadStdinBytes,
    static (ev, pipe) => PipeClient.TrySend(ev, pipe, timeoutMs: 100),
    Console.Out);

static byte[] ReadStdinBytes()
{
    const int maxStdinBytes = 256 * 1024;
    try
    {
        if (!Console.IsInputRedirected)
        {
            return Array.Empty<byte>();
        }

        using var stdin = Console.OpenStandardInput();
        using var ms = new MemoryStream();
        var buffer = new byte[4096];
        var remaining = maxStdinBytes;

        while (remaining > 0)
        {
            var read = stdin.Read(buffer, 0, Math.Min(buffer.Length, remaining));
            if (read <= 0)
            {
                break;
            }

            ms.Write(buffer, 0, read);
            remaining -= read;
        }

        return ms.ToArray();
    }
    catch
    {
        return Array.Empty<byte>();
    }
}
