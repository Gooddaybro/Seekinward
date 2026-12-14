using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Seekinward.App.Models;
using Seekinward.SharedProtocol;

namespace Seekinward.App.State;

/// <summary>
/// Fault-tolerant, atomic JSON repository for <see cref="PreferencesData"/>.
/// </summary>
public sealed class PreferencesRepository : IPreferencesStore
{
    private static readonly UTF8Encoding s_utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions s_jsonOptions = CreateJsonOptions();

    private readonly string _filePath;

    public PreferencesRepository(string? filePath = null)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath)
            ? SeekinwardPaths.PreferencesFilePath
            : filePath;
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };
        opts.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        opts.MakeReadOnly(populateMissingResolver: true);
        return opts;
    }

    public PreferencesData Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new PreferencesData();
            }

            var json = File.ReadAllText(_filePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return new PreferencesData();
            }

            var loaded = JsonSerializer.Deserialize<PreferencesData>(json, s_jsonOptions);
            if (loaded is null)
            {
                return new PreferencesData();
            }

            loaded.TargetAppOverrides = PreferencesData.NormalizeTargetAppOverrides(loaded.TargetAppOverrides);

            if (!double.IsFinite(loaded.SavedOriginX) || !double.IsFinite(loaded.SavedOriginY))
            {
                loaded.HasSavedOrigin = false;
                loaded.SavedOriginX = 0;
                loaded.SavedOriginY = 0;
            }

            return loaded;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new PreferencesData();
        }
    }

    public void Save(PreferencesData data)
    {
        if (data is null)
        {
            return;
        }

        var tempPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(data, s_jsonOptions);
            File.WriteAllText(tempPath, json, s_utf8NoBom);
            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch
        {
            // Fault-tolerant persistence: never crash the desktop companion on disk errors.
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Best-effort cleanup of orphaned temp files.
            }
        }
    }
}
