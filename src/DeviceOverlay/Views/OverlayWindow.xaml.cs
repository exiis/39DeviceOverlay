using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DeviceOverlay.Interop;
using DeviceOverlay.Services;
using DeviceOverlay.ViewModels;

namespace DeviceOverlay.Views;

public partial class OverlayWindow : Window
{
    /// <summary>Gap between the visible bar and the screen edge on first run. The window's own 28px margin adds to it.</summary>
    private const double DefaultEdgeGap = 0;

    private static readonly TimeSpan LockHolePollInterval = TimeSpan.FromMilliseconds(50);

    private readonly OverlayViewModel _vm;
    private readonly Point? _savedPosition;
    private readonly double? _rightEdge;
    private readonly double? _top;
    private readonly DispatcherTimer _lockHoleTimer = new() { Interval = LockHolePollInterval };
    private bool _positioned;
    private bool? _isClickThrough;

    /// <param name="rightEdge">If set (with <paramref name="top"/>), place the window so its right edge lands here; used when rebuilding for a theme change.</param>
    public OverlayWindow(OverlayViewModel vm, double? left, double? top, double? rightEdge = null)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        _savedPosition = left is { } l && top is { } t ? new Point(l, t) : null;
        _rightEdge = rightEdge;
        _top = top;

        _vm.PropertyChanged += OnViewModelPropertyChanged;
        SizeChanged += OnSizeChanged;
        Loaded += (_, _) => PlaceInitially();
    }

    /// <summary>Raised after the user drags the overlay somewhere new.</summary>
    public event Action? PositionChanged;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.MakeOverlay(this);
        _lockHoleTimer.Tick += (_, _) => UpdateLockHole();
        ApplyLock();
    }

    protected override void OnClosed(EventArgs e)
    {
        _lockHoleTimer.Stop();
        _vm.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosed(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OverlayViewModel.IsLocked))
        {
            ApplyLock();
        }
    }

    /// <summary>
    /// Win32 click-through is all-or-nothing per window. While locked we poll the cursor and lift
    /// click-through only while it is over the lock button, so that one button can still unlock.
    /// Everything else, the audio chip included, ignores the mouse while locked.
    /// </summary>
    private void ApplyLock()
    {
        if (_vm.IsLocked)
        {
            SetClickThrough(true);
            _lockHoleTimer.Start();
        }
        else
        {
            _lockHoleTimer.Stop();
            SetClickThrough(false);
        }
    }

    private void UpdateLockHole()
    {
        if (!IsVisible || !NativeMethods.GetCursorPos(out var cursor))
        {
            return;
        }

        var point = new Point(cursor.X, cursor.Y);
        SetClickThrough(!IsUnder(LockButton, point));
    }

    /// <summary>PointToScreen returns physical pixels, the same space as GetCursorPos.</summary>
    private static bool IsUnder(FrameworkElement element, Point screenPoint)
    {
        if (!element.IsVisible)
        {
            return false;
        }

        var topLeft = element.PointToScreen(new Point(0, 0));
        var bottomRight = element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight));
        return screenPoint.X >= topLeft.X && screenPoint.X < bottomRight.X
            && screenPoint.Y >= topLeft.Y && screenPoint.Y < bottomRight.Y;
    }

    private void SetClickThrough(bool enabled)
    {
        if (_isClickThrough == enabled)
        {
            return;
        }

        WindowStyles.SetClickThrough(this, enabled);
        _isClickThrough = enabled;
    }

    private void OnDragHandleMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        var before = new Point(Left, Top);
        DragMove();
        ClampToWorkArea();
        if (before != new Point(Left, Top))
        {
            PositionChanged?.Invoke();
        }
    }

    /// <summary>Clip the panel's content (the character image) to the panel's rounded corners.</summary>
    private void OnPanelContentSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var radius = ((CornerRadius)FindResource("Radius.Panel")).TopLeft - 1.5;
        PanelContent.Clip = new RectangleGeometry(new Rect(e.NewSize), radius, radius);
    }

    private void PlaceInitially()
    {
        var area = SystemParameters.WorkArea;
        if (_rightEdge is { } right && _top is { } top)
        {
            Left = right - ActualWidth;
            Top = top;
        }
        else if (_savedPosition is { } saved)
        {
            Left = saved.X;
            Top = saved.Y;
        }
        else
        {
            Left = area.Right - ActualWidth - DefaultEdgeGap;
            Top = area.Top + DefaultEdgeGap;
        }

        _positioned = true;
        ClampToWorkArea();
    }

    /// <summary>Content grows/shrinks (panel toggled, device added): keep the right edge where it was.</summary>
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_positioned || !e.WidthChanged)
        {
            return;
        }

        Left += e.PreviousSize.Width - e.NewSize.Width;
        ClampToWorkArea();
    }

    /// <summary>Keeps the visible part (inside the 28px glow margin) on the virtual screen.</summary>
    private void ClampToWorkArea()
    {
        var glowMargin = 28 * _vm.OverlayScale;
        var minLeft = SystemParameters.VirtualScreenLeft - glowMargin;
        var minTop = SystemParameters.VirtualScreenTop - glowMargin;
        var maxLeft = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - ActualWidth + glowMargin;
        var maxTop = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - ActualHeight + glowMargin;

        Left = Math.Clamp(Left, minLeft, Math.Max(minLeft, maxLeft));
        Top = Math.Clamp(Top, minTop, Math.Max(minTop, maxTop));
    }
}
