using System.Windows.Interop;
using MemCleaner.Interop;

namespace MemCleaner.Services;

public sealed class HotkeyService : IDisposable
{
    private const int HotkeyId = 0x4D43;
    private const uint ModShift = 0x0004;
    private const uint ModControl = 0x0002;
    private const uint ModNoRepeat = 0x4000;
    private const uint KeyM = 0x4D;

    private readonly HwndSource _source;
    private readonly Action _callback;
    private bool _registered;
    private bool _wanted;
    private bool _disposed;

    public HotkeyService(Action callback)
    {
        _callback = callback;
        var parameters = new HwndSourceParameters("MemCleaner.Hotkey")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            UsesPerPixelOpacity = false
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public bool SetEnabled(bool enabled)
    {
        if (_disposed)
        {
            return false;
        }

        if (enabled == _wanted)
        {
            return _registered || !enabled;
        }

        _wanted = enabled;
        if (enabled)
        {
            _registered = NativeMethods.RegisterHotKey(
                _source.Handle,
                HotkeyId,
                ModControl | ModShift | ModNoRepeat,
                KeyM);

            if (!_registered)
            {
                LogService.Warn("Could not register Ctrl+Shift+M; another application may already use it.");
            }

            return _registered;
        }

        NativeMethods.UnregisterHotKey(_source.Handle, HotkeyId);
        _registered = false;
        return true;
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            _callback();
            handled = true;
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_registered)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, HotkeyId);
            _registered = false;
        }

        _source.RemoveHook(WndProc);
        _source.Dispose();
        _disposed = true;
    }
}
