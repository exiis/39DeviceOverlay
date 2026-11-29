using System.Windows;
using DeviceOverlay.ViewModels;
using Forms = System.Windows.Forms;

namespace DeviceOverlay.Services;

/// <summary>Notification-area icon: show/hide, panel, bar opacity, lock, autostart, exit.</summary>
internal sealed class TrayIconService : IDisposable
{
    private static readonly int[] OpacityPresets = [100, 90, 80, 70, 60, 50, 40, 30, 20];
    private static readonly int[] ScalePresets = [70, 80, 90, 100, 110, 120, 130, 150];

    private readonly Forms.NotifyIcon _icon;
    private readonly OverlayViewModel _vm;
    private readonly Func<bool> _isOverlayVisible;
    private readonly Action _toggleOverlay;
    private readonly Forms.ToolStripMenuItem _showItem;
    private readonly Forms.ToolStripMenuItem _panelItem;
    private readonly Forms.ToolStripMenuItem _opacityItem;
    private readonly Forms.ToolStripMenuItem _scaleItem;
    private readonly Forms.ToolStripMenuItem _lockItem;
    private readonly Forms.ToolStripMenuItem _animationItem;
    private readonly Forms.ToolStripMenuItem _mikuItem;
    private readonly Forms.ToolStripMenuItem _tetoItem;
    private readonly Forms.ToolStripMenuItem _autoStartItem;

    public TrayIconService(OverlayViewModel vm, Func<bool> isOverlayVisible, Action toggleOverlay, Action exit)
    {
        _vm = vm;
        _isOverlayVisible = isOverlayVisible;
        _toggleOverlay = toggleOverlay;

        _showItem = new Forms.ToolStripMenuItem(string.Empty, null, (_, _) => _toggleOverlay()) { ShortcutKeyDisplayString = HotkeyService.DisplayText };
        _panelItem = new Forms.ToolStripMenuItem(string.Empty, null, (_, _) => _vm.IsPanelExpanded = !_vm.IsPanelExpanded);
        _opacityItem = BuildPresetMenu("슬림바 투명도", OpacityPresets, value => _vm.BarOpacity = value);
        _scaleItem = BuildPresetMenu("오버레이 크기", ScalePresets, value => _vm.OverlayScale = value);

        _lockItem = new Forms.ToolStripMenuItem("위치 잠금 (클릭 통과)", null, (_, _) => _vm.IsLocked = !_vm.IsLocked);
        _animationItem = new Forms.ToolStripMenuItem("애니메이션", null, (_, _) => _vm.IsAnimationEnabled = !_vm.IsAnimationEnabled);
        _mikuItem = new Forms.ToolStripMenuItem("미쿠", null, (_, _) => _vm.Theme = Core.Settings.AppTheme.Miku);
        _tetoItem = new Forms.ToolStripMenuItem("테토", null, (_, _) => _vm.Theme = Core.Settings.AppTheme.Teto);
        var themeItem = new Forms.ToolStripMenuItem("테마");
        themeItem.DropDownItems.AddRange([_mikuItem, _tetoItem]);
        _autoStartItem = new Forms.ToolStripMenuItem("Windows 시작 시 실행", null, (_, _) => _vm.IsAutoStart = !_vm.IsAutoStart);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.AddRange(
        [
            _showItem,
            _panelItem,
            new Forms.ToolStripSeparator(),
            themeItem,
            _opacityItem,
            _scaleItem,
            _animationItem,
            _lockItem,
            _autoStartItem,
            new Forms.ToolStripSeparator(),
            new Forms.ToolStripMenuItem("종료", null, (_, _) => exit()),
        ]);
        menu.Opening += (_, _) => RefreshMenu();

        _icon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "Device Overlay",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                _toggleOverlay();
            }
        };
    }

    public void ShowNotice(string title, string text) =>
        _icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.Warning);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Icon?.Dispose();
        _icon.Dispose();
    }

    private static System.Drawing.Icon LoadIcon()
    {
        var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))
            ?? throw new InvalidOperationException("Embedded app.ico is missing.");
        using var stream = info.Stream;
        return new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
    }

    private static Forms.ToolStripMenuItem BuildPresetMenu(string title, int[] percents, Action<double> apply)
    {
        var menu = new Forms.ToolStripMenuItem(title);
        foreach (var percent in percents)
        {
            var value = percent / 100.0;
            menu.DropDownItems.Add(new Forms.ToolStripMenuItem($"{percent}%", null, (_, _) => apply(value)) { Tag = value });
        }

        return menu;
    }

    private static void RefreshPresetMenu(Forms.ToolStripMenuItem menu, string title, double current)
    {
        foreach (Forms.ToolStripMenuItem item in menu.DropDownItems)
        {
            item.Checked = item.Tag is double value && Math.Abs(value - current) < 0.005;
        }

        menu.Text = $"{title} ({Math.Round(current * 100)}%)";
    }

    private void RefreshMenu()
    {
        _showItem.Text = _isOverlayVisible() ? "오버레이 숨기기" : "오버레이 보이기";
        _panelItem.Text = _vm.IsPanelExpanded ? "상세 패널 닫기" : "상세 패널 열기";
        _lockItem.Checked = _vm.IsLocked;
        _animationItem.Checked = _vm.IsAnimationEnabled;
        _mikuItem.Checked = _vm.IsMikuTheme;
        _tetoItem.Checked = _vm.IsTetoTheme;
        _autoStartItem.Checked = _vm.IsAutoStart;
        RefreshPresetMenu(_opacityItem, "슬림바 투명도", _vm.BarOpacity);
        RefreshPresetMenu(_scaleItem, "오버레이 크기", _vm.OverlayScale);
    }
}
