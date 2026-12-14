using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using Seekinward.App.Models;
using Seekinward.App.Platform;
using Seekinward.App.State;
using Seekinward.SharedProtocol;

namespace Seekinward.App.Views;

/// <summary>
/// Manages the Windows system tray NotifyIcon with a dynamically rendered 16x16 pixel Seekinward icon
/// and full macOS-parity context menu for mode, size, docking, sound, target routing, hotkey, and history.
/// </summary>
public sealed class TrayIconController : IDisposable
{
    private const int MaxNotifyIconTextLength = 63;
    private const int MaxHistorySummaryLength = 64;

    private readonly AgentStateStore _store;
    private readonly Action _onToggleVisibility;
    private readonly Action<DockPreset> _onDockPreset;
    private readonly Action<SoundOption> _onPreviewSound;
    private readonly Action _onQuit;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;

    private Icon? _currentIcon;
    private bool _menuRebuildPending;
    private bool _disposed;

    public TrayIconController(
        AgentStateStore store,
        Action onToggleVisibility,
        Action<DockPreset> onDockPreset,
        Action<SoundOption> onPreviewSound,
        Action onQuit)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(onToggleVisibility);
        ArgumentNullException.ThrowIfNull(onDockPreset);
        ArgumentNullException.ThrowIfNull(onPreviewSound);
        ArgumentNullException.ThrowIfNull(onQuit);

        _store = store;
        _onToggleVisibility = onToggleVisibility;
        _onDockPreset = onDockPreset;
        _onPreviewSound = onPreviewSound;
        _onQuit = onQuit;

        _menu = new ContextMenuStrip();
        _menu.Opening += (_, _) =>
        {
            if (_disposed || !_menuRebuildPending)
            {
                return;
            }

            _menuRebuildPending = false;
            PopulateMenuItems();
        };

        var tooltip = BrandNames.TrayTooltip.Length > MaxNotifyIconTextLength
            ? BrandNames.TrayTooltip[..MaxNotifyIconTextLength]
            : BrandNames.TrayTooltip;

