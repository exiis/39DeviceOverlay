using System.Windows;
using System.Windows.Interop;
using DeviceOverlay.Interop;

namespace DeviceOverlay.Services;

/// <summary>Win32 extended styles WPF doesn't expose.</summary>
internal static class WindowStyles
{
    /// <summary>Hide from Alt+Tab and never take focus away from a game when clicked.</summary>
    public static void MakeOverlay(Window window) =>
        Update(window, style => style | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);

    /// <summary>Click-through: mouse input goes to whatever is under the overlay.</summary>
    public static void SetClickThrough(Window window, bool enabled) =>
        Update(window, style => enabled
            ? style | NativeMethods.WS_EX_TRANSPARENT
            : style & ~NativeMethods.WS_EX_TRANSPARENT);

    private static void Update(Window window, Func<nint, nint> change)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0)
        {
            throw new InvalidOperationException("Window handle is not created yet; call after SourceInitialized.");
        }

        var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, change(style));
    }
}
