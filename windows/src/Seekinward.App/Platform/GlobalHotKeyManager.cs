using System.Windows.Interop;
using Seekinward.App.Models;

namespace Seekinward.App.Platform;

/// <summary>
/// Registers a Win32 global hotkey on an attached WPF <see cref="HwndSource"/> and dispatches <see cref="HotKeyPressed"/>.
/// </summary>
public sealed class GlobalHotKeyManager : IDisposable
{
    public const int HotKeyId = 0x534B;

    private HwndSource? _source;
    private bool _isRegistered;
    private bool _disposed;

    public event Action? HotKeyPressed;

    public bool LastRegistrationFailed { get; private set; }

    public void Attach(HwndSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(GlobalHotKeyManager));
        }

        if (ReferenceEquals(_source, source))
        {
            return;
        }

        Detach();
        source.AddHook(WndProc);
        _source = source;
    }

    public void Detach()
    {
        Unregister();
        if (_source is not null)
        {
            _source.RemoveHook(WndProc);
            _source = null;
        }
    }

    public bool Register(HotKeyPreset preset)
    {
        if (_disposed)
        {
            LastRegistrationFailed = true;
            return false;
        }

        Unregister();

        var mapped = MapPreset(preset);
        if (mapped is null)
        {
            LastRegistrationFailed = false;
            return true;
        }

        if (_source is null || _source.Handle == IntPtr.Zero)
        {
            LastRegistrationFailed = true;
            return false;
        }

        var ok = NativeMethods.RegisterHotKey(
            _source.Handle,
            HotKeyId,
            mapped.Value.Modifiers,
            mapped.Value.VirtualKey);

        _isRegistered = ok;
        LastRegistrationFailed = !ok;
        return ok;
    }

    public void Unregister()
    {
        if (!_isRegistered)
        {
            return;
        }

        if (_source is not null && _source.Handle != IntPtr.Zero)
        {
            _ = NativeMethods.UnregisterHotKey(_source.Handle, HotKeyId);
        }

        _isRegistered = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Detach();
    }

    internal static (uint Modifiers, uint VirtualKey)? MapPreset(HotKeyPreset preset) => preset switch
    {
        HotKeyPreset.AltShiftP => (NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_P),
        HotKeyPreset.CtrlAltS => (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_S),
        HotKeyPreset.CtrlAltP => (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_P),
        HotKeyPreset.Disabled => null,
        _ => null
    };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam == (IntPtr)HotKeyId)
        {
            handled = true;
            try
            {
                HotKeyPressed?.Invoke();
            }
            catch
            {
                // Prevent subscriber exceptions from tearing down the WPF message pump.
            }
        }

        return IntPtr.Zero;
    }
}