        _notifyIcon = new NotifyIcon
        {
            Text = tooltip,
            ContextMenuStrip = _menu,
            Visible = false
        };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (!_disposed && e.Button == MouseButtons.Left)
            {
                _onToggleVisibility();
            }
        };

        RebuildMenu();
        _notifyIcon.Visible = true;
    }

    public void RebuildMenu()
    {
        if (_disposed)
        {
            return;
        }

        UpdateTrayIcon();

        if (_menu.Visible)
        {
            _menuRebuildPending = true;
            return;
        }

        _menuRebuildPending = false;
        PopulateMenuItems();
    }

    private void PopulateMenuItems()
    {
        ClearAndDisposeMenuItems();

        var header = new ToolStripMenuItem(EscapeMenuText(BrandNames.ProjectName)) { Enabled = false };
        _menu.Items.Add(header);

        var hkSuffix = _store.HotKeyPreset == HotKeyPreset.Disabled
            ? string.Empty
            : $" ({_store.HotKeyPreset.ShortDisplay()})";
        var toggleLabel = _store.IsPanelHidden
            ? $"显示小机器人 {BrandNames.RobotName}{hkSuffix}"
            : $"隐藏小机器人 {BrandNames.RobotName}{hkSuffix}";
        _menu.Items.Add(new ToolStripMenuItem(EscapeMenuText(toggleLabel), null, (_, _) => _onToggleVisibility()));

        var hiddenHint = _store.IsPanelHidden ? "（已隐藏）" : string.Empty;
        _menu.Items.Add(new ToolStripMenuItem(EscapeMenuText($"状态：{_store.CapsuleStatusText}{hiddenHint}")) { Enabled = false });

        if (_store.UnreadNotifications.Count > 0)
        {
            _menu.Items.Add(new ToolStripMenuItem("清除当前提醒气泡", null, (_, _) => _store.DismissAllUnread()));
        }

        _menu.Items.Add(new ToolStripSeparator());

        _menu.Items.Add(new ToolStripMenuItem("显示形态") { Enabled = false });
        foreach (var mode in Enum.GetValues<DisplayMode>())
        {
            var m = mode;
            var item = new ToolStripMenuItem(EscapeMenuText(m.Label()), null, (_, _) => _store.DisplayMode = m)
            {
                Checked = _store.DisplayMode == m
            };
            _menu.Items.Add(item);
        }

        var sizeRoot = new ToolStripMenuItem("小机器人尺寸");
        foreach (var size in Enum.GetValues<RobotSizePreset>())
        {
            var s = size;
            sizeRoot.DropDownItems.Add(new ToolStripMenuItem(EscapeMenuText(s.Label()), null, (_, _) => _store.RobotSize = s)
            {
                Checked = _store.RobotSize == s
            });
        }
        _menu.Items.Add(sizeRoot);

        var dockRoot = new ToolStripMenuItem("快速停靠位置");
        foreach (var preset in Enum.GetValues<DockPreset>())
        {
            var p = preset;
            dockRoot.DropDownItems.Add(new ToolStripMenuItem(EscapeMenuText(p.Label()), null, (_, _) => _onDockPreset(p)));
        }
        _menu.Items.Add(dockRoot);

        var soundRoot = new ToolStripMenuItem(EscapeMenuText($"提示音效 ({_store.SoundOption.Label()})"));
        foreach (var opt in Enum.GetValues<SoundOption>())
        {
            var o = opt;
            soundRoot.DropDownItems.Add(new ToolStripMenuItem(EscapeMenuText(o.Label()), null, (_, _) =>
            {
                _store.SoundOption = o;
                _onPreviewSound(o);
            })
            {
                Checked = _store.SoundOption == o
            });
        }
        _menu.Items.Add(soundRoot);

        var targetRoot = new ToolStripMenuItem("点击气泡唤起应用");
        foreach (var source in new[] { AgentSource.Antigravity, AgentSource.Claude, AgentSource.Codex })
        {
            var src = source;
            var srcMenu = new ToolStripMenuItem(EscapeMenuText(src.DisplayName()));
            var currentTarget = _store.ResolveTargetAppId(src, null);
            foreach (var app in TargetAppOption.CommonOptions)
            {
                var a = app;
                srcMenu.DropDownItems.Add(new ToolStripMenuItem(EscapeMenuText(a.Label), null, (_, _) => _store.SetTargetApp(src, a.AppId))
                {
                    Checked = string.Equals(currentTarget, a.AppId, StringComparison.OrdinalIgnoreCase)
                });
            }
            targetRoot.DropDownItems.Add(srcMenu);
        }
        _menu.Items.Add(targetRoot);

        var conflictTag = _store.HotKeyRegistrationFailed ? " [已被占用]" : string.Empty;
        var hotKeyRoot = new ToolStripMenuItem(EscapeMenuText($"隐藏/呼出快捷键 ({_store.HotKeyPreset.ShortDisplay()}){conflictTag}"));
        foreach (var hk in Enum.GetValues<HotKeyPreset>())
        {
            var preset = hk;
            hotKeyRoot.DropDownItems.Add(new ToolStripMenuItem(EscapeMenuText(preset.Label()), null, (_, _) => _store.HotKeyPreset = preset)
            {
                Checked = _store.HotKeyPreset == preset
            });
        }
        _menu.Items.Add(hotKeyRoot);

        _menu.Items.Add(new ToolStripMenuItem("隐藏时有新提醒自动现身", null, (_, _) => _store.AutoShowOnAlertWhenHidden = !_store.AutoShowOnAlertWhenHidden)
        {
            Checked = _store.AutoShowOnAlertWhenHidden
        });

        _menu.Items.Add(new ToolStripMenuItem("全屏应用时自动隐藏", null, (_, _) => _store.HideInFullScreen = !_store.HideInFullScreen)
        {
            Checked = _store.HideInFullScreen
        });

        _menu.Items.Add(new ToolStripSeparator());

        var historyRoot = new ToolStripMenuItem("最近通知记录");
        if (_store.RecentHistory.Count == 0)
        {
            historyRoot.DropDownItems.Add(new ToolStripMenuItem("暂无历史记录") { Enabled = false });
        }
        else
        {
            foreach (var entry in _store.RecentHistory.Take(10))
            {
                var e = entry;
                var localTime = e.CreatedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                var summary = FormatHistorySummary(e.Summary);
                var label = EscapeMenuText($"[{e.Source.ShortTag()}] {localTime} · {summary}");
                historyRoot.DropDownItems.Add(new ToolStripMenuItem(label, null, (_, _) => _store.AcknowledgeAndActivate(e)));
            }
        }
        _menu.Items.Add(historyRoot);

        var testRoot = new ToolStripMenuItem("模拟测试通知");
        (string Title, AgentSource Src, AgentVisualState St)[] testSpecs =
        [
            ("Antigravity · 任务完成", AgentSource.Antigravity, AgentVisualState.Done),
            ("Antigravity · 思考中", AgentSource.Antigravity, AgentVisualState.Thinking),
            ("Antigravity · 执行工具", AgentSource.Antigravity, AgentVisualState.Working),
            ("Claude Code · 等待审批", AgentSource.Claude, AgentVisualState.Waiting),
            ("Codex · 任务出错", AgentSource.Codex, AgentVisualState.Error)
        ];
        foreach (var spec in testSpecs)
        {
            var src = spec.Src;
            var st = spec.St;
            testRoot.DropDownItems.Add(new ToolStripMenuItem(EscapeMenuText(spec.Title), null, (_, _) => _store.TriggerTestEvent(src, st)));
        }
        _menu.Items.Add(testRoot);

        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("退出小管家", null, (_, _) => _onQuit()));
    }

    private void ClearAndDisposeMenuItems()
    {
        var oldItems = new ToolStripItem[_menu.Items.Count];
        _menu.Items.CopyTo(oldItems, 0);
        _menu.Items.Clear();

        foreach (var item in oldItems)
        {
            DisposeItemTree(item);
        }
    }

    private static void DisposeItemTree(ToolStripItem item)
    {
        if (item is ToolStripDropDownItem dropDown && dropDown.HasDropDownItems)
        {
            var children = new ToolStripItem[dropDown.DropDownItems.Count];
            dropDown.DropDownItems.CopyTo(children, 0);
            dropDown.DropDownItems.Clear();
            foreach (var child in children)
            {
                DisposeItemTree(child);
            }
        }

        item.Dispose();
    }

    private static string EscapeMenuText(string? text) =>
        string.IsNullOrEmpty(text) ? string.Empty : text.Replace("&", "&&", StringComparison.Ordinal);

    private static string FormatHistorySummary(string? text)
    {
        var singleLine = SanitizeSingleLine(text);
        return singleLine.Length > MaxHistorySummaryLength
            ? string.Concat(singleLine.AsSpan(0, MaxHistorySummaryLength - 1), "…")
            : singleLine;
    }

    private static string SanitizeSingleLine(string? text) =>
        string.IsNullOrEmpty(text)
            ? string.Empty
            : text.Replace("\r\n", " ", StringComparison.Ordinal)
                  .Replace('\r', ' ')
                  .Replace('\n', ' ')
                  .Trim();

    private void UpdateTrayIcon()
    {
        var state = _store.EffectiveVisualState;
        var (r, g, b) = _store.PrimarySource.AccentRgb();
        var glow = state switch
        {
            AgentVisualState.Error => Color.FromArgb(255, 77, 77),
            AgentVisualState.Waiting => Color.FromArgb(255, 199, 51),
            AgentVisualState.Done => Color.FromArgb(56, 235, 148),
            _ => Color.FromArgb(r, g, b)
        };

        using var bmp = new Bitmap(16, 16);
        using (var gfx = Graphics.FromImage(bmp))
        {
            gfx.InterpolationMode = InterpolationMode.NearestNeighbor;
            gfx.SmoothingMode = SmoothingMode.None;
            gfx.Clear(Color.Transparent);

            using var outline = new SolidBrush(Color.FromArgb(28, 33, 46));
            using var body = new SolidBrush(_store.IsPanelHidden
                ? Color.FromArgb(140, 150, 168)
                : Color.FromArgb(215, 228, 245));
            using var visor = new SolidBrush(Color.FromArgb(26, 36, 56));
            using var glowBrush = new SolidBrush(glow);

            gfx.FillRectangle(glowBrush, 7, 1, 2, 2);
            gfx.FillRectangle(outline, 2, 3, 12, 9);
            gfx.FillRectangle(body, 3, 4, 10, 7);
            gfx.FillRectangle(visor, 4, 5, 8, 4);
            gfx.FillRectangle(glowBrush, 5, 6, 2, 2);
            gfx.FillRectangle(glowBrush, 9, 6, 2, 2);
            gfx.FillRectangle(outline, 4, 12, 8, 3);
            gfx.FillRectangle(glowBrush, 7, 12, 2, 2);

            if (_store.UnreadNotifications.Count > 0)
            {
                gfx.SmoothingMode = SmoothingMode.AntiAlias;
                using var badgeBrush = new SolidBrush(Color.FromArgb(245, 72, 66));
                gfx.FillEllipse(badgeBrush, 10, 0, 6, 6);
            }
        }

        Icon nextIcon;
        var hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            nextIcon = (Icon)tempIcon.Clone();
        }
        finally
        {
            _ = NativeMethods.DestroyIcon(hIcon);
        }

        var previousIcon = _currentIcon;
        try
        {
            _notifyIcon.Icon = nextIcon;
            _currentIcon = nextIcon;
        }
        catch
        {
            nextIcon.Dispose();
            throw;
        }

        previousIcon?.Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _menuRebuildPending = false;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip = null;
        ClearAndDisposeMenuItems();
        _notifyIcon.Dispose();
        _menu.Dispose();
        _currentIcon?.Dispose();
        _currentIcon = null;
    }
}
