using System.Text;

namespace Seekinward.SharedProtocol;

public static class SeekinwardPaths
{
    public const string PipeEnvVar = "SEEKINWARD_PIPE";

    public static string AppDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Seekinward");

    public static string LocalInstallDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Seekinward");

    public static string PreferencesFilePath =>
        Path.Combine(AppDataDirectory, "preferences.json");

    public static string DefaultPipeName =>
        ResolvePipeName(Environment.GetEnvironmentVariable(PipeEnvVar));

    public static string? NormalizePipeNameOrNull(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        const string prefix = @"\\.\pipe\";
        var candidate = trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? trimmed[prefix.Length..].Trim()
            : trimmed;

        return string.IsNullOrWhiteSpace(candidate) ? null : candidate;
    }

    public static string ResolvePipeName(string? overrideName) =>
        NormalizePipeNameOrNull(overrideName) ?? BuildPipeNameForUser(Environment.UserName);

    public static string BuildPipeNameForUser(string? userName)
    {
        var raw = string.IsNullOrWhiteSpace(userName) ? "default" : userName.Trim().ToLowerInvariant();
        var sb = new StringBuilder("seekinward-");
        foreach (var ch in raw)
        {
            sb.Append(char.IsLetterOrDigit(ch) || ch == '-' ? ch : '_');
        }
        return sb.ToString();
    }

    public static void EnsureAppDataDirectory()
    {
        Directory.CreateDirectory(AppDataDirectory);
    }
}
