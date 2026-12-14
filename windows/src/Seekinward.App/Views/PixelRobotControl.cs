using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Seekinward.SharedProtocol;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace Seekinward.App.Views;

/// <summary>
/// Crisp 16x16 nearest-neighbor pixel-art Seekinward robot with adaptive animation cadence
/// and zero-CPU idle suspension when hidden or unloaded.
/// </summary>
public sealed class PixelRobotControl : FrameworkElement
{
    private const int GridSize = 16;
    private const double HoverScaleThresholdSize = 40.0;
    private const int MaxCachedDynamicBrushes = 64;

    public static readonly DependencyProperty VisualStateProperty = DependencyProperty.Register(
        nameof(VisualState),
        typeof(AgentVisualState),
        typeof(PixelRobotControl),
        new FrameworkPropertyMetadata(
            AgentVisualState.Idle,
            FrameworkPropertyMetadataOptions.AffectsRender,
            OnCadencePropertyChanged));

    public static readonly DependencyProperty AccentColorProperty = DependencyProperty.Register(
        nameof(AccentColor),
        typeof(Color),
        typeof(PixelRobotControl),
        new FrameworkPropertyMetadata(
            Color.FromRgb(61, 158, 255),
            FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RobotSizeProperty = DependencyProperty.Register(
        nameof(RobotSize),
        typeof(double),
        typeof(PixelRobotControl),
        new FrameworkPropertyMetadata(
            72.0,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender,
            OnHoverScalePropertyChanged));

    public static readonly DependencyProperty UnreadCountProperty = DependencyProperty.Register(
        nameof(UnreadCount),
        typeof(int),
        typeof(PixelRobotControl),
        new FrameworkPropertyMetadata(
            0,
            FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsHoveredProperty = DependencyProperty.Register(
        nameof(IsHovered),
        typeof(bool),
        typeof(PixelRobotControl),
        new FrameworkPropertyMetadata(
            false,
            FrameworkPropertyMetadataOptions.AffectsRender,
            OnHoverAndCadencePropertyChanged));

    // Static frozen palette brushes (1:1 port of macOS PixelRobotView.swift)
    private static readonly SolidColorBrush OutlineBrush = CreateFrozenBrush(28, 33, 46);
    private static readonly SolidColorBrush BodyLightBrush = CreateFrozenBrush(230, 240, 252);
    private static readonly SolidColorBrush BodyMidBrush = CreateFrozenBrush(194, 212, 237);
    private static readonly SolidColorBrush BodyShadeBrush = CreateFrozenBrush(143, 163, 199);
    private static readonly SolidColorBrush VisorBgBrush = CreateFrozenBrush(26, 36, 56);
    private static readonly SolidColorBrush VisorRimBrush = CreateFrozenBrush(56, 71, 102);

    private static readonly SolidColorBrush HitTestFillBrush = CreateFrozenBrush(0, 0, 0, 1);
    private static readonly SolidColorBrush GroundShadowBrush = CreateFrozenBrush(0, 0, 0, 56);
    private static readonly Brush WhiteBrush = Brushes.White;
    private static readonly SolidColorBrush White90Brush = CreateFrozenBrush(255, 255, 255, 230);
    private static readonly SolidColorBrush White75Brush = CreateFrozenBrush(255, 255, 255, 191);
    private static readonly SolidColorBrush ConfettiYellowBrush = CreateFrozenBrush(255, 214, 64);
    private static readonly SolidColorBrush ConfettiCyanBrush = CreateFrozenBrush(89, 217, 255);
    private static readonly SolidColorBrush ConfettiPinkBrush = CreateFrozenBrush(255, 115, 166);
    private static readonly SolidColorBrush ConfettiGreenBrush = CreateFrozenBrush(77, 242, 158);
    private static readonly SolidColorBrush ErrorSmokeBrush = CreateFrozenBrush(160, 160, 160, 166);
    private static readonly SolidColorBrush ErrorBadgeBrush = CreateFrozenBrush(235, 64, 52);

    private static readonly Color ErrorGlowColor = Color.FromRgb(255, 77, 77);
    private static readonly Color WaitingGlowColor = Color.FromRgb(255, 199, 51);
    private static readonly Color DoneGlowColor = Color.FromRgb(56, 235, 148);

    // Pre-allocated animation offset tables to avoid per-frame allocations in OnRender
    private static readonly double[] DoneBobOffsets = [0.0, -1.2, -1.8, -1.0, 0.0, -0.5];
    private static readonly int[] ThinkingEyeShifts = [0, 1, 1, 0, -1, -1];

    private static readonly Typeface BadgeTypeface = new(
        new System.Windows.Media.FontFamily("Segoe UI"),
        FontStyles.Normal,
        FontWeights.Bold,
        FontStretches.Normal);

    private readonly DispatcherTimer _timer;
    private readonly ScaleTransform _hoverScale;
    private readonly Dictionary<Color, SolidColorBrush> _brushCache = new();
    private readonly Dictionary<(string Text, double FontSize, double Dpi), FormattedText> _badgeTextCache = new();
    private int _tick;

    public PixelRobotControl()
    {
        SnapsToDevicePixels = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);

        _hoverScale = new ScaleTransform(1.0, 1.0);
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = _hoverScale;

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(750)
        };
        _timer.Tick += (_, _) =>
        {
            _tick = (_tick + 1) & 0x7FFF_FFFF;
            InvalidateVisual();
        };

        Loaded += (_, _) => SyncTimerState();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) => SyncTimerState();
    }

    public AgentVisualState VisualState
    {
        get => (AgentVisualState)GetValue(VisualStateProperty);
        set => SetValue(VisualStateProperty, value);
    }

    public Color AccentColor
    {
        get => (Color)GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    public double RobotSize
    {
        get => (double)GetValue(RobotSizeProperty);
        set => SetValue(RobotSizeProperty, value);
    }

    public int UnreadCount
    {
        get => (int)GetValue(UnreadCountProperty);
        set => SetValue(UnreadCountProperty, value);
    }

    public bool IsHovered
    {
        get => (bool)GetValue(IsHoveredProperty);
        set => SetValue(IsHoveredProperty, value);
    }

    private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b, byte a = 255)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Color WithAlpha(Color color, double opacity)
    {
        var alpha = (byte)Math.Clamp(Math.Round(opacity * 255.0), 0.0, 255.0);
        return Color.FromArgb(alpha, color.R, color.G, color.B);
    }

    private SolidColorBrush GetFrozenBrush(Color color)
    {
        if (_brushCache.TryGetValue(color, out var cached))
        {
            return cached;
        }

        if (_brushCache.Count >= MaxCachedDynamicBrushes)
        {
            _brushCache.Clear();
        }

        var brush = new SolidColorBrush(color);
        brush.Freeze();
        _brushCache[color] = brush;
        return brush;
    }

    private static void OnCadencePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PixelRobotControl ctrl)
        {
            ctrl.UpdateCadence();
        }
    }

    private static void OnHoverScalePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PixelRobotControl ctrl)
        {
            ctrl.UpdateHoverScale();
        }
    }

    private static void OnHoverAndCadencePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PixelRobotControl ctrl)
        {
            ctrl.UpdateCadence();
            ctrl.UpdateHoverScale();
        }
    }

    private void UpdateCadence()
    {
        var ms = (VisualState == AgentVisualState.Idle && !IsHovered) ? 750 : 160;
        var desired = TimeSpan.FromMilliseconds(ms);
        if (_timer.Interval != desired)
        {
            _timer.Interval = desired;
        }
    }

    private double GetSafeRobotSize() =>
        double.IsFinite(RobotSize) && RobotSize > 0.0 ? RobotSize : 72.0;

    private FormattedText GetCachedBadgeText(string badgeText, double fontSize, double dpi)
    {
        var key = (badgeText, fontSize, dpi);
        if (_badgeTextCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        if (_badgeTextCache.Count >= 16)
        {
            _badgeTextCache.Clear();
        }

        var formatted = new FormattedText(
            badgeText,
            CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight,
            BadgeTypeface,
            fontSize,
            WhiteBrush,
            dpi);
        _badgeTextCache[key] = formatted;
        return formatted;
    }

    private void UpdateHoverScale()
    {
        var scale = (IsHovered && GetSafeRobotSize() >= HoverScaleThresholdSize) ? 1.05 : 1.0;
        _hoverScale.ScaleX = scale;
        _hoverScale.ScaleY = scale;
    }

    private void SyncTimerState()
    {
        UpdateCadence();
        if (IsLoaded && IsVisible)
        {
            if (!_timer.IsEnabled)
            {
                _timer.Start();
            }
        }
        else if (_timer.IsEnabled)
        {
            _timer.Stop();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = GetSafeRobotSize();
        return new Size(size, size);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var safeSize = GetSafeRobotSize();
        var width = ActualWidth > 0.0 ? ActualWidth : safeSize;
        var height = ActualHeight > 0.0 ? ActualHeight : safeSize;

        // Visually imperceptible 1/255 alpha fill prevents WS_EX_LAYERED click-through
        // and eliminates hover flicker during bob/shake animations.
        dc.DrawRectangle(HitTestFillBrush, null, new Rect(0.0, 0.0, width, height));

        var cell = Math.Max(1.0, Math.Floor(Math.Min(width, height) / GridSize));
        var originX = Math.Floor((width - cell * GridSize) / 2.0);
        var originY = Math.Floor((height - cell * GridSize) / 2.0);

        var tick = _tick;
        var state = VisualState;

        var bobPixels = state switch
        {
            AgentVisualState.Idle => (tick % 6 is 0 or 1) ? -0.35 : 0.0,
            AgentVisualState.Thinking => Math.Sin(tick * 0.65) > 0.0 ? -0.5 : 0.0,
            AgentVisualState.Working => (tick % 2 == 0) ? -0.4 : 0.2,
            AgentVisualState.Waiting => Math.Sin(tick * 0.5) * 0.45,
            AgentVisualState.Done => DoneBobOffsets[tick % DoneBobOffsets.Length],
            _ => 0.0
        };

        var shakePixels = (state == AgentVisualState.Error && tick % 4 < 2)
            ? (tick % 2 == 0 ? -0.45 : 0.45)
            : 0.0;

        void Px(int x, int y, Brush brush, int w = 1, int h = 1)
        {
            var rect = new Rect(
                originX + (x + shakePixels) * cell,
                originY + (y + bobPixels) * cell,
                w * cell + 0.35,
                h * cell + 0.35);
            dc.DrawRectangle(brush, null, rect);
        }

        var glowColor = state switch
        {
            AgentVisualState.Error => ErrorGlowColor,
            AgentVisualState.Waiting => WaitingGlowColor,
            AgentVisualState.Done => DoneGlowColor,
            _ => AccentColor
        };
        var glowBrush = GetFrozenBrush(glowColor);

        // Ground shadow ellipse (does not bob)
        dc.DrawEllipse(
            GroundShadowBrush,
            null,
            new Point(originX + 8.0 * cell, originY + 15.3 * cell),
            4.5 * cell,
            0.5 * cell);

        // Antenna stem, pulsing bulb & halo
        var antennaPulse = state is AgentVisualState.Thinking or AgentVisualState.Working or AgentVisualState.Done or AgentVisualState.Waiting
            ? (tick % 4 < 2)
            : (tick % 10 == 0);
        Px(7, 2, OutlineBrush, 2, 1);
        Px(7, 1, antennaPulse ? glowBrush : GetFrozenBrush(WithAlpha(glowColor, 0.55)), 2, 1);
        if (antennaPulse)
        {
            var haloBrush = GetFrozenBrush(WithAlpha(glowColor, 0.28));
            Px(6, 1, haloBrush);
            Px(9, 1, haloBrush);
            Px(7, 0, haloBrush, 2, 1);
        }

        // Head outline (rows 3..10, cols 2..13)
        Px(3, 3, OutlineBrush, 10, 1);
        Px(2, 4, OutlineBrush, 1, 6);
        Px(13, 4, OutlineBrush, 1, 6);
        Px(3, 10, OutlineBrush, 10, 1);

        // Side ear pods
        var earGlowBrush = GetFrozenBrush(WithAlpha(glowColor, 0.85));
        Px(1, 6, OutlineBrush, 1, 2);
        Px(14, 6, OutlineBrush, 1, 2);
        Px(2, 6, earGlowBrush, 1, 2);
        Px(13, 6, earGlowBrush, 1, 2);

        // Head fill + shading
        Px(3, 4, BodyLightBrush, 10, 1);
        Px(3, 5, BodyMidBrush, 10, 4);
        Px(3, 9, BodyShadeBrush, 10, 1);

        // Face visor
        Px(4, 5, VisorRimBrush, 8, 4);
        Px(4, 5, VisorBgBrush, 8, 3);
        Px(5, 8, VisorBgBrush, 6, 1);

        // Eyes & expressions
        switch (state)
        {
            case AgentVisualState.Idle:
                if (tick % 11 == 0)
                {
                    Px(5, 6, glowBrush, 2, 1);
                    Px(9, 6, glowBrush, 2, 1);
                }
                else
                {
                    Px(5, 5, glowBrush, 2, 2);
                    Px(9, 5, glowBrush, 2, 2);
                    Px(5, 5, WhiteBrush);
                    Px(9, 5, WhiteBrush);
                }
                Px(7, 8, GetFrozenBrush(WithAlpha(glowColor, 0.65)), 2, 1);
                break;

            case AgentVisualState.Thinking:
            {
                var shift = ThinkingEyeShifts[tick % ThinkingEyeShifts.Length];
                Px(Math.Clamp(5 + shift, 4, 6), 6, glowBrush, 2, 1);
                Px(Math.Clamp(9 + shift, 8, 10), 6, glowBrush, 2, 1);
                Px(6 + (tick % 4), 8, WhiteBrush);
                break;
            }

            case AgentVisualState.Working:
                Px(5, 6, glowBrush, 2, 1);
                Px(9, 6, glowBrush, 2, 1);
                Px(4 + (tick % 7), 7, White90Brush, 2, 1);
                break;

            case AgentVisualState.Waiting:
                Px(5, 5, glowBrush, 2, 2);
                Px(9, 5, glowBrush, 2, 2);
                Px(7, 8, glowBrush, 2, 1);
                if (tick % 4 < 3)
                {
                    Px(13, 1, glowBrush, 2, 1);
                    Px(14, 2, glowBrush);
                    Px(13, 3, glowBrush);
                    Px(13, 4, glowBrush);
                }
                break;

            case AgentVisualState.Done:
            {
                Px(5, 6, glowBrush);
                Px(6, 5, glowBrush);
                Px(9, 5, glowBrush);
                Px(10, 6, glowBrush);
                Px(6, 8, glowBrush, 4, 1);
                var cOffset = tick % 3;
                Px(1, 2 + cOffset, ConfettiYellowBrush);
                Px(14, 1 + (2 - cOffset), ConfettiCyanBrush);
                Px(2, 11 - cOffset, ConfettiPinkBrush);
                Px(13, 10 + (cOffset % 2), ConfettiGreenBrush);
                break;
            }

            case AgentVisualState.Error:
                Px(5, 5, glowBrush);
                Px(6, 6, glowBrush);
                Px(6, 5, glowBrush);
                Px(5, 6, glowBrush);
                Px(9, 5, glowBrush);
                Px(10, 6, glowBrush);
                Px(10, 5, glowBrush);
                Px(9, 6, glowBrush);
                Px(6, 8, glowBrush, 4, 1);
                Px(11 + (tick % 2), Math.Max(0, 2 - (tick % 3)), ErrorSmokeBrush, 2, 1);
                break;
        }

        // Body torso (rows 11..13, cols 4..11)
        Px(4, 11, OutlineBrush, 8, 3);
        Px(5, 11, BodyMidBrush, 6, 2);
        Px(5, 13, BodyShadeBrush, 6, 1);

        // Glowing chest core
        Px(7, 11, glowBrush, 2, 2);
        Px(7, 11, White75Brush);

        // Arms
        if (state == AgentVisualState.Done)
        {
            Px(3, 10, OutlineBrush);
            Px(2, 9, BodyLightBrush);
            Px(12, 10, OutlineBrush);
            Px(13, 9, BodyLightBrush);
        }
        else if (state == AgentVisualState.Working)
        {
            var leftUp = (tick % 2 == 0);
            Px(3, leftUp ? 11 : 12, BodyLightBrush);
            Px(12, leftUp ? 12 : 11, BodyLightBrush);
        }
        else
        {
            Px(3, 12, BodyShadeBrush);
            Px(12, 12, BodyShadeBrush);
        }

        // Feet (row 14)
        Px(5, 14, OutlineBrush, 2, 1);
        Px(9, 14, OutlineBrush, 2, 1);

        // Top-right unread pill badge
        if (UnreadCount > 0 && safeSize >= HoverScaleThresholdSize)
        {
            var badgeText = UnreadCount > 9 ? "9+" : UnreadCount.ToString(CultureInfo.InvariantCulture);
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var formatted = GetCachedBadgeText(badgeText, Math.Max(10.0, safeSize * 0.16), dpi);
            var bw = Math.Max(18.0, formatted.Width + 10.0);
            var bh = Math.Max(16.0, formatted.Height + 2.0);
            var bx = width - bw + 2.0;
            const double by = -1.0;
            var badgeBrush = state == AgentVisualState.Error ? ErrorBadgeBrush : GetFrozenBrush(AccentColor);
            dc.DrawRoundedRectangle(badgeBrush, null, new Rect(bx, by, bw, bh), bh / 2.0, bh / 2.0);
            dc.DrawText(formatted, new Point(bx + (bw - formatted.Width) / 2.0, by + (bh - formatted.Height) / 2.0));
        }
    }
}
