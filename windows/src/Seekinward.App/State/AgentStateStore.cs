using Seekinward.App.Models;
using Seekinward.SharedProtocol;

namespace Seekinward.App.State;

/// <summary>
/// Live state snapshot for an individual coding agent session keyed by <c>{source}:{sessionId}</c>.
/// </summary>
public sealed record AgentSession
{
    public required string Id { get; init; }
    public required AgentSource Source { get; init; }
    public required string SessionId { get; init; }
    public AgentVisualState Status { get; init; }
    public string LastTitle { get; init; } = string.Empty;
    public string LastSummary { get; init; } = string.Empty;
    public string? LastToolName { get; init; }
    public string? WorkspaceName { get; init; }
    public string? TargetAppId { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
}

/// <summary>
/// Represents a terminal or attention-requiring notification item shown in the bubble stack or tray history.
/// </summary>
public sealed record AgentNotification
{
    public required Guid Id { get; init; }
    public required string SessionKey { get; init; }
    public required AgentSource Source { get; init; }
    public required AgentVisualState Status { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string? WorkspaceName { get; init; }
    public required string TargetAppId { get; init; }
    public double? DurationSeconds { get; init; }
    public DateTimeOffset CreatedAt { get; init; }

    public string? FormattedDuration
    {
        get
        {
            if (DurationSeconds is not { } duration
                || !double.IsFinite(duration)
                || duration < 1.0
                || duration >= long.MaxValue)
            {
                return null;
            }

            var rounded = Math.Round(duration, MidpointRounding.AwayFromZero);
            if (rounded >= long.MaxValue)
            {
                return null;
            }

            var total = (long)rounded;
            if (total < 60)
            {
                return $"{total}s";
            }

            var mins = total / 60;
            var secs = total % 60;
            return $"{mins}m {secs}s";
        }
    }
}

/// <summary>
/// Central state machine managing active agent sessions, single-bubble unread alerts,
/// frontmost suppression, 20-item history, and persisted user preferences.
/// </summary>
public sealed class AgentStateStore
{
    private const int MaxHistoryItems = 20;
    private static readonly TimeSpan StaleSessionTimeout = TimeSpan.FromMinutes(10);

    private readonly IPreferencesStore _preferencesStore;
    private readonly IForegroundAppProvider _foregroundAppProvider;
    private readonly IWindowActivator _windowActivator;
    private readonly ISoundPlayer _soundPlayer;
    private readonly IClock _clock;
    private readonly PreferencesData _preferences;

    private readonly Dictionary<string, AgentSession> _sessions = new(StringComparer.Ordinal);
    private readonly List<AgentNotification> _unreadNotifications = [];
    private readonly List<AgentNotification> _recentHistory = [];

    private bool _bubbleBelow;
    private bool _alignLeading;
    private bool _isHovered;
    private bool _isPanelHidden;
    private bool _hotKeyRegistrationFailed;

    public AgentStateStore(
        IPreferencesStore preferencesStore,
        IForegroundAppProvider foregroundAppProvider,
        IWindowActivator windowActivator,
        ISoundPlayer soundPlayer,
        IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(preferencesStore);
        ArgumentNullException.ThrowIfNull(foregroundAppProvider);
        ArgumentNullException.ThrowIfNull(windowActivator);
        ArgumentNullException.ThrowIfNull(soundPlayer);

        _preferencesStore = preferencesStore;
        _foregroundAppProvider = foregroundAppProvider;
        _windowActivator = windowActivator;
        _soundPlayer = soundPlayer;
        _clock = clock ?? new SystemClock();

        _preferences = _preferencesStore.Load() ?? new PreferencesData();
        _preferences.Sanitize();
    }

    public IReadOnlyDictionary<string, AgentSession> Sessions => _sessions;
    public IReadOnlyList<AgentNotification> UnreadNotifications => _unreadNotifications;
    public IReadOnlyList<AgentNotification> RecentHistory => _recentHistory;

