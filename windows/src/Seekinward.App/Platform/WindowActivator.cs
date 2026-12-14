using Seekinward.App.State;
using Seekinward.SharedProtocol;

namespace Seekinward.App.Platform;

/// <summary>
/// Resolves target application windows by candidate priority and workspace title, then brings them to the foreground.
/// </summary>
public sealed class WindowActivator : IWindowActivator
{
    internal sealed record TopWindowInfo(IntPtr Handle, string AppId, string Title);

    public void Activate(string appId, AgentSource fallbackSource, string? workspaceName = null)
    {
        var candidates = BuildCandidates(appId, fallbackSource);
        var windows = EnumerateVisibleTopLevelWindows();
        var best = SelectBestWindow(windows, candidates, workspaceName);
        if (best is not null)
        {
            BringToFront(best.Handle);
        }
    }

    internal static IReadOnlyList<string> BuildCandidates(string? primary, AgentSource source)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Add(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            var normalized = value.Trim().ToLowerInvariant();
            if (normalized.EndsWith(".exe", StringComparison.Ordinal))
            {
                normalized = normalized[..^4];
            }

            if (normalized.Length > 0 && seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        Add(primary);
        Add(source.DefaultTargetAppId());

        switch (source)
        {
            case AgentSource.Claude:
                Add("claude");
                Add("code");
                Add("windowsterminal");
                Add("powershell");
                Add("pwsh");
                break;
            case AgentSource.Codex:
                Add("codex");
                Add("code");
                Add("windowsterminal");
                Add("powershell");
                Add("pwsh");
                break;
            case AgentSource.Custom:
                Add("windowsterminal");
                Add("code");
                Add("powershell");
                break;
        }

        return result;
    }

    internal static TopWindowInfo? SelectBestWindow(
        IReadOnlyList<TopWindowInfo> windows,
        IReadOnlyList<string> candidates,
        string? workspaceName)
    {
        if (windows.Count == 0 || candidates.Count == 0)
        {
            return null;
        }

        var trimmedWorkspace = string.IsNullOrWhiteSpace(workspaceName) ? null : workspaceName.Trim();

        foreach (var candidate in candidates)
        {
            TopWindowInfo? firstMatch = null;
            foreach (var window in windows)
            {
                if (!string.Equals(window.AppId, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                firstMatch ??= window;

                if (trimmedWorkspace is not null &&
                    window.Title.Contains(trimmedWorkspace, StringComparison.OrdinalIgnoreCase))
                {
                    return window;
                }
            }

            if (firstMatch is not null)
            {
                return firstMatch;
            }
        }

        return null;
    }

    private static IReadOnlyList<TopWindowInfo> EnumerateVisibleTopLevelWindows()
    {
        var windows = new List<TopWindowInfo>();

        NativeMethods.EnumWindows(
            (hWnd, lParam) =>
            {
                if (!NativeMethods.IsWindowVisible(hWnd))
                {
                    return true;
                }

                var exStyle = NativeMethods.GetWindowLongPtr(hWnd, NativeMethods.GWL_EXSTYLE).ToInt64();
                if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0)
                {
                    return true;
                }

                // Skip cloaked Windows 10/11 UWP or inactive virtual-desktop windows.
                if (NativeMethods.DwmGetWindowAttribute(
                        hWnd,
                        NativeMethods.DWMWA_CLOAKED,
                        out var cloaked,
                        sizeof(int)) == 0 &&
                    cloaked != 0)
                {
                    return true;
                }

                var title = NativeMethods.GetWindowTextString(hWnd);
                if (string.IsNullOrWhiteSpace(title))
                {
                    return true;
                }

                var appId = ForegroundMonitor.ResolveAppIdForWindow(hWnd);
                if (string.IsNullOrWhiteSpace(appId))
                {
                    return true;
                }

                windows.Add(new TopWindowInfo(hWnd, appId, title));
                return true;
            },
            IntPtr.Zero);

        return windows;
    }

    private static void BringToFront(IntPtr targetHwnd)
    {
        if (targetHwnd == IntPtr.Zero)
        {
            return;
        }

        var targetThreadId = NativeMethods.GetWindowThreadProcessId(targetHwnd, out _);
        if (targetThreadId == 0)
        {
            return;
        }

        if (NativeMethods.IsIconic(targetHwnd))
        {
            _ = NativeMethods.ShowWindow(targetHwnd, NativeMethods.SW_RESTORE);
        }

        var fgHwnd = NativeMethods.GetForegroundWindow();
        var fgThreadId = fgHwnd != IntPtr.Zero ? NativeMethods.GetWindowThreadProcessId(fgHwnd, out _) : 0;
        var currentThreadId = NativeMethods.GetCurrentThreadId();

        var attachedToForeground = false;
        var attachedToTarget = false;

        try
        {
            if (fgThreadId != 0 && fgThreadId != currentThreadId)
            {
                attachedToForeground = NativeMethods.AttachThreadInput(currentThreadId, fgThreadId, true);
            }

            if (targetThreadId != 0 && targetThreadId != currentThreadId && targetThreadId != fgThreadId)
            {
                attachedToTarget = NativeMethods.AttachThreadInput(currentThreadId, targetThreadId, true);
            }

            _ = NativeMethods.BringWindowToTop(targetHwnd);
            _ = NativeMethods.SetForegroundWindow(targetHwnd);
        }
        finally
        {
            if (attachedToTarget)
            {
                _ = NativeMethods.AttachThreadInput(currentThreadId, targetThreadId, false);
            }

            if (attachedToForeground)
            {
                _ = NativeMethods.AttachThreadInput(currentThreadId, fgThreadId, false);
            }
        }
    }
}
