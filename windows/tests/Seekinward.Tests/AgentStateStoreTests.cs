using System.IO;
using Seekinward.App.Models;
using Seekinward.App.State;
using Seekinward.SharedProtocol;
using Xunit;

namespace Seekinward.Tests;

public sealed class AgentStateStoreTests : IDisposable
{
    private readonly string _tempDir;

    public AgentStateStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SeekinwardTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Best effort cleanup.
        }
    }

    [Fact]
    public void ForegroundSuppression_SkipsBubbleAndSoundWhenTargetIsFrontmost()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
        var prefs = new InMemoryPreferencesStore();
        var foreground = new FakeForegroundAppProvider { CurrentAppId = "ANTIGRAVITY" };
        var activator = new FakeWindowActivator();
        var sound = new FakeSoundPlayer();

        var store = new AgentStateStore(prefs, foreground, activator, sound, clock);

        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "s1",
            Event = AgentEventKind.Thinking,
            Status = AgentVisualState.Thinking,
            Title = "Thinking",
            Summary = "Analyzing",
            TargetBundleId = "antigravity",
            Timestamp = clock.UtcNow
        });

        clock.Advance(TimeSpan.FromSeconds(12));

        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "s1",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "Done",
            Summary = "Finished",
            TargetBundleId = "antigravity",
            Timestamp = clock.UtcNow
        });

        Assert.Empty(store.UnreadNotifications);
        Assert.False(store.ShouldShowBubbleStack);
        Assert.Empty(sound.PlayedOptions);
        Assert.Equal(AgentVisualState.Idle, store.EffectiveVisualState);
        Assert.Single(store.RecentHistory);
        Assert.Equal(12.0, store.RecentHistory[0].DurationSeconds);

        // bypassFrontmostSuppression = true should still popup and play sound even when target is frontmost
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "s1",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "Demo Done",
            Summary = "Bypass",
            TargetBundleId = "antigravity",
            Timestamp = clock.UtcNow
        }, bypassFrontmostSuppression: true);

        Assert.Single(store.UnreadNotifications);
        Assert.True(store.ShouldShowBubbleStack);
        Assert.Single(sound.PlayedOptions);
    }

    [Fact]
    public void SingleBubbleOverwrite_AndSwitchBackAutoDismiss()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
        var prefs = new InMemoryPreferencesStore();
        var foreground = new FakeForegroundAppProvider { CurrentAppId = "explorer" };
        var activator = new FakeWindowActivator();
        var sound = new FakeSoundPlayer();

        var store = new AgentStateStore(prefs, foreground, activator, sound, clock);

        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "ag-1",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "First Done",
            Summary = "First summary",
            TargetBundleId = "antigravity",
            Timestamp = clock.UtcNow
        });

        Assert.Single(store.UnreadNotifications);
        Assert.Equal("ag-1", store.UnreadNotifications[0].SessionKey.Split(':')[1]);

        clock.Advance(TimeSpan.FromSeconds(5));

        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Claude,
            SessionId = "cl-1",
            Event = AgentEventKind.Waiting,
            Status = AgentVisualState.Waiting,
            Title = "Second Waiting",
            Summary = "Need approval",
            TargetBundleId = "claude",
            Timestamp = clock.UtcNow
        });

        // Single-bubble overwrite keeps only the newest unread alert, resetting old session to idle
        Assert.Single(store.UnreadNotifications);
        Assert.Equal("claude:cl-1", store.UnreadNotifications[0].SessionKey);
        Assert.Equal(AgentVisualState.Idle, store.Sessions["antigravity:ag-1"].Status);
        Assert.Equal(AgentVisualState.Waiting, store.EffectiveVisualState);
        Assert.Equal(2, store.RecentHistory.Count);

        // Switching foreground app to unrelated app keeps unread
        store.HandleActivatedApplication("notepad");
        Assert.Single(store.UnreadNotifications);

        // Switching back to target app (case-insensitive) auto-dismisses matching unread notification
        store.HandleActivatedApplication("Claude");
        Assert.Empty(store.UnreadNotifications);
        Assert.False(store.ShouldShowBubbleStack);
        Assert.Equal(AgentVisualState.Idle, store.Sessions["claude:cl-1"].Status);
        Assert.Equal(AgentVisualState.Idle, store.EffectiveVisualState);
    }

    [Fact]
    public void HiddenPanel_AutoShowsOnAlertWhenEnabled_AndAlwaysOnPing()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
        var prefs = new InMemoryPreferencesStore();
        var foreground = new FakeForegroundAppProvider { CurrentAppId = "explorer" };
        var activator = new FakeWindowActivator();
        var sound = new FakeSoundPlayer();

        var store = new AgentStateStore(prefs, foreground, activator, sound, clock);
        var autoShowCount = 0;
        store.OnAutoShowRequested += () => autoShowCount++;

        store.IsPanelHidden = true;
        store.AutoShowOnAlertWhenHidden = false;

        // Alert with AutoShowOnAlertWhenHidden == false does NOT auto-show
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Codex,
            SessionId = "c1",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "Done",
            Summary = "S",
            TargetBundleId = "codex",
            Timestamp = clock.UtcNow
        });
        Assert.Equal(0, autoShowCount);

        // Ping ALWAYS auto-shows when hidden even if AutoShowOnAlertWhenHidden == false
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Custom,
            SessionId = "ping-1",
            Event = AgentEventKind.Ping,
            Status = AgentVisualState.Idle,
            Timestamp = clock.UtcNow
        });
        Assert.Equal(1, autoShowCount);

        // Alert with AutoShowOnAlertWhenHidden == true DOES auto-show
        store.AutoShowOnAlertWhenHidden = true;
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Codex,
            SessionId = "c2",
            Event = AgentEventKind.Error,
            Status = AgentVisualState.Error,
            Title = "Err",
            Summary = "Failed",
            TargetBundleId = "codex",
            Timestamp = clock.UtcNow
        });
        Assert.Equal(2, autoShowCount);

        // When panel is NOT hidden, neither alert nor ping raises OnAutoShowRequested
        store.IsPanelHidden = false;
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Custom,
            SessionId = "ping-2",
            Event = AgentEventKind.Ping,
            Status = AgentVisualState.Idle,
            Timestamp = clock.UtcNow
        });
        Assert.Equal(2, autoShowCount);
    }

    [Fact]
    public void ExpireStaleActiveSessions_ResetsSessionsOlderThanTenMinutes()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
        var prefs = new InMemoryPreferencesStore();
        var foreground = new FakeForegroundAppProvider { CurrentAppId = "explorer" };
        var activator = new FakeWindowActivator();
        var sound = new FakeSoundPlayer();

        var store = new AgentStateStore(prefs, foreground, activator, sound, clock);

        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "stale-think",
            Event = AgentEventKind.Thinking,
            Status = AgentVisualState.Thinking,
            Title = "Thinking",
            Summary = "Old",
            Timestamp = clock.UtcNow
        });

        clock.Advance(TimeSpan.FromMinutes(6));

        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Claude,
            SessionId = "fresh-work",
            Event = AgentEventKind.ToolUse,
            Status = AgentVisualState.Working,
            ToolName = "run_command",
            Title = "Working",
            Summary = "Fresh",
            Timestamp = clock.UtcNow
        });

        // 10m 1s after stale-think (4m 1s after fresh-work)
        clock.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(1));

        store.ExpireStaleActiveSessions();

        Assert.Equal(AgentVisualState.Idle, store.Sessions["antigravity:stale-think"].Status);
        Assert.Equal(AgentVisualState.Working, store.Sessions["claude:fresh-work"].Status);
        Assert.Single(store.ActiveSessions);
        Assert.Equal("claude:fresh-work", store.ActiveSessions[0].Id);
    }

    [Fact]
    public void VisualStatePriority_AndCapsuleAndLiveSubtitleCopy()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
        var prefs = new InMemoryPreferencesStore();
        var foreground = new FakeForegroundAppProvider { CurrentAppId = "explorer" };
        var activator = new FakeWindowActivator();
        var sound = new FakeSoundPlayer();

        var store = new AgentStateStore(prefs, foreground, activator, sound, clock);

        Assert.Equal(AgentVisualState.Idle, store.EffectiveVisualState);
        Assert.Equal("待命中", store.CapsuleStatusText);
        Assert.Null(store.LiveActivitySubtitle);

        // Thinking
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "s1",
            Event = AgentEventKind.Thinking,
            Status = AgentVisualState.Thinking,
            Title = "T",
            Summary = "S",
            Timestamp = clock.UtcNow
        });
        Assert.Equal(AgentVisualState.Thinking, store.EffectiveVisualState);
        Assert.Equal("思考中...", store.CapsuleStatusText);
        Assert.Equal("AGY · 思考中...", store.LiveActivitySubtitle);

        // Working beats Thinking
        clock.Advance(TimeSpan.FromSeconds(2));
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Claude,
            SessionId = "s2",
            Event = AgentEventKind.ToolUse,
            Status = AgentVisualState.Working,
            ToolName = "run_command",
            Title = "W",
            Summary = "S",
            Timestamp = clock.UtcNow
        });
        Assert.Equal(AgentVisualState.Working, store.EffectiveVisualState);
        Assert.Equal("2 个任务进行中", store.CapsuleStatusText);
        Assert.Equal("CLD · 运行终端命令", store.LiveActivitySubtitle);

        // Done (unread) beats Working
        clock.Advance(TimeSpan.FromSeconds(43)); // s1 total = 45s
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "s1",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "D",
            Summary = "S",
            TargetBundleId = "antigravity",
            Timestamp = clock.UtcNow
        });
        Assert.Equal(AgentVisualState.Done, store.EffectiveVisualState);
        Assert.Equal("任务已完成 · 点击查看", store.CapsuleStatusText);
        Assert.Null(store.LiveActivitySubtitle);
        Assert.Equal("45s", store.UnreadNotifications[0].FormattedDuration);

        // Waiting beats Done
        clock.Advance(TimeSpan.FromSeconds(20)); // s2 total = 63s (1m 3s) -> test 65s below too
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Claude,
            SessionId = "s2",
            Event = AgentEventKind.Waiting,
            Status = AgentVisualState.Waiting,
            Title = "Wait",
            Summary = "S",
            TargetBundleId = "claude",
            Timestamp = clock.UtcNow
        });
        Assert.Equal(AgentVisualState.Waiting, store.EffectiveVisualState);
        Assert.Equal("等待你的确认", store.CapsuleStatusText);

        // Error beats Waiting
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Codex,
            SessionId = "s3",
            Event = AgentEventKind.Error,
            Status = AgentVisualState.Error,
            Title = "Err",
            Summary = "S",
            TargetBundleId = "codex",
            Timestamp = clock.UtcNow
        });
        Assert.Equal(AgentVisualState.Error, store.EffectiveVisualState);
        Assert.Equal("任务出错 · 点击查看", store.CapsuleStatusText);

        // Verify FormattedDuration formatting boundaries
        var subSecond = new AgentNotification
        {
            Id = Guid.NewGuid(),
            SessionKey = "k",
            Source = AgentSource.Antigravity,
            Status = AgentVisualState.Done,
            TargetAppId = "antigravity",
            DurationSeconds = 0.8,
            CreatedAt = clock.UtcNow
        };
        var fortyFive = subSecond with { DurationSeconds = 45.0 };
        var sixtyFive = subSecond with { DurationSeconds = 65.0 };

        Assert.Null(subSecond.FormattedDuration);
        Assert.Equal("45s", fortyFive.FormattedDuration);
        Assert.Equal("1m 5s", sixtyFive.FormattedDuration);
    }

    [Fact]
    public void AcknowledgeAndActivate_AndActivatePrimaryOrAntigravity_AndHistoryCap20()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
        var prefs = new InMemoryPreferencesStore();
        var foreground = new FakeForegroundAppProvider { CurrentAppId = "explorer" };
        var activator = new FakeWindowActivator();
        var sound = new FakeSoundPlayer();

        var store = new AgentStateStore(prefs, foreground, activator, sound, clock);

        // Default with nothing active activates Antigravity
        store.ActivatePrimaryOrAntigravity();
        Assert.Single(activator.Calls);
        Assert.Equal(("antigravity", AgentSource.Antigravity, (string?)null), activator.Calls[0]);

        // SetTargetApp persists override case-insensitively
        store.SetTargetApp(AgentSource.Antigravity, "code");
        Assert.Equal("code", store.ResolveTargetAppId(AgentSource.Antigravity, null));
        Assert.True(prefs.SavedCount > 0);
        Assert.Equal("code", prefs.Current.TargetAppOverrides["ANTIGRAVITY"]);

        // Incoming event with workspaceName -> AcknowledgeAndActivate dismisses & passes workspaceName
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "s-ack",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "Done",
            Summary = "Summary",
            WorkspaceName = "Seekinward",
            Timestamp = clock.UtcNow
        });

        var notification = Assert.Single(store.UnreadNotifications);
        store.AcknowledgeAndActivate(notification);

        Assert.Empty(store.UnreadNotifications);
        Assert.Equal(2, activator.Calls.Count);
        Assert.Equal(("code", AgentSource.Antigravity, "Seekinward"), activator.Calls[1]);

        // 25 notifications cap RecentHistory to 20 newest-first
        for (var i = 1; i <= 25; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            store.HandleIncomingEvent(new AgentEvent
            {
                Source = AgentSource.Codex,
                SessionId = $"hist-{i}",
                Event = AgentEventKind.Stop,
                Status = AgentVisualState.Done,
                Title = $"Item {i}",
                Summary = $"Summary {i}",
                Timestamp = clock.UtcNow
            });
        }

        Assert.Equal(20, store.RecentHistory.Count);
        Assert.Equal("Item 25", store.RecentHistory[0].Title);
        Assert.Equal("Item 6", store.RecentHistory[^1].Title);
    }

    [Fact]
    public void PreferencesRepository_RoundTripAndCorruptedJsonFallback()
    {
        var path = Path.Combine(_tempDir, "prefs.json");
        var repo = new PreferencesRepository(path);

        // Missing file returns clean defaults
        var initial = repo.Load();
        Assert.Equal(DisplayMode.Pet, initial.DisplayMode);
        Assert.Equal(RobotSizePreset.Medium, initial.RobotSize);
        Assert.Equal(SoundOption.Glass, initial.SoundOption);
        Assert.Equal(HotKeyPreset.AltShiftP, initial.HotKeyPreset);
        Assert.False(initial.HideInFullScreen);
        Assert.False(initial.AutoShowOnAlertWhenHidden);
        Assert.False(initial.HasSavedOrigin);

        // Save custom preferences and round-trip
        var custom = new PreferencesData
        {
            DisplayMode = DisplayMode.Capsule,
            RobotSize = RobotSizePreset.Large,
            SoundOption = SoundOption.Hero,
            HideInFullScreen = true,
            HotKeyPreset = HotKeyPreset.CtrlAltS,
            AutoShowOnAlertWhenHidden = true,
            HasSavedOrigin = true,
            SavedOriginX = 123.5,
            SavedOriginY = 456.25,
            TargetAppOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["antigravity"] = "code",
                ["claude"] = "windowsterminal"
            }
        };

        repo.Save(custom);
        Assert.True(File.Exists(path));

        var reloaded = repo.Load();
        Assert.Equal(DisplayMode.Capsule, reloaded.DisplayMode);
        Assert.Equal(RobotSizePreset.Large, reloaded.RobotSize);
        Assert.Equal(SoundOption.Hero, reloaded.SoundOption);
        Assert.True(reloaded.HideInFullScreen);
        Assert.Equal(HotKeyPreset.CtrlAltS, reloaded.HotKeyPreset);
        Assert.True(reloaded.AutoShowOnAlertWhenHidden);
        Assert.True(reloaded.HasSavedOrigin);
        Assert.Equal(123.5, reloaded.SavedOriginX);
        Assert.Equal(456.25, reloaded.SavedOriginY);
        // Case-insensitive lookup preserved after JSON deserialization
        Assert.Equal("code", reloaded.TargetAppOverrides["ANTIGRAVITY"]);
        Assert.Equal("windowsterminal", reloaded.TargetAppOverrides["Claude"]);

        // Corrupted JSON falls back to clean defaults
        File.WriteAllText(path, "{ this is not valid json !!!");
        var fallback = repo.Load();
        Assert.Equal(DisplayMode.Pet, fallback.DisplayMode);
        Assert.Equal(RobotSizePreset.Medium, fallback.RobotSize);
        Assert.Empty(fallback.TargetAppOverrides);
    }

    [Fact]
    public void SaveOrigin_GuardsNonFiniteValues_AndTriggerTestEventAndDismissAllWork()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
        var prefs = new InMemoryPreferencesStore();
        var foreground = new FakeForegroundAppProvider { CurrentAppId = "antigravity" };
        var activator = new FakeWindowActivator();
        var sound = new FakeSoundPlayer();

        var store = new AgentStateStore(prefs, foreground, activator, sound, clock);

        store.SaveOrigin(double.NaN, 100);
        store.SaveOrigin(100, double.PositiveInfinity);
        Assert.Null(store.LoadSavedOrigin());

        store.SaveOrigin(250.5, 420.25);
        Assert.Equal((250.5, 420.25), store.LoadSavedOrigin());

        store.TriggerTestEvent(AgentSource.Antigravity, AgentVisualState.Done);
        Assert.Single(store.UnreadNotifications);
        Assert.Equal(AgentVisualState.Done, store.EffectiveVisualState);

        store.DismissAllUnread();
        Assert.Empty(store.UnreadNotifications);
        Assert.Equal(AgentVisualState.Idle, store.EffectiveVisualState);
    }

    [Fact]
    public void PreferencesRepository_SanitizesOutOfRangeEnumsAndNonFiniteCoordinatesOnLoadAndSave()
    {
        var path = Path.Combine(_tempDir, "sanitize-prefs.json");
        var repo = new PreferencesRepository(path);

        File.WriteAllText(
            path,
            """{"displayMode": 999, "robotSize": -1, "soundOption": 42, "hotKeyPreset": 100}""");

        var loaded = repo.Load();
        Assert.Equal(DisplayMode.Pet, loaded.DisplayMode);
        Assert.Equal(RobotSizePreset.Medium, loaded.RobotSize);
        Assert.Equal(SoundOption.Glass, loaded.SoundOption);
        Assert.Equal(HotKeyPreset.AltShiftP, loaded.HotKeyPreset);

        var dirty = new PreferencesData
        {
            DisplayMode = (DisplayMode)999,
            RobotSize = (RobotSizePreset)(-1),
            SoundOption = (SoundOption)42,
            HotKeyPreset = (HotKeyPreset)100,
            HasSavedOrigin = true,
            SavedOriginX = double.NaN,
            SavedOriginY = double.PositiveInfinity
        };

        repo.Save(dirty);
        Assert.True(File.Exists(path));

        var reloaded = repo.Load();
        Assert.Equal(DisplayMode.Pet, reloaded.DisplayMode);
        Assert.Equal(RobotSizePreset.Medium, reloaded.RobotSize);
        Assert.Equal(SoundOption.Glass, reloaded.SoundOption);
        Assert.Equal(HotKeyPreset.AltShiftP, reloaded.HotKeyPreset);
        Assert.False(reloaded.HasSavedOrigin);
        Assert.Equal(0, reloaded.SavedOriginX);
        Assert.Equal(0, reloaded.SavedOriginY);
    }

    [Fact]
    public void TerminalEvent_InheritsTargetAppId_AndFrontmostDoneClearsSameSessionUnreadEvenAfterOverrideChange()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
        var prefs = new InMemoryPreferencesStore();
        var foreground = new FakeForegroundAppProvider { CurrentAppId = "explorer" };
        var activator = new FakeWindowActivator();
        var sound = new FakeSoundPlayer();

        var store = new AgentStateStore(prefs, foreground, activator, sound, clock);

        // Prior event provides TargetBundleId "code"
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "s-inherit",
            Event = AgentEventKind.Thinking,
            Status = AgentVisualState.Thinking,
            Title = "Thinking",
            Summary = "Analyzing",
            TargetBundleId = "code",
            Timestamp = clock.UtcNow
        });

        // Waiting without TargetBundleId inherits "code"
        clock.Advance(TimeSpan.FromSeconds(4));
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "s-inherit",
            Event = AgentEventKind.Waiting,
            Status = AgentVisualState.Waiting,
            Title = "Waiting",
            Summary = "Confirm",
            TargetBundleId = null,
            Timestamp = clock.UtcNow
        });

        var waitingNotif = Assert.Single(store.UnreadNotifications);
        Assert.Equal("code", waitingNotif.TargetAppId);

        // User switches target override for Antigravity and focuses that app
        store.SetTargetApp(AgentSource.Antigravity, "windowsterminal");
        foreground.CurrentAppId = "windowsterminal";

        // Frontmost-suppressed Done for the same session clears the stale unread Waiting bubble (which had TargetAppId "code")
        clock.Advance(TimeSpan.FromSeconds(5));
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Antigravity,
            SessionId = "s-inherit",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "Done",
            Summary = "Complete",
            Timestamp = clock.UtcNow
        });

        Assert.Empty(store.UnreadNotifications);
        Assert.Equal(AgentVisualState.Idle, store.Sessions["antigravity:s-inherit"].Status);
    }

    [Fact]
    public void DismissOrAcknowledge_OlderHistoryItem_DoesNotResetNewerUnreadNotificationForSameSession()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
        var prefs = new InMemoryPreferencesStore();
        var foreground = new FakeForegroundAppProvider { CurrentAppId = "explorer" };
        var activator = new FakeWindowActivator();
        var sound = new FakeSoundPlayer();

        var store = new AgentStateStore(prefs, foreground, activator, sound, clock);

        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Claude,
            SessionId = "same-sess",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "First Done",
            Summary = "First",
            WorkspaceName = "RepoA",
            Timestamp = clock.UtcNow
        });
        var olderHistoryItem = Assert.Single(store.UnreadNotifications);

        clock.Advance(TimeSpan.FromSeconds(10));
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Claude,
            SessionId = "same-sess",
            Event = AgentEventKind.Error,
            Status = AgentVisualState.Error,
            Title = "Newer Error",
            Summary = "Second",
            WorkspaceName = "RepoA",
            Timestamp = clock.UtcNow
        });
        var newerUnread = Assert.Single(store.UnreadNotifications);
        Assert.NotEqual(olderHistoryItem.Id, newerUnread.Id);

        // Dismissing the older history item is a no-op on newer unread & session
        store.Dismiss(olderHistoryItem);
        Assert.Single(store.UnreadNotifications);
        Assert.Equal(newerUnread.Id, store.UnreadNotifications[0].Id);
        Assert.Equal(AgentVisualState.Error, store.Sessions["claude:same-sess"].Status);

        // AcknowledgeAndActivate on older history item activates window but does NOT clear newer unread or reset session
        store.AcknowledgeAndActivate(olderHistoryItem);
        Assert.Single(activator.Calls);
        Assert.Single(store.UnreadNotifications);
        Assert.Equal(newerUnread.Id, store.UnreadNotifications[0].Id);
        Assert.Equal(AgentVisualState.Error, store.Sessions["claude:same-sess"].Status);
    }

    [Fact]
    public void DurationAndStaleExpirationEdgeCases_AndOverflowAndAudioSafety()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));
        var prefs = new InMemoryPreferencesStore();
        var foreground = new FakeForegroundAppProvider { CurrentAppId = "explorer" };
        var activator = new FakeWindowActivator();
        var sound = new ThrowingSoundPlayer();

        var store = new AgentStateStore(prefs, foreground, activator, sound, clock);
        store.IsPanelHidden = true;
        store.AutoShowOnAlertWhenHidden = true;

        var eventsOrder = new List<string>();
        store.OnStateChanged += () => eventsOrder.Add($"state:{store.UnreadNotifications.Count}");
        store.OnAutoShowRequested += () => eventsOrder.Add($"autoshow:{store.UnreadNotifications.Count}");

        // Idle -> Done has null duration; audio exception does not break notification/auto-show
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Codex,
            SessionId = "s-idle",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Idle,
            Title = "Idle",
            Summary = "Reset",
            Timestamp = clock.UtcNow
        });

        clock.Advance(TimeSpan.FromSeconds(15));
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Codex,
            SessionId = "s-idle",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "Done",
            Summary = "From idle",
            Timestamp = clock.UtcNow
        });

        var idleToDone = Assert.Single(store.UnreadNotifications);
        Assert.Null(idleToDone.DurationSeconds);
        // NotifyViewsChanged happened before OnAutoShowRequested
        var stateIdx = eventsOrder.FindLastIndex(e => e == "state:1");
        var showIdx = eventsOrder.FindLastIndex(e => e == "autoshow:1");
        Assert.True(stateIdx >= 0 && showIdx > stateIdx);

        // Thinking -> Waiting -> Done preserves original StartedAt
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Claude,
            SessionId = "s-wait",
            Event = AgentEventKind.Thinking,
            Status = AgentVisualState.Thinking,
            Title = "Think",
            Summary = "Start",
            Timestamp = clock.UtcNow
        });

        clock.Advance(TimeSpan.FromSeconds(20));
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Claude,
            SessionId = "s-wait",
            Event = AgentEventKind.Waiting,
            Status = AgentVisualState.Waiting,
            Title = "Wait",
            Summary = "Approval",
            Timestamp = clock.UtcNow
        });
        Assert.Equal(20.0, store.UnreadNotifications[0].DurationSeconds);

        // Advance > 10 minutes: ExpireStaleActiveSessions must NOT expire Waiting
        clock.Advance(TimeSpan.FromMinutes(15));
        store.ExpireStaleActiveSessions();
        Assert.Equal(AgentVisualState.Waiting, store.Sessions["claude:s-wait"].Status);

        // Waiting -> Done preserves original Thinking StartedAt (20s + 15m = 920s)
        store.HandleIncomingEvent(new AgentEvent
        {
            Source = AgentSource.Claude,
            SessionId = "s-wait",
            Event = AgentEventKind.Stop,
            Status = AgentVisualState.Done,
            Title = "Done",
            Summary = "Resumed",
            Timestamp = clock.UtcNow
        });
        Assert.Equal(920.0, store.UnreadNotifications[0].DurationSeconds);
        Assert.Equal("15m 20s", store.UnreadNotifications[0].FormattedDuration);

        // Overflow guard on FormattedDuration
        var huge = idleToDone with { DurationSeconds = double.MaxValue };
        Assert.Null(huge.FormattedDuration);
    }

    private sealed class ThrowingSoundPlayer : ISoundPlayer
    {
        public void Play(SoundOption option) => throw new InvalidOperationException("Audio device unavailable");
    }

    private sealed class FakeClock(DateTimeOffset start) : IClock
    {
        public DateTimeOffset UtcNow { get; private set; } = start;

        public void Advance(TimeSpan delta) => UtcNow += delta;
    }

    private sealed class InMemoryPreferencesStore : IPreferencesStore
    {
        public PreferencesData Current { get; private set; } = new();
        public int SavedCount { get; private set; }

        public PreferencesData Load() => Current;

        public void Save(PreferencesData data)
        {
            Current = data;
            SavedCount++;
        }
    }

    private sealed class FakeForegroundAppProvider : IForegroundAppProvider
    {
        public string? CurrentAppId { get; set; }
        public string? GetForegroundAppId() => CurrentAppId;
    }

    private sealed class FakeWindowActivator : IWindowActivator
    {
        public List<(string AppId, AgentSource FallbackSource, string? WorkspaceName)> Calls { get; } = [];

        public void Activate(string appId, AgentSource fallbackSource, string? workspaceName = null)
        {
            Calls.Add((appId, fallbackSource, workspaceName));
        }
    }

    private sealed class FakeSoundPlayer : ISoundPlayer
    {
        public List<SoundOption> PlayedOptions { get; } = [];
        public void Play(SoundOption option) => PlayedOptions.Add(option);
    }
}