    public bool BubbleBelow
    {
        get => _bubbleBelow;
        set
        {
            if (_bubbleBelow != value)
            {
                _bubbleBelow = value;
                OnStateChanged?.Invoke();
            }
        }
    }

    public bool AlignLeading
    {
        get => _alignLeading;
        set
        {
            if (_alignLeading != value)
            {
                _alignLeading = value;
                OnStateChanged?.Invoke();
            }
        }
    }

    public bool IsHovered
    {
        get => _isHovered;
        set
        {
            if (_isHovered != value)
            {
                _isHovered = value;
                OnStateChanged?.Invoke();
            }
        }
    }

    public bool IsPanelHidden
    {
        get => _isPanelHidden;
        set
        {
            if (_isPanelHidden != value)
            {
                _isPanelHidden = value;
                OnMenuNeedsUpdate?.Invoke();
                OnStateChanged?.Invoke();
            }
        }
    }

    public bool HotKeyRegistrationFailed
    {
        get => _hotKeyRegistrationFailed;
        set
        {
            if (_hotKeyRegistrationFailed != value)
            {
                _hotKeyRegistrationFailed = value;
                OnMenuNeedsUpdate?.Invoke();
                OnStateChanged?.Invoke();
            }
        }
    }

    public DisplayMode DisplayMode
    {
        get => _preferences.DisplayMode;
        set
        {
            if (_preferences.DisplayMode != value)
            {
                _preferences.DisplayMode = value;
                _preferencesStore.Save(_preferences);
                OnLayoutNeedsUpdate?.Invoke();
                OnMenuNeedsUpdate?.Invoke();
                OnStateChanged?.Invoke();
            }
        }
    }

    public RobotSizePreset RobotSize
    {
        get => _preferences.RobotSize;
        set
        {
            if (_preferences.RobotSize != value)
            {
                _preferences.RobotSize = value;
                _preferencesStore.Save(_preferences);
                OnLayoutNeedsUpdate?.Invoke();
                OnMenuNeedsUpdate?.Invoke();
                OnStateChanged?.Invoke();
            }
        }
    }

    public SoundOption SoundOption
    {
        get => _preferences.SoundOption;
        set
        {
            if (_preferences.SoundOption != value)
            {
                _preferences.SoundOption = value;
                _preferencesStore.Save(_preferences);
                OnMenuNeedsUpdate?.Invoke();
                OnStateChanged?.Invoke();
            }
        }
    }

    public bool HideInFullScreen
    {
        get => _preferences.HideInFullScreen;
        set
        {
            if (_preferences.HideInFullScreen != value)
            {
                _preferences.HideInFullScreen = value;
                _preferencesStore.Save(_preferences);
                OnFullScreenBehaviorChanged?.Invoke(value);
                OnMenuNeedsUpdate?.Invoke();
                OnStateChanged?.Invoke();
            }
        }
    }

    public HotKeyPreset HotKeyPreset
    {
        get => _preferences.HotKeyPreset;
        set
        {
            if (_preferences.HotKeyPreset != value)
            {
                _preferences.HotKeyPreset = value;
                _preferencesStore.Save(_preferences);
                OnHotKeyPresetChanged?.Invoke(value);
                OnMenuNeedsUpdate?.Invoke();
                OnStateChanged?.Invoke();
            }
        }
    }

    public bool AutoShowOnAlertWhenHidden
    {
        get => _preferences.AutoShowOnAlertWhenHidden;
        set
        {
            if (_preferences.AutoShowOnAlertWhenHidden != value)
            {
                _preferences.AutoShowOnAlertWhenHidden = value;
                _preferencesStore.Save(_preferences);
                OnMenuNeedsUpdate?.Invoke();
                OnStateChanged?.Invoke();
            }
        }
    }

