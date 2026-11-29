using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using DeviceOverlay.Interop;

namespace DeviceOverlay.Services;

/// <summary>One global hotkey (Ctrl+Shift+B) bound to a window's message loop.</summary>
internal sealed class HotkeyService : IDisposable
{
    public const string DisplayText = "Ctrl+Shift+B";
    private const int HotkeyId = 0xB0B;
    private const uint VirtualKeyB = 0x42;

    private readonly HwndSource _source;
    private readonly nint _hwnd;
    private readonly Action _onPressed;
    private bool _registered;

    public HotkeyService(Window window, Action onPressed)
    {
        _onPressed = onPressed;
        _hwnd = new WindowInteropHelper(window).Handle;
        _source = HwndSource.FromHwnd(_hwnd) ?? throw new InvalidOperationException("Window has no HwndSource yet.");
        _source.AddHook(WndProc);
    }

    /// <summary>Returns null on success, otherwise why it failed (usually another app owns the shortcut).</summary>
    public string? Register()
    {
        _registered = NativeMethods.RegisterHotKey(
            _hwnd,
            HotkeyId,
            NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
            VirtualKeyB);
        return _registered ? null : $"{DisplayText} 단축키를 등록하지 못했어요 (Win32 오류 {Marshal.GetLastPInvokeError()}). 다른 프로그램이 사용 중일 수 있어요.";
    }

    public void Dispose()
    {
        // The window may already be destroyed at app exit; the cached HWND keeps this safe either way.
        if (_registered)
        {
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
            _registered = false;
        }

        if (!_source.IsDisposed)
        {
            _source.RemoveHook(WndProc);
        }
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam == HotkeyId)
        {
            _onPressed();
            handled = true;
        }

        return 0;
    }
}
