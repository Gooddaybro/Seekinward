using System.Diagnostics;
using System.Runtime.InteropServices;
using Seekinward.App.State;

namespace Seekinward.App.Platform;

/// <summary>
/// Tracks Windows foreground application switches via WinEvent hooks and detects fullscreen windows.
/// </summary>
public sealed class ForegroundMonitor : IForegroundAppProvider, IDisposable
{
    private static readonly HashSet<string> ShellWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd"
    };

    private readonly Func<IntPtr> _selfHwndProvider;
    // Retain delegate reference on the instance so GC cannot collect the callback while WinEventHook is active.
    private readonly NativeMethods.WinEventDelegate _eventCallback;
    private readonly object _sync = new();

    private IntPtr _winEventHook;
    private volatile bool _disposed;
    private bool _lastFullScreen;

    public ForegroundMonitor(Func<IntPtr> selfHwndProvider)
    {
        ArgumentNullException.ThrowIfNull(selfHwndProvider);
        _selfHwndProvider = selfHwndProvider;
        _eventCallback = OnWinEvent;
    }

    public event Action<string?>? ForegroundAppChanged;
    public event Action<bool>? FullScreenStateChanged;

    public void Start()
    {
        lock (_sync)
        {
            if (_disposed || _winEventHook != IntPtr.Zero)
            {
                return;
            }

            _winEventHook = NativeMethods.SetWinEventHook(
                NativeMethods.EVENT_SYSTEM_FOREGROUND,
                NativeMethods.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero,
                _eventCallback,
                0,
                0,
                NativeMethods.WINEVENT_OUTOFCONTEXT);
        }
    }

    public string? GetForegroundAppId()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        return ResolveAppIdForWindow(hwnd);
    }

    internal static string? ResolveAppIdForWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0)
        {
            return null;
        }

        var appId = TryGetProcessAppId(pid);
        if (!string.Equals(appId, "applicationframehost", StringComparison.Ordinal))
        {
            return appId;
        }

        // UWP/MSIX windows are hosted under ApplicationFrameHost; inspect child windows to unwrap the real app process.
        string? unwrapped = null;
        NativeMethods.EnumChildWindows(
            hwnd,
            (childHwnd, lParam) =>
            {
                _ = NativeMethods.GetWindowThreadProcessId(childHwnd, out var childPid);
                if (childPid == 0 || childPid == pid)
                {
                    return true;
                }

                var childAppId = TryGetProcessAppId(childPid);
                if (string.IsNullOrEmpty(childAppId) ||
                    string.Equals(childAppId, "applicationframehost", StringComparison.Ordinal))
                {
                    return true;
                }

                unwrapped = childAppId;
                return false;
            },
            IntPtr.Zero);

        return unwrapped ?? appId;
    }

    public bool IsForegroundFullScreen()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var selfHwnd = _selfHwndProvider();
        if (selfHwnd != IntPtr.Zero && hwnd == selfHwnd)
        {
            return false;
        }

        if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd))
        {
            return false;
        }

        var className = NativeMethods.GetClassNameText(hwnd);
        if (ShellWindowClasses.Contains(className))
        {
            return false;
        }

        if (!NativeMethods.GetWindowRect(hwnd, out var rect))
        {
            return false;
        }

        if (rect.Right <= rect.Left || rect.Bottom <= rect.Top)
        {
            return false;
        }

        var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
        {
            return false;
        }

        var mi = new NativeMethods.MONITORINFO
        {
            cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>()
        };

        if (!NativeMethods.GetMonitorInfo(monitor, ref mi))
        {
            return false;
        }

        return IsFullScreenRect(
            rect,
            mi.rcMonitor,
            NativeMethods.IsZoomed(hwnd),
            NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE).ToInt64());
    }

    internal static bool IsFullScreenRect(
        NativeMethods.RECT windowRect,
        NativeMethods.RECT monitorRect,
        bool isMaximized,
        long windowStyle)
    {
        if (windowRect.Right <= windowRect.Left || windowRect.Bottom <= windowRect.Top)
        {
            return false;
        }

        // Normal maximized framed windows can overshoot rcMonitor (auto-hide taskbar / secondary monitor); exclude them.
        if (isMaximized &&
            (windowStyle & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION &&
            (windowStyle & NativeMethods.WS_THICKFRAME) != 0)
        {
            return false;
        }

        return windowRect.Left <= monitorRect.Left + 1 &&
               windowRect.Top <= monitorRect.Top + 1 &&
               windowRect.Right >= monitorRect.Right - 1 &&
               windowRect.Bottom >= monitorRect.Bottom - 1;
    }

    public void PollFullScreenChange()
    {
        var current = IsForegroundFullScreen();
        bool changed;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            changed = current != _lastFullScreen;
            if (changed)
            {
                _lastFullScreen = current;
            }
        }

        if (changed)
        {
            InvokeSafely(FullScreenStateChanged, current);
        }
    }

    public void Dispose()
    {
        IntPtr hookToFree;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            hookToFree = _winEventHook;
            _winEventHook = IntPtr.Zero;
        }

        if (hookToFree != IntPtr.Zero)
        {
            _ = NativeMethods.UnhookWinEvent(hookToFree);
        }
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        try
        {
            if (_disposed)
            {
                return;
            }

            var targetHwnd = hwnd != IntPtr.Zero ? hwnd : NativeMethods.GetForegroundWindow();
            var appId = ResolveAppIdForWindow(targetHwnd);
            InvokeSafely(ForegroundAppChanged, appId);
            PollFullScreenChange();
        }
        catch
        {
            // Never let a managed exception escape across the native user32.dll callback boundary.
        }
    }

    private static string? TryGetProcessAppId(uint pid)
    {
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            var name = proc.ProcessName.Trim().ToLowerInvariant();
            if (name.EndsWith(".exe", StringComparison.Ordinal))
            {
                name = name[..^4];
            }

            return string.IsNullOrEmpty(name) ? null : name;
        }
        catch
        {
            return null;
        }
    }

    private static void InvokeSafely<T>(Action<T>? handler, T arg)
    {
        if (handler is null)
        {
            return;
        }

        foreach (var subscriber in handler.GetInvocationList())
        {
            try
            {
                ((Action<T>)subscriber)(arg);
            }
            catch
            {
                // Isolate subscriber failures from the Win32 message loop.
            }
        }
    }
}