    public event Action? OnStateChanged;
    public event Action? OnLayoutNeedsUpdate;
    public event Action? OnMenuNeedsUpdate;
    public event Action<bool>? OnFullScreenBehaviorChanged;
    public event Action<HotKeyPreset>? OnHotKeyPresetChanged;
    public event Action? OnAutoShowRequested;

    public IReadOnlyList<AgentSession> ActiveSessions =>
        _sessions.Values
            .Where(s => s.Status is AgentVisualState.Thinking or AgentVisualState.Working or AgentVisualState.Waiting)
            .OrderByDescending(s => s.UpdatedAt)
            .ToList();

    /// <summary>
    /// Priority: Error &gt; Waiting &gt; Done (unread) &gt; Working &gt; Thinking &gt; Idle.
    /// </summary>
    public AgentVisualState EffectiveVisualState
    {
        get
        {
            if (_unreadNotifications.Any(n => n.Status == AgentVisualState.Error))
            {
                return AgentVisualState.Error;
            }
            if (_unreadNotifications.Any(n => n.Status == AgentVisualState.Waiting))
            {
                return AgentVisualState.Waiting;
            }
            if (_unreadNotifications.Count > 0)
            {
                return AgentVisualState.Done;
            }

            var active = ActiveSessions;
            if (active.Any(s => s.Status == AgentVisualState.Working))
            {
                return AgentVisualState.Working;
            }
            if (active.Any(s => s.Status == AgentVisualState.Thinking))
            {
                return AgentVisualState.Thinking;
            }

            return AgentVisualState.Idle;
        }
    }

    public AgentSource PrimarySource =>
        _unreadNotifications.FirstOrDefault()?.Source
        ?? ActiveSessions.FirstOrDefault()?.Source
        ?? AgentSource.Antigravity;

    public string CapsuleStatusText
    {
        get
        {
            if (_unreadNotifications.Count > 0)
            {
                if (_unreadNotifications.Count > 1)
                {
                    return $"{_unreadNotifications.Count} 个任务待查看";
                }

                return _unreadNotifications[0].Status switch
                {
                    AgentVisualState.Error => "任务出错 · 点击查看",
                    AgentVisualState.Waiting => "等待你的确认",
                    _ => "任务已完成 · 点击查看"
                };
            }

            var active = ActiveSessions;
            if (active.Count > 0)
            {
                if (active.Count > 1)
                {
                    return $"{active.Count} 个任务进行中";
                }

                var firstActive = active[0];
                if (firstActive.Status == AgentVisualState.Working && !string.IsNullOrWhiteSpace(firstActive.LastToolName))
                {
                    return HookAdapter.FriendlyToolName(firstActive.LastToolName);
                }

                return firstActive.Status == AgentVisualState.Working ? "执行工具中..." : "思考中...";
            }

            return "待命中";
        }
    }

    public string? LiveActivitySubtitle
    {
        get
        {
            if (_unreadNotifications.Count > 0)
            {
                return null;
            }

            var firstActive = ActiveSessions.FirstOrDefault();
            if (firstActive is null)
            {
                return null;
            }

            if (firstActive.Status == AgentVisualState.Working && !string.IsNullOrWhiteSpace(firstActive.LastToolName))
            {
                return $"{firstActive.Source.ShortTag()} · {HookAdapter.FriendlyToolName(firstActive.LastToolName)}";
            }

            return $"{firstActive.Source.ShortTag()} · 思考中...";
        }
    }

    public bool ShouldShowBubbleStack => _unreadNotifications.Count > 0;

