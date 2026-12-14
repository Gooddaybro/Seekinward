using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Seekinward.App.Models;
using Seekinward.App.Platform;
using Seekinward.App.State;
using Seekinward.SharedProtocol;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Screen = System.Windows.Forms.Screen;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace Seekinward.App.Views;

/// <summary>
/// Borderless, transparent, non-activating topmost companion window hosting the pixel robot or capsule,
/// persistent notification bubble / live activity pill, and multi-monitor DPI-aware magnetic edge snapping.
/// </summary>
public partial class FloatingCompanionWindow : Window
{
    private const int MaxCachedBrushes = 64;
    private const double RootPaddingTotal = 28.0;

    private static readonly SolidColorBrush LiveTextForegroundBrush = CreateFrozenBrush(255, 255, 255, 240);
    private static readonly SolidColorBrush LivePillBackgroundBrush = CreateFrozenBrush(22, 27, 38, 208);
    private static readonly SolidColorBrush LivePillBorderBrush = CreateFrozenBrush(255, 255, 255, 46);
    private static readonly FontFamily UiFontFamily = new("Segoe UI");

    private readonly AgentStateStore _store;
    private readonly NotificationBubbleView _bubbleView;
    private readonly Border _liveActivityPill;
    private readonly Ellipse _liveActivityDot;
    private readonly TextBlock _liveActivityText;
    private readonly DispatcherTimer _snapTimer;
    private readonly Dictionary<Color, SolidColorBrush> _brushCache = new();

    private HwndSource? _hwndSource;
    private ContextMenu? _activeContextMenu;
    private Guid? _boundNotificationId;
    private bool _isMouseDown;
    private bool _isDragging;
    private Point _dragStartScreenDip;
    private double _windowStartLeft;
    private double _windowStartTop;
    private DateTime _lastClickTime = DateTime.MinValue;

    public bool AllowClose { get; set; }

    public event Action? HideRequested;

    public FloatingCompanionWindow(AgentStateStore store)
    {
        ArgumentNullException.ThrowIfNull(store);

        InitializeComponent();
        _store = store;

        _bubbleView = new NotificationBubbleView();
        _bubbleView.OpenRequested += n => _store.AcknowledgeAndActivate(n);
        _bubbleView.DismissRequested += n => _store.Dismiss(n);

        _liveActivityDot = new Ellipse
        {
            Width = 6,
            Height = 6,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _liveActivityText = new TextBlock
        {
            Foreground = LiveTextForegroundBrush,
            FontFamily = UiFontFamily,
            FontSize = 10.5,
            FontWeight = FontWeights.Medium,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };

        var liveGrid = new Grid();
        liveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        liveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_liveActivityDot, 0);
        Grid.SetColumn(_liveActivityText, 1);
        liveGrid.Children.Add(_liveActivityDot);
        liveGrid.Children.Add(_liveActivityText);

        _liveActivityPill = new Border
        {
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(9, 4, 9, 4),
            MaxWidth = 196,
            Background = LivePillBackgroundBrush,
            BorderBrush = LivePillBorderBrush,
            BorderThickness = new Thickness(0.9),
            Child = liveGrid
        };

        _snapTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        _snapTimer.Tick += (_, _) =>
        {
            _snapTimer.Stop();
            PerformMagneticSnap();
        };

        SourceInitialized += OnSourceInitialized;
    }

    public IntPtr WindowHandle => new WindowInteropHelper(this).Handle;

