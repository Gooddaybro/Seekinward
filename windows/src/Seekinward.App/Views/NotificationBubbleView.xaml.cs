using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Seekinward.App.Models;
using Seekinward.App.State;
using Seekinward.SharedProtocol;
using Color = System.Windows.Media.Color;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace Seekinward.App.Views;

/// <summary>
/// Persistent dark notification bubble card supporting click-to-activate and isolated close dismissal.
/// </summary>
public partial class NotificationBubbleView : UserControl
{
    private const int MaxCachedBrushes = 64;

    private static readonly Color ErrorAccentColor = Color.FromRgb(255, 87, 87);
    private static readonly Color WaitingAccentColor = Color.FromRgb(255, 184, 46);
    private static readonly Color NormalCardBgColor = Color.FromArgb(0xDE, 0x16, 0x1B, 0x26);
    private static readonly Color HoverCardBgColor = Color.FromArgb(0xEE, 0x10, 0x14, 0x1E);

    private readonly Dictionary<Color, SolidColorBrush> _brushCache = new();
    private AgentNotification? _current;
    private Color _currentAccent = Color.FromRgb(61, 158, 255);
    private bool _isHovered;
    private bool _isCardPressed;

    public event Action<AgentNotification>? OpenRequested;
    public event Action<AgentNotification>? DismissRequested;

    public NotificationBubbleView()
    {
        InitializeComponent();
        Unloaded += (_, _) => ResetInteractionState();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                ResetInteractionState();
            }
        };
        ApplyHoverVisuals();
    }

    public void Bind(AgentNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (_current is not null && _current.Id == notification.Id && _current == notification)
        {
            return;
        }

        _current = notification;
        _isCardPressed = false;
        var (r, g, b) = notification.Source.AccentRgb();
        var accent = notification.Status switch
        {
            AgentVisualState.Error => ErrorAccentColor,
            AgentVisualState.Waiting => WaitingAccentColor,
            _ => Color.FromRgb(r, g, b)
        };
        _currentAccent = accent;

        var accentBrush = GetFrozenBrush(accent);
        AccentStrip.Background = accentBrush;

        StatusGlyph.Text = notification.Status switch
        {
            AgentVisualState.Error => "▲",
            AgentVisualState.Waiting => "✋",
            _ => "✓"
        };
        StatusGlyph.Foreground = accentBrush;

        TagText.Text = notification.Source.ShortTag();
        TagText.Foreground = accentBrush;
        TagPill.Background = GetFrozenBrush(Color.FromArgb(44, accent.R, accent.G, accent.B));

        TitleText.Text = notification.Title;
        SummaryText.Text = notification.Summary;

        var metaParts = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(notification.WorkspaceName))
        {
            metaParts.Add($"📁 {notification.WorkspaceName}");
        }
        if (!string.IsNullOrWhiteSpace(notification.FormattedDuration))
        {
            metaParts.Add(notification.FormattedDuration);
        }
        MetaText.Text = string.Join(" · ", metaParts);
        ActionHint.Foreground = accentBrush;

        ApplyHoverVisuals();
    }

    private void ApplyHoverVisuals()
    {
        ShadowBorder.Background = GetFrozenBrush(_isHovered ? HoverCardBgColor : NormalCardBgColor);
        var borderAlpha = _isHovered ? (byte)215 : (byte)140;
        CardBorder.BorderBrush = GetFrozenBrush(Color.FromArgb(borderAlpha, _currentAccent.R, _currentAccent.G, _currentAccent.B));
    }

    private void ResetInteractionState()
    {
        _isCardPressed = false;
        if (_isHovered)
        {
            _isHovered = false;
            ApplyHoverVisuals();
        }
    }

    private void CardBorder_OnMouseEnter(object sender, MouseEventArgs e)
    {
        _isHovered = true;
        ApplyHoverVisuals();
    }

    private void CardBorder_OnMouseLeave(object sender, MouseEventArgs e)
    {
        ResetInteractionState();
    }

    private void CardBorder_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsOriginatedFromCloseButton(e.OriginalSource as DependencyObject))
        {
            _isCardPressed = true;
            e.Handled = true;
        }
    }

    private void CardBorder_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var wasPressed = _isCardPressed;
        _isCardPressed = false;

        if (!wasPressed || IsOriginatedFromCloseButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (_current is not null)
        {
            e.Handled = true;
            OpenRequested?.Invoke(_current);
        }
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_current is not null)
        {
            DismissRequested?.Invoke(_current);
        }
    }

    private bool IsOriginatedFromCloseButton(DependencyObject? source)
    {
        var current = source;
        while (current is not null)
        {
            if (ReferenceEquals(current, CloseButton))
            {
                return true;
            }

            current = current is Visual or Visual3D
                ? VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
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