    public void HandleIncomingEvent(AgentEvent ev, bool bypassFrontmostSuppression = false)
    {
        ArgumentNullException.ThrowIfNull(ev);

        if (ev.Event == AgentEventKind.Ping)
        {
            if (IsPanelHidden)
            {
                OnAutoShowRequested?.Invoke();
            }

            NotifyViewsChanged();
            return;
        }

        var sessionId = ev.SessionId ?? string.Empty;
        var key = $"{ev.Source.ToProtocolValue()}:{sessionId}";
        var now = ev.Timestamp;

        _sessions.TryGetValue(key, out var existing);
        var isFreshTurn = existing is null
            || existing.Status is AgentVisualState.Idle or AgentVisualState.Done or AgentVisualState.Error;
        var startedAt = isFreshTurn ? now : existing!.StartedAt;

        var session = new AgentSession
        {
            Id = key,
            Source = ev.Source,
            SessionId = sessionId,
            Status = ev.Status,
            LastTitle = ev.Title ?? string.Empty,
            LastSummary = ev.Summary ?? string.Empty,
            LastToolName = isFreshTurn ? ev.ToolName : (ev.ToolName ?? existing?.LastToolName),
            WorkspaceName = ev.WorkspaceName ?? existing?.WorkspaceName,
            TargetAppId = !string.IsNullOrWhiteSpace(ev.TargetBundleId) ? ev.TargetBundleId.Trim() : existing?.TargetAppId,
            StartedAt = startedAt,
            UpdatedAt = now
        };

        switch (ev.Status)
        {
            case AgentVisualState.Thinking:
            case AgentVisualState.Working:
                _sessions[key] = session;
                _unreadNotifications.RemoveAll(n => string.Equals(n.SessionKey, key, StringComparison.Ordinal));
                break;

            case AgentVisualState.Idle:
                _sessions[key] = session;
                _unreadNotifications.RemoveAll(n => string.Equals(n.SessionKey, key, StringComparison.Ordinal));
                break;

            case AgentVisualState.Done:
            case AgentVisualState.Error:
            case AgentVisualState.Waiting:
            {
                double? duration = existing is not null
                    && existing.Status is AgentVisualState.Thinking or AgentVisualState.Working or AgentVisualState.Waiting
                    ? Math.Max(0.0, (now - existing.StartedAt).TotalSeconds)
                    : null;

                var resolvedAppId = ResolveTargetAppId(ev.Source, session.TargetAppId);
                var notification = new AgentNotification
                {
                    Id = Guid.NewGuid(),
                    SessionKey = key,
                    Source = ev.Source,
                    Status = ev.Status,
                    Title = session.LastTitle,
                    Summary = session.LastSummary,
                    WorkspaceName = session.WorkspaceName,
                    TargetAppId = resolvedAppId,
                    DurationSeconds = duration,
                    CreatedAt = now
                };

                _recentHistory.Insert(0, notification);
                if (_recentHistory.Count > MaxHistoryItems)
                {
                    _recentHistory.RemoveRange(MaxHistoryItems, _recentHistory.Count - MaxHistoryItems);
                }

                if (!bypassFrontmostSuppression && IsTargetAppFrontmost(resolvedAppId))
                {
                    _sessions[key] = session with { Status = AgentVisualState.Idle };
                    _unreadNotifications.RemoveAll(n => string.Equals(n.SessionKey, key, StringComparison.Ordinal));
                    ClearUnreadMatching(resolvedAppId);
                    NotifyViewsChanged();
                    return;
                }

                // Single-bubble overwrite: reset any previous unread session back to Idle.
                foreach (var replaced in _unreadNotifications)
                {
                    if (!string.Equals(replaced.SessionKey, key, StringComparison.Ordinal))
                    {
                        ResetTerminalSessionToIdle(replaced.SessionKey);
                    }
                }

                _sessions[key] = session;
                _unreadNotifications.Clear();
                _unreadNotifications.Add(notification);

                NotifyViewsChanged();

                if (IsPanelHidden && (AutoShowOnAlertWhenHidden || bypassFrontmostSuppression))
                {
                    OnAutoShowRequested?.Invoke();
                }

                try
                {
                    _soundPlayer.Play(SoundOption);
                }
                catch
                {
                    // Never allow audio playback failures to interrupt state updates or UI notifications.
                }
                return;
            }
        }

        NotifyViewsChanged();
    }

