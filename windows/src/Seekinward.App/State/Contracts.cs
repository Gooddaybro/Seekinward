using Seekinward.App.Models;
using Seekinward.SharedProtocol;

namespace Seekinward.App.State;

/// <summary>
/// Queries the currently focused foreground application identifier.
/// </summary>
public interface IForegroundAppProvider
{
    string? GetForegroundAppId();
}

/// <summary>
/// Brings the target coding agent or editor window to the foreground.
/// </summary>
public interface IWindowActivator
{
    void Activate(string appId, AgentSource fallbackSource, string? workspaceName = null);
}

/// <summary>
/// Plays notification alert sounds configured by the user.
/// </summary>
public interface ISoundPlayer
{
    void Play(SoundOption option);
}

/// <summary>
/// Loads and saves <see cref="PreferencesData"/>.
/// </summary>
public interface IPreferencesStore
{
    PreferencesData Load();
    void Save(PreferencesData data);
}

/// <summary>
/// Abstraction over wall-clock UTC time for deterministic testing.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>
/// Default <see cref="IClock"/> backed by <see cref="DateTimeOffset.UtcNow"/>.
/// </summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
