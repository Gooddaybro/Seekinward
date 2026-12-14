using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Seekinward.App.Models;
using Seekinward.SharedProtocol;
using Color = System.Windows.Media.Color;
using UserControl = System.Windows.Controls.UserControl;

namespace Seekinward.App.Views;

/// <summary>
/// Minimalist dark HUD pill capsule view displaying the mini pixel robot, source tag,
/// single-line status summary, and unread count badge or live status indicator dot.
/// </summary>
public partial class CapsuleView : UserControl
{
    private const int MaxCachedBrushes = 64;

    private static readonly Color ErrorBadgeColor = Color.FromRgb(235, 64, 52);
    private static readonly Color IdleDotColor = Color.FromArgb(128, 160, 170, 185);
    private static readonly Color WorkingDotColor = Color.FromRgb(45, 212, 235);
    private static readonly Color WaitingDotColor = Color.FromRgb(255, 184, 46);
    private static readonly Color DoneDotColor = Color.FromRgb(56, 224, 140);
    private static readonly Color ErrorDotColor = Color.FromRgb(245, 78, 78);
    private static readonly Color DefaultBorderColor = Color.FromArgb(52, 255, 255, 255);
    private static readonly Color ErrorBorderColor = Color.FromArgb(190, 245, 78, 78);

    private readonly Dictionary<Color, SolidColorBrush> _brushCache = new();

    public CapsuleView()
    {
        InitializeComponent();
        UpdateView(AgentVisualState.Idle, AgentSource.Antigravity, "待命中", 0);
    }

    public void UpdateView(AgentVisualState state, AgentSource source, string statusText, int unreadCount)
    {
        var (r, g, b) = source.AccentRgb();
        var accent = Color.FromRgb(r, g, b);

        MiniRobot.VisualState = state;
        MiniRobot.AccentColor = accent;

        TagText.Text = source.ShortTag();
        TagText.Foreground = GetFrozenBrush(accent);
        TagPill.Background = GetFrozenBrush(Color.FromArgb(44, r, g, b));
        StatusText.Text = statusText ?? string.Empty;

        if (unreadCount > 0)
        {
            UnreadBadge.Visibility = Visibility.Visible;
            StatusDot.Visibility = Visibility.Collapsed;
            UnreadBadgeText.Text = unreadCount > 9 ? "9+" : unreadCount.ToString(CultureInfo.InvariantCulture);
            UnreadBadge.Background = GetFrozenBrush(state == AgentVisualState.Error ? ErrorBadgeColor : accent);
        }
        else
        {
            UnreadBadge.Visibility = Visibility.Collapsed;
            StatusDot.Visibility = Visibility.Visible;
            var dotColor = state switch
            {
                AgentVisualState.Idle => IdleDotColor,
                AgentVisualState.Thinking => accent,
                AgentVisualState.Working => WorkingDotColor,
                AgentVisualState.Waiting => WaitingDotColor,
                AgentVisualState.Done => DoneDotColor,
                AgentVisualState.Error => ErrorDotColor,
                _ => accent
            };
            StatusDot.Fill = GetFrozenBrush(dotColor);
        }

        var borderColor = state == AgentVisualState.Error
            ? ErrorBorderColor
            : unreadCount > 0
                ? Color.FromArgb(190, r, g, b)
                : DefaultBorderColor;
        CapsuleBorder.BorderBrush = GetFrozenBrush(borderColor);
        CapsuleBorder.BorderThickness = new Thickness(unreadCount > 0 ? 1.2 : 0.9);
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
}