    private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b, byte a = 255)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private SolidColorBrush GetFrozenBrush(Color color)
    {
        if (_brushCache.TryGetValue(color, out var cached))
        {
            return cached;
        }

        if (_brushCache.Count >= MaxCachedBrushes)
        {
            _brushCache.Clear();
        }

        var brush = new SolidColorBrush(color);
        brush.Freeze();
        _brushCache[color] = brush;
        return brush;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = WindowHandle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOPMOST;
        _ = NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));
        _ = NativeMethods.SetWindowPos(
            hwnd,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            NativeMethods.SWP_NOMOVE
            | NativeMethods.SWP_NOSIZE
            | NativeMethods.SWP_NOZORDER
            | NativeMethods.SWP_NOACTIVATE
            | NativeMethods.SWP_FRAMECHANGED);

        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }

        if (HwndSource.FromHwnd(hwnd) is { } source)
        {
            source.AddHook(WndProc);
            _hwndSource = source;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
            HideRequested?.Invoke();
            return;
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _snapTimer.Stop();
        CloseActiveContextMenu();
        CancelDragInteraction();

        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }

        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }

        return IntPtr.Zero;
    }

    public void RefreshVisualsAndLayout()
    {
        var state = _store.EffectiveVisualState;
        var source = _store.PrimarySource;
        var (r, g, b) = source.AccentRgb();
        var accent = Color.FromRgb(r, g, b);

        var isPet = _store.DisplayMode == DisplayMode.Pet;
        RobotView.Visibility = isPet ? Visibility.Visible : Visibility.Collapsed;
        CapsuleStatus.Visibility = isPet ? Visibility.Collapsed : Visibility.Visible;

        var robotDipSize = _store.RobotSize.DipSize();
        RobotView.VisualState = state;
        RobotView.AccentColor = accent;
        RobotView.RobotSize = robotDipSize;
        RobotView.Width = robotDipSize;
        RobotView.Height = robotDipSize;
        RobotView.UnreadCount = _store.UnreadNotifications.Count;
        RobotView.IsHovered = _store.IsHovered;

        CapsuleStatus.UpdateView(state, source, _store.CapsuleStatusText, _store.UnreadNotifications.Count);

        var hotKeyHint = _store.HotKeyPreset == HotKeyPreset.Disabled ? string.Empty : $" ({_store.HotKeyPreset.ShortDisplay()})";
        var hideHint = _store.HotKeyPreset == HotKeyPreset.Disabled
            ? "左上角按钮隐藏"
            : $"左上角按钮或 {_store.HotKeyPreset.ShortDisplay()} 隐藏";
        QuickHideButton.ToolTip = $"隐藏小机器人 {BrandNames.RobotName}{hotKeyHint}";
        CompanionHost.ToolTip = isPet
            ? $"小机器人 {BrandNames.RobotName} · 拖拽停靠边缘 · 双击唤起窗口 · {hideHint}"
            : $"{BrandNames.ProjectName} · 拖拽停靠顶部或角落 · 点击唤起窗口";

        var hAlign = _store.AlignLeading ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        CompanionHost.HorizontalAlignment = hAlign;
        TopOverlayHost.HorizontalAlignment = hAlign;
        BottomOverlayHost.HorizontalAlignment = hAlign;
        LayoutStack.VerticalAlignment = _store.BubbleBelow ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        LayoutStack.HorizontalAlignment = hAlign;

        object? overlay = null;
        if (_store.ShouldShowBubbleStack && _store.UnreadNotifications.Count > 0)
        {
            var topNotification = _store.UnreadNotifications[0];
            if (_boundNotificationId != topNotification.Id)
            {
                _bubbleView.Bind(topNotification);
                _boundNotificationId = topNotification.Id;
            }
            overlay = _bubbleView;
        }
        else
        {
            _boundNotificationId = null;
            if (isPet && !string.IsNullOrWhiteSpace(_store.LiveActivitySubtitle))
            {
                _liveActivityDot.Fill = GetFrozenBrush(accent);
                _liveActivityText.Text = _store.LiveActivitySubtitle;
                overlay = _liveActivityPill;
            }
        }

        if (_store.BubbleBelow)
        {
            TopOverlayHost.Content = null;
            TopOverlayHost.Visibility = Visibility.Collapsed;
            BottomOverlayHost.Content = overlay;
            BottomOverlayHost.Visibility = overlay is not null ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            BottomOverlayHost.Content = null;
            BottomOverlayHost.Visibility = Visibility.Collapsed;
            TopOverlayHost.Content = overlay;
            TopOverlayHost.Visibility = overlay is not null ? Visibility.Visible : Visibility.Collapsed;
        }

        UpdateSizeKeepingAnchor();
    }

    public void RestoreOrDockDefault()
    {
        _snapTimer.Stop();
        UpdateSizeKeepingAnchor();
        var saved = _store.LoadSavedOrigin();
        if (saved is not null && IsRectVisibleOnAnyScreen(new Rect(saved.Value.X, saved.Value.Y, Width, Height)))
        {
            Left = saved.Value.X;
            Top = saved.Value.Y;
            UpdateAlignmentFromPosition();
            RefreshVisualsAndLayout();
        }
        else
        {
            DockTo(DockPreset.BottomRight);
        }
    }

    public void DockTo(DockPreset preset)
    {
        _snapTimer.Stop();
        var work = GetCurrentMonitorWorkAreaDip();
        const double margin = 18.0;
        UpdateSizeKeepingAnchor();

        var (x, y) = preset switch
        {
            DockPreset.BottomRight => (work.Right - Width - margin, work.Bottom - Height - margin),
            DockPreset.BottomLeft => (work.Left + margin, work.Bottom - Height - margin),
            DockPreset.TopRight => (work.Right - Width - margin, work.Top + margin),
            DockPreset.TopLeft => (work.Left + margin, work.Top + margin),
            DockPreset.TopCenter => (work.Left + (work.Width - Width) / 2.0, work.Top + 8.0),
            _ => (work.Right - Width - margin, work.Bottom - Height - margin)
        };

        Left = Math.Clamp(x, work.Left + 6.0, Math.Max(work.Left + 6.0, work.Right - Width - 6.0));
        Top = Math.Clamp(y, work.Top + 6.0, Math.Max(work.Top + 6.0, work.Bottom - Height - 6.0));
        UpdateAlignmentFromPosition();
        _store.SaveOrigin(Left, Top);
        RefreshVisualsAndLayout();
    }

    public void ApplyVisibility(bool userHidden, bool fullScreenHidden)
    {
        var shouldHide = userHidden || fullScreenHidden;
        if (shouldHide)
        {
            _snapTimer.Stop();
            CloseActiveContextMenu();
            CancelDragInteraction();
            _store.IsHovered = false;
            RobotView.IsHovered = false;
            QuickHideButton.Visibility = Visibility.Collapsed;
            if (IsVisible)
            {
                Hide();
            }
        }
        else
        {
            RefreshVisualsAndLayout();
            if (!IsVisible)
            {
                Show();
            }

            Topmost = true;
            var hwnd = WindowHandle;
            if (hwnd != IntPtr.Zero)
            {
                _ = NativeMethods.SetWindowPos(
                    hwnd,
                    NativeMethods.HWND_TOPMOST,
                    0,
                    0,
                    0,
                    0,
                    NativeMethods.SWP_NOMOVE
                    | NativeMethods.SWP_NOSIZE
                    | NativeMethods.SWP_NOACTIVATE);
            }
        }
    }

    private (double Width, double Height) ComputeDesiredSize()
    {
        const double padding = RootPaddingTotal;
        double compW;
        double compH;
        if (_store.DisplayMode == DisplayMode.Pet)
        {
            var robotDipSize = _store.RobotSize.DipSize();
            compW = robotDipSize + 12.0;
            compH = robotDipSize + 8.0;
        }
        else
        {
            compW = 236.0;
            compH = 40.0;
        }

        if (_store.ShouldShowBubbleStack)
        {
            const double bubbleW = 296.0;
            const double cardH = 100.0;
            return (Math.Max(compW, bubbleW) + padding, compH + 10.0 + cardH + padding);
        }

        if (_store.DisplayMode == DisplayMode.Pet && !string.IsNullOrWhiteSpace(_store.LiveActivitySubtitle))
        {
            return (Math.Max(compW, 196.0) + padding, compH + 34.0 + padding);
        }

        return (compW + padding, compH + padding);
    }

    private void UpdateSizeKeepingAnchor()
    {
        var (newW, newH) = ComputeDesiredSize();
        var oldW = double.IsNaN(Width) || Width <= 0 ? newW : Width;
        var oldH = double.IsNaN(Height) || Height <= 0 ? newH : Height;

        var alignRight = !_store.AlignLeading;
        var alignBottom = !_store.BubbleBelow;

        var hasPosition = !double.IsNaN(Left) && !double.IsNaN(Top);
        var newLeft = Left;
        var newTop = Top;

        if (hasPosition)
        {
            newLeft = alignRight ? (Left + oldW - newW) : Left;
            newTop = alignBottom ? (Top + oldH - newH) : Top;

            var work = GetCurrentMonitorWorkAreaDip();
            newLeft = Math.Clamp(newLeft, work.Left + 6.0, Math.Max(work.Left + 6.0, work.Right - newW - 6.0));
            newTop = Math.Clamp(newTop, work.Top + 6.0, Math.Max(work.Top + 6.0, work.Bottom - newH - 6.0));
        }

        if (double.IsNaN(Width) || Math.Abs(Width - newW) > 0.5)
        {
            Width = newW;
        }

        if (double.IsNaN(Height) || Math.Abs(Height - newH) > 0.5)
        {
            Height = newH;
        }

        if (hasPosition)
        {
            if (Math.Abs(Left - newLeft) > 0.5)
            {
                Left = newLeft;
            }

            if (Math.Abs(Top - newTop) > 0.5)
            {
                Top = newTop;
            }
        }
    }

    private void PerformMagneticSnap()
    {
        var work = GetCurrentMonitorWorkAreaDip();
        const double threshold = 28.0;
        const double edgeInset = 14.0;

        var x = double.IsNaN(Left) ? work.Left + edgeInset : Left;
        var y = double.IsNaN(Top) ? work.Top + edgeInset : Top;
        var centerX = x + Width / 2.0;
        var workMidX = work.Left + work.Width / 2.0;

        var nearTopBand = Math.Abs(y - work.Top) < 36.0;
        if (nearTopBand && Math.Abs(centerX - workMidX) < 90.0)
        {
            x = workMidX - Width / 2.0;
            y = work.Top + 8.0;
        }
        else
        {
            if (Math.Abs(x - work.Left) < threshold)
            {
                x = work.Left + edgeInset;
            }
            else if (Math.Abs((x + Width) - work.Right) < threshold)
            {
                x = work.Right - Width - edgeInset;
            }

            if (Math.Abs(y - work.Top) < threshold)
            {
                y = work.Top + edgeInset;
            }
            else if (Math.Abs((y + Height) - work.Bottom) < threshold)
            {
                y = work.Bottom - Height - edgeInset;
            }
        }

        x = Math.Clamp(x, work.Left + 6.0, Math.Max(work.Left + 6.0, work.Right - Width - 6.0));
        y = Math.Clamp(y, work.Top + 6.0, Math.Max(work.Top + 6.0, work.Bottom - Height - 6.0));

        Left = x;
        Top = y;
        UpdateAlignmentFromPosition();
        _store.SaveOrigin(Left, Top);
        RefreshVisualsAndLayout();
    }

    private void UpdateAlignmentFromPosition()
    {
        if (double.IsNaN(Left) || double.IsNaN(Top))
        {
            return;
        }

        var work = GetCurrentMonitorWorkAreaDip();
        var midX = Left + Width / 2.0;
        var midY = Top + Height / 2.0;
        _store.BubbleBelow = midY < (work.Top + work.Height / 2.0);
        _store.AlignLeading = midX < (work.Left + work.Width / 2.0);
    }

    private (double ScaleX, double ScaleY) GetDpiScale()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var scaleX = dpi.DpiScaleX > 0.0 ? dpi.DpiScaleX : 1.0;
        var scaleY = dpi.DpiScaleY > 0.0 ? dpi.DpiScaleY : 1.0;
        return (scaleX, scaleY);
    }

    private Rect GetCurrentMonitorWorkAreaDip()
    {
        var (scaleX, scaleY) = GetDpiScale();
        Screen? screen;
        if (double.IsNaN(Left) || double.IsNaN(Top))
        {
            screen = Screen.PrimaryScreen ?? Screen.AllScreens.FirstOrDefault();
        }
        else
        {
            var width = double.IsNaN(Width) || Width <= 0.0 ? 0.0 : Width;
            var height = double.IsNaN(Height) || Height <= 0.0 ? 0.0 : Height;
            var px = (int)Math.Round((Left + width / 2.0) * scaleX);
            var py = (int)Math.Round((Top + height / 2.0) * scaleY);
            screen = Screen.FromPoint(new System.Drawing.Point(px, py));
        }

        if (screen is null)
        {
            return SystemParameters.WorkArea;
        }

        var work = screen.WorkingArea;
        return new Rect(work.Left / scaleX, work.Top / scaleY, work.Width / scaleX, work.Height / scaleY);
    }

    private bool IsRectVisibleOnAnyScreen(Rect dipRect)
    {
        if (!double.IsFinite(dipRect.X)
            || !double.IsFinite(dipRect.Y)
            || !double.IsFinite(dipRect.Width)
            || !double.IsFinite(dipRect.Height))
        {
            return false;
        }

        var (scaleX, scaleY) = GetDpiScale();
        var pxRect = new System.Drawing.Rectangle(
            (int)Math.Round(dipRect.X * scaleX),
            (int)Math.Round(dipRect.Y * scaleY),
            Math.Max(1, (int)Math.Round(dipRect.Width * scaleX)),
            Math.Max(1, (int)Math.Round(dipRect.Height * scaleY)));

        return Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(pxRect));
    }

    private Point GetCursorDip()
    {
        var (scaleX, scaleY) = GetDpiScale();
        var pos = System.Windows.Forms.Cursor.Position;
        return new Point(pos.X / scaleX, pos.Y / scaleY);
    }

    private void CancelDragInteraction()
    {
        _isMouseDown = false;
        _isDragging = false;
        if (CompanionHost.IsMouseCaptured)
        {
            CompanionHost.ReleaseMouseCapture();
        }
    }

    private void CloseActiveContextMenu()
    {
        if (_activeContextMenu is not null)
        {
            _activeContextMenu.IsOpen = false;
            _activeContextMenu = null;
        }
    }

    private bool IsOriginatedFromQuickHideButton(DependencyObject? source)
    {
        var current = source;
        while (current is not null)
        {
            if (ReferenceEquals(current, QuickHideButton))
            {
                return true;
            }

            current = current is Visual or Visual3D
                ? VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
    }

    private void Window_OnMouseEnter(object sender, MouseEventArgs e)
    {
        _store.IsHovered = true;
        RobotView.IsHovered = true;
        QuickHideButton.Visibility = Visibility.Visible;
    }

    private void Window_OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (_isDragging)
        {
            return;
        }

        _store.IsHovered = false;
        RobotView.IsHovered = false;
        QuickHideButton.Visibility = Visibility.Collapsed;
    }

    private void Companion_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsOriginatedFromQuickHideButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (!CompanionHost.CaptureMouse())
        {
            return;
        }

        _snapTimer.Stop();
        _isMouseDown = true;
        _isDragging = false;
        _dragStartScreenDip = GetCursorDip();
        _windowStartLeft = double.IsNaN(Left) ? 0.0 : Left;
        _windowStartTop = double.IsNaN(Top) ? 0.0 : Top;
        e.Handled = true;
    }

    private void Companion_OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isMouseDown)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            var wasDragging = _isDragging;
            CancelDragInteraction();
            if (wasDragging && IsVisible)
            {
                _snapTimer.Stop();
                _snapTimer.Start();
            }

            if (!IsMouseOver)
            {
                _store.IsHovered = false;
                RobotView.IsHovered = false;
                QuickHideButton.Visibility = Visibility.Collapsed;
            }
            return;
        }

        var current = GetCursorDip();
        var dx = current.X - _dragStartScreenDip.X;
        var dy = current.Y - _dragStartScreenDip.Y;
        if (!_isDragging && (Math.Abs(dx) > 4.0 || Math.Abs(dy) > 4.0))
        {
            _isDragging = true;
            _lastClickTime = DateTime.MinValue;
        }

        if (_isDragging)
        {
            Left = _windowStartLeft + dx;
            Top = _windowStartTop + dy;
        }
    }

    private void Companion_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isMouseDown)
        {
            return;
        }

        var wasDragging = _isDragging;
        _isMouseDown = false;
        _isDragging = false;

        if (CompanionHost.IsMouseCaptured)
        {
            CompanionHost.ReleaseMouseCapture();
        }

        e.Handled = true;

        if (wasDragging)
        {
            _snapTimer.Stop();
            _snapTimer.Start();
            if (!IsMouseOver)
            {
                _store.IsHovered = false;
                RobotView.IsHovered = false;
                QuickHideButton.Visibility = Visibility.Collapsed;
            }
            return;
        }

        var now = DateTime.UtcNow;
        if (_store.DisplayMode == DisplayMode.Capsule)
        {
            _store.ActivatePrimaryOrAntigravity();
        }
        else if ((now - _lastClickTime).TotalMilliseconds <= 380.0)
        {
            _lastClickTime = DateTime.MinValue;
            _store.ActivatePrimaryOrAntigravity();
        }
        else
        {
            _lastClickTime = now;
        }
    }

    private void Companion_OnLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!_isMouseDown && !_isDragging)
        {
            return;
        }

        var wasDragging = _isDragging;
        _isMouseDown = false;
        _isDragging = false;

        if (wasDragging && IsVisible)
        {
            _snapTimer.Stop();
            _snapTimer.Start();
        }

        if (!IsMouseOver)
        {
            _store.IsHovered = false;
            RobotView.IsHovered = false;
            QuickHideButton.Visibility = Visibility.Collapsed;
        }
    }

    private void Companion_OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDragging)
        {
            return;
        }

        CloseActiveContextMenu();

        var menu = new ContextMenu();
        var hk = _store.HotKeyPreset == HotKeyPreset.Disabled ? string.Empty : $" ({_store.HotKeyPreset.ShortDisplay()})";

        var hideItem = new MenuItem { Header = $"隐藏小机器人 {BrandNames.RobotName}{hk}" };
        hideItem.Click += (_, _) => HideRequested?.Invoke();
        menu.Items.Add(hideItem);

        var switchMode = new MenuItem
        {
            Header = _store.DisplayMode == DisplayMode.Pet
                ? "切换为极简悬浮胶囊"
                : $"切换为像素小机器人 {BrandNames.RobotName}"
        };
        switchMode.Click += (_, _) => _store.DisplayMode = _store.DisplayMode == DisplayMode.Pet
            ? DisplayMode.Capsule
            : DisplayMode.Pet;
        menu.Items.Add(switchMode);

        if (_store.UnreadNotifications.Count > 0)
        {
            var clearItem = new MenuItem { Header = "关闭当前提醒" };
            clearItem.Click += (_, _) => _store.DismissAllUnread();
            menu.Items.Add(clearItem);
        }

        menu.Items.Add(new Separator());

        var dockRoot = new MenuItem { Header = "快速停靠位置" };
        foreach (var preset in Enum.GetValues<DockPreset>())
        {
            var p = preset;
            var item = new MenuItem { Header = p.Label() };
            item.Click += (_, _) => DockTo(p);
            dockRoot.Items.Add(item);
        }
        menu.Items.Add(dockRoot);

        var testRoot = new MenuItem { Header = "模拟测试事件" };
        (string Title, AgentSource Src, AgentVisualState St)[] tests =
        [
            ("模拟 Antigravity 完成", AgentSource.Antigravity, AgentVisualState.Done),
            ("模拟 Antigravity 思考中", AgentSource.Antigravity, AgentVisualState.Thinking),
            ("模拟 Claude 等待审批", AgentSource.Claude, AgentVisualState.Waiting),
            ("模拟 Codex 报错", AgentSource.Codex, AgentVisualState.Error)
        ];
        foreach (var t in tests)
        {
            var src = t.Src;
            var st = t.St;
            var item = new MenuItem { Header = t.Title };
            item.Click += (_, _) => _store.TriggerTestEvent(src, st);
            testRoot.Items.Add(item);
        }
        menu.Items.Add(testRoot);

        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activeContextMenu, menu))
            {
                _activeContextMenu = null;
            }
        };
        _activeContextMenu = menu;
        menu.PlacementTarget = CompanionHost;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void QuickHideButton_OnClick(object sender, RoutedEventArgs e)
    {
        HideRequested?.Invoke();
        e.Handled = true;
    }
}
