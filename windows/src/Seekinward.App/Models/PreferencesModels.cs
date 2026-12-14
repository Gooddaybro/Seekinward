using Seekinward.SharedProtocol;

namespace Seekinward.App.Models;

/// <summary>
/// Centralized product branding strings displayed across tray tooltips, menus, and UI headers.
/// </summary>
public static class BrandNames
{
    public const string ProjectName = "AI Agent 桌面伴侣与统一通知小管家";
    public const string RobotName = "Seekinward";
    public const string TrayTooltip = "AI Agent 桌面伴侣与统一通知小管家 · Seekinward";
}

public enum DisplayMode
{
    Pet,
    Capsule
}

public enum RobotSizePreset
{
    Small,
    Medium,
    Large
}

public enum SoundOption
{
    Glass,
    Pop,
    Tink,
    Hero,
    Ping,
    Submarine,
    Mute
}

public enum HotKeyPreset
{
    AltShiftP,
    CtrlAltS,
    CtrlAltP,
    Disabled
}

public enum DockPreset
{
    BottomRight,
    TopCenter,
    TopRight,
    BottomLeft,
    TopLeft
}

/// <summary>
/// Represents a selectable target application identifier and its display label for click-to-activate routing.
/// </summary>
public sealed record TargetAppOption(string AppId, string Label)
{
    public static IReadOnlyList<TargetAppOption> CommonOptions { get; } =
    [
        new TargetAppOption("antigravity", "Antigravity"),
        new TargetAppOption("codex", "Codex"),
        new TargetAppOption("claude", "Claude Desktop"),
        new TargetAppOption("code", "VS Code"),
        new TargetAppOption("windowsterminal", "Windows Terminal"),
        new TargetAppOption("powershell", "PowerShell")
    ];
}

/// <summary>
/// Persisted user preferences and last window origin.
/// </summary>
public sealed class PreferencesData
{
    public DisplayMode DisplayMode { get; set; } = DisplayMode.Pet;
    public RobotSizePreset RobotSize { get; set; } = RobotSizePreset.Medium;
    public SoundOption SoundOption { get; set; } = SoundOption.Glass;
    public bool HideInFullScreen { get; set; }
    public HotKeyPreset HotKeyPreset { get; set; } = HotKeyPreset.AltShiftP;
    public bool AutoShowOnAlertWhenHidden { get; set; }
    public Dictionary<string, string> TargetAppOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool HasSavedOrigin { get; set; }
    public double SavedOriginX { get; set; }
    public double SavedOriginY { get; set; }

    internal void Sanitize()
    {
        if (!Enum.IsDefined(DisplayMode))
        {
            DisplayMode = DisplayMode.Pet;
        }

        if (!Enum.IsDefined(RobotSize))
        {
            RobotSize = RobotSizePreset.Medium;
        }

        if (!Enum.IsDefined(SoundOption))
        {
            SoundOption = SoundOption.Glass;
        }

        if (!Enum.IsDefined(HotKeyPreset))
        {
            HotKeyPreset = HotKeyPreset.AltShiftP;
        }

        TargetAppOverrides = NormalizeTargetAppOverrides(TargetAppOverrides);

        if (!double.IsFinite(SavedOriginX) || !double.IsFinite(SavedOriginY))
        {
            HasSavedOrigin = false;
            SavedOriginX = 0;
            SavedOriginY = 0;
        }
    }

    internal static Dictionary<string, string> NormalizeTargetAppOverrides(IEnumerable<KeyValuePair<string, string>>? raw)
    {
        var normalized = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (raw is null)
        {
            return normalized;
        }

        foreach (var kvp in raw)
        {
            if (!string.IsNullOrWhiteSpace(kvp.Key) && !string.IsNullOrWhiteSpace(kvp.Value))
            {
                normalized[kvp.Key.Trim()] = kvp.Value.Trim();
            }
        }

        return normalized;
    }
}

/// <summary>
/// Display labels, layout dimensions, and accent colors for preference enums and agent sources.
/// </summary>
public static class PreferencesMetadata
{
    public static string Label(this DisplayMode mode) => mode switch
    {
        DisplayMode.Pet => $"像素小机器人 {BrandNames.RobotName}",
        DisplayMode.Capsule => "极简悬浮胶囊",
        _ => mode.ToString()
    };

    public static string Label(this RobotSizePreset size) => size switch
    {
        RobotSizePreset.Small => "小 (56px)",
        RobotSizePreset.Medium => "中 (72px)",
        RobotSizePreset.Large => "大 (88px)",
        _ => size.ToString()
    };

    public static double DipSize(this RobotSizePreset size) => size switch
    {
        RobotSizePreset.Small => 56,
        RobotSizePreset.Medium => 72,
        RobotSizePreset.Large => 88,
        _ => 72
    };

    public static string Label(this SoundOption option) =>
        option == SoundOption.Mute ? "静音" : option.ToString();

    public static string Label(this HotKeyPreset preset) => preset switch
    {
        HotKeyPreset.AltShiftP => "Alt+Shift+P（推荐）",
        HotKeyPreset.CtrlAltS => "Ctrl+Alt+S",
        HotKeyPreset.CtrlAltP => "Ctrl+Alt+P",
        HotKeyPreset.Disabled => "关闭全局快捷键",
        _ => preset.ToString()
    };

    public static string ShortDisplay(this HotKeyPreset preset) => preset switch
    {
        HotKeyPreset.AltShiftP => "Alt+Shift+P",
        HotKeyPreset.CtrlAltS => "Ctrl+Alt+S",
        HotKeyPreset.CtrlAltP => "Ctrl+Alt+P",
        HotKeyPreset.Disabled => "无",
        _ => preset.ToString()
    };

    public static string Label(this DockPreset preset) => preset switch
    {
        DockPreset.BottomRight => "停靠右下角",
        DockPreset.TopCenter => "贴近顶部居中",
        DockPreset.TopRight => "停靠右上角",
        DockPreset.BottomLeft => "停靠左下角",
        DockPreset.TopLeft => "停靠左上角",
        _ => preset.ToString()
    };

    public static (byte R, byte G, byte B) AccentRgb(this AgentSource source) => source switch
    {
        AgentSource.Antigravity => (61, 158, 255),
        AgentSource.Codex => (41, 204, 143),
        AgentSource.Claude => (242, 133, 71),
        _ => (168, 122, 255)
    };
}
