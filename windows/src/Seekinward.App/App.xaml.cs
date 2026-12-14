using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Seekinward.App.Models;
using Seekinward.App.Platform;
using Seekinward.App.State;
using Seekinward.App.Views;
using Seekinward.SharedProtocol;
using Application = System.Windows.Application;

namespace Seekinward.App;

/// <summary>
/// Single-instance WPF application entry point wiring IPC, foreground/fullscreen monitoring,
/// global hotkey, floating companion window, system tray, and periodic housekeeping.
/// </summary>
public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\Seekinward.DesktopCompanion.SingleInstance";

    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private volatile bool _isExiting;
    private int _refreshQueued;
    private int _menuRebuildQueued;

    private ForegroundMonitor? _foregroundMonitor;
    private GlobalHotKeyManager? _hotKeyManager;
    private SoundPlayerService? _soundPlayer;
    private AgentStateStore? _store;
    private PipeServer? _pipeServer;
    private FloatingCompanionWindow? _window;
    private TrayIconController? _tray;
    private DispatcherTimer? _housekeepingTimer;
    private bool _fullScreenHidden;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        _ownsMutex = createdNew;
        if (!createdNew)
        {
            // Ask running instance to unhide and exit gracefully without releasing an unowned mutex.
            _ = PipeClient.TrySend(new AgentEvent
            {
                Source = AgentSource.Custom,
                SessionId = "single-instance-wake",
                Event = AgentEventKind.Ping,
                Status = AgentVisualState.Idle
            }, timeoutMs: 150);
            Shutdown(0);
            return;
        }

        _soundPlayer = new SoundPlayerService();
        _foregroundMonitor = new ForegroundMonitor(() => _window?.WindowHandle ?? IntPtr.Zero);
        var activator = new WindowActivator();
        var prefs = new PreferencesRepository();

        _store = new AgentStateStore(prefs, _foregroundMonitor, activator, _soundPlayer);
        _window = new FloatingCompanionWindow(_store);
        _window.HideRequested += () => SetUserHidden(true);

        _tray = new TrayIconController(
            store: _store,
            onToggleVisibility: () =>
            {
                if (_store is not null)
                {
                    SetUserHidden(!_store.IsPanelHidden);
                }
            },
            onDockPreset: preset => _window?.DockTo(preset),
            onPreviewSound: opt => _soundPlayer?.Play(opt),
            onQuit: () => PostToUi(() => Shutdown(0)));

        _store.OnStateChanged += QueueWindowRefresh;
        _store.OnMenuNeedsUpdate += QueueMenuRebuild;
        _store.OnAutoShowRequested += () => PostToUi(() => SetUserHidden(false));
        _store.OnFullScreenBehaviorChanged += hide => PostToUi(() =>
        {
            if (_store is null || _window is null)
            {
                return;
            }

            _foregroundMonitor?.PollFullScreenChange();
            _fullScreenHidden = hide && (_foregroundMonitor?.IsForegroundFullScreen() ?? false);
            _window.ApplyVisibility(_store.IsPanelHidden, _fullScreenHidden);
        });
        _store.OnHotKeyPresetChanged += preset => PostToUi(() => ApplyHotKey(preset));

        _foregroundMonitor.ForegroundAppChanged += appId =>
            PostToUi(() => _store?.HandleActivatedApplication(appId));
        _foregroundMonitor.FullScreenStateChanged += isFullScreen =>
            PostToUi(() =>
            {
                if (_store is null || _window is null)
                {
                    return;
                }

                _fullScreenHidden = _store.HideInFullScreen && isFullScreen;
                _window.ApplyVisibility(_store.IsPanelHidden, _fullScreenHidden);
            });
        _foregroundMonitor.Start();

        _window.SourceInitialized += (_, _) =>
        {
            if (_isExiting || _hotKeyManager is not null || _window is null || _store is null)
            {
                return;
            }

            if (HwndSource.FromHwnd(_window.WindowHandle) is { } source)
            {
                _hotKeyManager = new GlobalHotKeyManager();
                _hotKeyManager.HotKeyPressed += () => PostToUi(() =>
                {
                    if (_store is not null)
                    {
                        SetUserHidden(!_store.IsPanelHidden);
                    }
                });
                _hotKeyManager.Attach(source);
                ApplyHotKey(_store.HotKeyPreset);
            }
        };

        try
        {
            var server = new PipeServer(SeekinwardPaths.DefaultPipeName, ev =>
                PostToUi(() => _store?.HandleIncomingEvent(ev)));
            server.Start();
            _pipeServer = server;
        }
        catch
        {
            // Keep companion UI and tray usable even if named pipe startup fails.
        }

        _housekeepingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _housekeepingTimer.Tick += (_, _) =>
        {
            if (_isExiting)
            {
                return;
            }

            _store?.ExpireStaleActiveSessions();
            _foregroundMonitor?.PollFullScreenChange();
        };
        _housekeepingTimer.Start();

        _window.RestoreOrDockDefault();
        _ = new WindowInteropHelper(_window).EnsureHandle();
        _fullScreenHidden = _store.HideInFullScreen && _foregroundMonitor.IsForegroundFullScreen();
        _foregroundMonitor.PollFullScreenChange();
        _window.ApplyVisibility(_store.IsPanelHidden, _fullScreenHidden);
        QueueMenuRebuild();
    }

    private bool PostToUi(Action action)
    {
        if (_isExiting)
        {
            return false;
        }

        var dispatcher = Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
            return false;
        }

        _ = dispatcher.BeginInvoke(() =>
        {
            if (_isExiting)
            {
                return;
            }

            action();
        });
        return true;
    }

    private void QueueWindowRefresh()
    {
        if (_isExiting || Interlocked.Exchange(ref _refreshQueued, 1) == 1)
        {
            return;
        }

        if (!PostToUi(() =>
        {
            Interlocked.Exchange(ref _refreshQueued, 0);
            _window?.RefreshVisualsAndLayout();
        }))
        {
            Interlocked.Exchange(ref _refreshQueued, 0);
        }
    }

    private void QueueMenuRebuild()
    {
        if (_isExiting || Interlocked.Exchange(ref _menuRebuildQueued, 1) == 1)
        {
            return;
        }

        if (!PostToUi(() =>
        {
            Interlocked.Exchange(ref _menuRebuildQueued, 0);
            _tray?.RebuildMenu();
        }))
        {
            Interlocked.Exchange(ref _menuRebuildQueued, 0);
        }
    }

    private void ApplyHotKey(HotKeyPreset preset)
    {
        if (_isExiting || _hotKeyManager is null || _store is null)
        {
            return;
        }

        _hotKeyManager.Register(preset);
        _store.HotKeyRegistrationFailed = _hotKeyManager.LastRegistrationFailed;
        QueueMenuRebuild();
    }

    private void SetUserHidden(bool hidden)
    {
        if (_isExiting || _store is null || _window is null)
        {
            return;
        }

        _store.IsPanelHidden = hidden;
        _window.ApplyVisibility(hidden, _fullScreenHidden);
        QueueMenuRebuild();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _isExiting = true;

        _housekeepingTimer?.Stop();
        _housekeepingTimer = null;

        if (_hotKeyManager is not null)
        {
            _hotKeyManager.Dispose();
            _hotKeyManager = null;
        }

        if (_window is not null)
        {
            try
            {
                _window.AllowClose = true;
                _window.Close();
            }
            catch
            {
                // Ignore window close errors during shutdown.
            }

            _window = null;
        }

        if (_foregroundMonitor is not null)
        {
            _foregroundMonitor.Dispose();
            _foregroundMonitor = null;
        }

        if (_tray is not null)
        {
            _tray.Dispose();
            _tray = null;
        }

        if (_pipeServer is not null)
        {
            var server = _pipeServer;
            _pipeServer = null;
            try
            {
                server.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
            }
            catch
            {
                // Bounded shutdown: never hang app exit on pipe teardown.
            }
        }

        if (_singleInstanceMutex is not null)
        {
            if (_ownsMutex)
            {
                try
                {
                    _singleInstanceMutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                    // Mutex already released or abandoned.
                }

                _ownsMutex = false;
            }

            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }

        base.OnExit(e);
    }
}