    public void HandleActivatedApplication(string? foregroundAppId)
    {
        if (string.IsNullOrWhiteSpace(foregroundAppId))
        {
            return;
        }

        if (ClearUnreadMatching(foregroundAppId.Trim()))
        {
            NotifyViewsChanged();
        }
    }

    public void AcknowledgeAndActivate(AgentNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var appId = ResolveTargetAppId(notification.Source, notification.TargetAppId);
        Dismiss(notification);
        _windowActivator.Activate(appId, notification.Source, notification.WorkspaceName);
    }

    public void Dismiss(AgentNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var removed = _unreadNotifications.RemoveAll(n => n.Id == notification.Id);
        if (removed == 0)
        {
            return;
        }

        if (!_unreadNotifications.Any(n => string.Equals(n.SessionKey, notification.SessionKey, StringComparison.Ordinal)))
        {
            ResetTerminalSessionToIdle(notification.SessionKey);
        }

        NotifyViewsChanged();
    }

    public void DismissAllUnread()
    {
        var keys = _unreadNotifications.Select(n => n.SessionKey).ToHashSet(StringComparer.Ordinal);
        _unreadNotifications.Clear();
        foreach (var key in keys)
        {
            ResetTerminalSessionToIdle(key);
        }

        NotifyViewsChanged();
    }

    public void ActivatePrimaryOrAntigravity()
    {
        if (_unreadNotifications.Count > 0)
        {
            AcknowledgeAndActivate(_unreadNotifications[0]);
            return;
        }

        var active = ActiveSessions.FirstOrDefault();
        if (active is not null)
        {
            var activeAppId = ResolveTargetAppId(active.Source, active.TargetAppId);
            _windowActivator.Activate(activeAppId, active.Source, active.WorkspaceName);
            return;
        }

        var defaultAppId = ResolveTargetAppId(AgentSource.Antigravity, null);
        _windowActivator.Activate(defaultAppId, AgentSource.Antigravity, null);
    }

    public void SetTargetApp(AgentSource source, string appId)
    {
        var key = source.ToProtocolValue();
        if (string.IsNullOrWhiteSpace(appId))
        {
            _preferences.TargetAppOverrides.Remove(key);
        }
        else
        {
            _preferences.TargetAppOverrides[key] = appId.Trim();
        }

        _preferencesStore.Save(_preferences);
        OnMenuNeedsUpdate?.Invoke();
        OnStateChanged?.Invoke();
    }

    public string ResolveTargetAppId(AgentSource source, string? fallback)
    {
        if (_preferences.TargetAppOverrides.TryGetValue(source.ToProtocolValue(), out var overridden)
            && !string.IsNullOrWhiteSpace(overridden))
        {
            return overridden;
        }

        if (!string.IsNullOrWhiteSpace(fallback))
        {
            return fallback.Trim();
        }

        return source.DefaultTargetAppId();
    }

    public void SaveOrigin(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y))
        {
            return;
        }

        _preferences.HasSavedOrigin = true;
        _preferences.SavedOriginX = x;
        _preferences.SavedOriginY = y;
        _preferencesStore.Save(_preferences);
    }

    public (double X, double Y)? LoadSavedOrigin()
    {
        if (!_preferences.HasSavedOrigin
            || !double.IsFinite(_preferences.SavedOriginX)
            || !double.IsFinite(_preferences.SavedOriginY))
        {
            return null;
        }

        return (_preferences.SavedOriginX, _preferences.SavedOriginY);
    }

    public void TriggerTestEvent(AgentSource source, AgentVisualState status)
    {
        var sessionId = $"demo-{source.ToProtocolValue()}";
        var eventKind = status switch
        {
            AgentVisualState.Idle => AgentEventKind.Stop,
            AgentVisualState.Thinking => AgentEventKind.Thinking,
            AgentVisualState.Working => AgentEventKind.ToolUse,
            AgentVisualState.Waiting => AgentEventKind.Waiting,
            AgentVisualState.Done => AgentEventKind.Stop,
            AgentVisualState.Error => AgentEventKind.Error,
            _ => AgentEventKind.Stop
        };

        var displayName = source.DisplayName();
        var title = status switch
        {
            AgentVisualState.Done => $"{displayName} 任务完成",
            AgentVisualState.Error => $"{displayName} 任务出错",
            AgentVisualState.Waiting => $"{displayName} 等待审批",
            AgentVisualState.Working => $"{displayName} 执行中",
            AgentVisualState.Thinking => $"{displayName} 思考中",
            _ => $"{displayName} 已复位"
        };

        var summary = status switch
        {
            AgentVisualState.Done => "已完成 Seekinward 原生桌面通知验证，点击气泡直接回到窗口",
            AgentVisualState.Error => "示例报错：单元测试 exit status 1，点击切回排查",
            AgentVisualState.Waiting => "请求运行终端命令 `dotnet test`，等你确认",
            AgentVisualState.Working => "正在运行终端命令并验证编译...",
            AgentVisualState.Thinking => "正在分析架构与代码变更...",
            _ => "待命中"
        };

        var ev = new AgentEvent
        {
            Source = source,
            SessionId = sessionId,
            Event = eventKind,
            Status = status,
            Title = title,
            Summary = summary,
            ToolName = status == AgentVisualState.Working ? "run_command" : null,
            WorkspaceName = "Seekinward",
            TargetBundleId = ResolveTargetAppId(source, null),
            Timestamp = _clock.UtcNow
        };

        HandleIncomingEvent(ev, bypassFrontmostSuppression: true);
    }

    public void ExpireStaleActiveSessions()
    {
        var cutoff = _clock.UtcNow - StaleSessionTimeout;
        var keysToExpire = new List<string>();
        foreach (var (key, session) in _sessions)
        {
            if (session.Status is AgentVisualState.Thinking or AgentVisualState.Working
                && session.UpdatedAt < cutoff)
            {
                keysToExpire.Add(key);
            }
        }

        if (keysToExpire.Count == 0)
        {
            return;
        }

        foreach (var key in keysToExpire)
        {
            _sessions[key] = _sessions[key] with { Status = AgentVisualState.Idle };
        }

        NotifyViewsChanged();
    }

    private bool IsTargetAppFrontmost(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return false;
        }

        var foreground = _foregroundAppProvider.GetForegroundAppId();
        return !string.IsNullOrWhiteSpace(foreground)
            && string.Equals(foreground.Trim(), appId.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private bool ClearUnreadMatching(string appId)
    {
        var matching = _unreadNotifications
            .Where(n => string.Equals(ResolveTargetAppId(n.Source, n.TargetAppId), appId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matching.Count == 0)
        {
            return false;
        }

        _unreadNotifications.RemoveAll(n =>
            string.Equals(ResolveTargetAppId(n.Source, n.TargetAppId), appId, StringComparison.OrdinalIgnoreCase));
        foreach (var item in matching)
        {
            if (!_unreadNotifications.Any(n => string.Equals(n.SessionKey, item.SessionKey, StringComparison.Ordinal)))
            {
                ResetTerminalSessionToIdle(item.SessionKey);
            }
        }

        return true;
    }

    private void ResetTerminalSessionToIdle(string sessionKey)
    {
        if (_sessions.TryGetValue(sessionKey, out var session)
            && session.Status is AgentVisualState.Done or AgentVisualState.Error or AgentVisualState.Waiting)
        {
            _sessions[sessionKey] = session with { Status = AgentVisualState.Idle };
        }
    }

    private void NotifyViewsChanged()
    {
        OnLayoutNeedsUpdate?.Invoke();
        OnMenuNeedsUpdate?.Invoke();
        OnStateChanged?.Invoke();
    }
}
