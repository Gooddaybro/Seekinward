using System.Buffers.Binary;
using System.Text;
using Seekinward.App.Models;
using Seekinward.App.Platform;
using Seekinward.SharedProtocol;
using Xunit;

namespace Seekinward.Tests;

public sealed class PlatformServicesTests
{
    [Fact]
    public void BuildCandidates_Antigravity_OrdersAndDeduplicates()
    {
        var withDefault = WindowActivator.BuildCandidates("antigravity", AgentSource.Antigravity);
        Assert.Equal(["antigravity"], withDefault);

        var withOverride = WindowActivator.BuildCandidates("  Code ", AgentSource.Antigravity);
        Assert.Equal(["code", "antigravity"], withOverride);

        var withNull = WindowActivator.BuildCandidates(null, AgentSource.Antigravity);
        Assert.Equal(["antigravity"], withNull);
    }

    [Fact]
    public void BuildCandidates_Claude_IncludesExpectedFallbacksWithoutDuplicates()
    {
        var defaultOrder = WindowActivator.BuildCandidates(null, AgentSource.Claude);
        Assert.Equal(["claude", "code", "windowsterminal", "powershell", "pwsh"], defaultOrder);

        var overrideDuplicateFallback = WindowActivator.BuildCandidates("Code", AgentSource.Claude);
        Assert.Equal(["code", "claude", "windowsterminal", "powershell", "pwsh"], overrideDuplicateFallback);
    }

    [Fact]
    public void BuildCandidates_Codex_IncludesExpectedFallbacksWithoutDuplicates()
    {
        var defaultOrder = WindowActivator.BuildCandidates("", AgentSource.Codex);
        Assert.Equal(["codex", "code", "windowsterminal", "powershell", "pwsh"], defaultOrder);

        var customOverride = WindowActivator.BuildCandidates("PWSH", AgentSource.Codex);
        Assert.Equal(["pwsh", "codex", "code", "windowsterminal", "powershell"], customOverride);
    }

    [Fact]
    public void BuildCandidates_Custom_IncludesExpectedFallbacksWithoutDuplicates()
    {
        var defaultOrder = WindowActivator.BuildCandidates(null, AgentSource.Custom);
        Assert.Equal(["windowsterminal", "code", "powershell"], defaultOrder);

        var customOverride = WindowActivator.BuildCandidates("wezterm", AgentSource.Custom);
        Assert.Equal(["wezterm", "windowsterminal", "code", "powershell"], customOverride);
    }

    [Fact]
    public void SelectBestWindow_PrefersWorkspaceNameMatchWithinHighestPriorityCandidate()
    {
        var windows = new List<WindowActivator.TopWindowInfo>
        {
            new((IntPtr)1, "code", "OtherRepo - Visual Studio Code"),
            new((IntPtr)2, "code", "Seekinward - Visual Studio Code"),
            new((IntPtr)3, "windowsterminal", "Seekinward")
        };

        var candidates = WindowActivator.BuildCandidates(null, AgentSource.Custom);
        // windowsterminal is first in Custom, and window 3 matches both candidate and workspace
        var customBest = WindowActivator.SelectBestWindow(windows, candidates, "seekinward");
        Assert.NotNull(customBest);
        Assert.Equal((IntPtr)3, customBest.Handle);

        // When primary is code, should prefer window 2 over window 1 due to workspaceName
        var codeCandidates = WindowActivator.BuildCandidates("code", AgentSource.Claude);
        var codeBest = WindowActivator.SelectBestWindow(windows, codeCandidates, "SEEKINWARD");
        Assert.NotNull(codeBest);
        Assert.Equal((IntPtr)2, codeBest.Handle);
    }

    [Fact]
    public void SelectBestWindow_FallsBackToFirstCandidateWindowAndAcrossCandidates()
    {
        var windows = new List<WindowActivator.TopWindowInfo>
        {
            new((IntPtr)10, "powershell", "Windows PowerShell"),
            new((IntPtr)11, "code", "ProjectA - VS Code"),
            new((IntPtr)12, "code", "ProjectB - VS Code")
        };

        var candidates = WindowActivator.BuildCandidates(null, AgentSource.Claude);
        // claude is absent, falls back to code; workspace does not match, picks first code window
        var best = WindowActivator.SelectBestWindow(windows, candidates, "NonExistentWorkspace");
        Assert.NotNull(best);
        Assert.Equal((IntPtr)11, best.Handle);

        // When no candidate matches at all, returns null
        var none = WindowActivator.SelectBestWindow(windows, ["antigravity"], null);
        Assert.Null(none);
    }

    [Theory]
    [InlineData(HotKeyPreset.AltShiftP, 0x0001u | 0x0004u | 0x4000u, 0x50u)]
    [InlineData(HotKeyPreset.CtrlAltS, 0x0002u | 0x0001u | 0x4000u, 0x53u)]
    [InlineData(HotKeyPreset.CtrlAltP, 0x0002u | 0x0001u | 0x4000u, 0x50u)]
    public void MapPreset_ReturnsExpectedWin32ModifiersAndVirtualKey(
        HotKeyPreset preset,
        uint expectedModifiers,
        uint expectedVirtualKey)
    {
        var mapped = GlobalHotKeyManager.MapPreset(preset);
        Assert.NotNull(mapped);
        Assert.Equal(expectedModifiers, mapped.Value.Modifiers);
        Assert.Equal(expectedVirtualKey, mapped.Value.VirtualKey);
    }

    [Fact]
    public void MapPreset_DisabledOrInvalid_ReturnsNull()
    {
        Assert.Null(GlobalHotKeyManager.MapPreset(HotKeyPreset.Disabled));
        Assert.Null(GlobalHotKeyManager.MapPreset((HotKeyPreset)999));
    }

    [Theory]
    [InlineData(SoundOption.Glass)]
    [InlineData(SoundOption.Pop)]
    [InlineData(SoundOption.Tink)]
    [InlineData(SoundOption.Hero)]
    [InlineData(SoundOption.Ping)]
    [InlineData(SoundOption.Submarine)]
    public void SynthesizeTone_ProducesValidPcmWaveHeaderAndChunkSizes(SoundOption option)
    {
        var wav = SoundPlayerService.SynthesizeTone(option);

        Assert.True(wav.Length > 44);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));

        var riffSize = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4, 4));
        Assert.Equal(wav.Length - 8, riffSize);

        Assert.Equal("WAVEfmt ", Encoding.ASCII.GetString(wav, 8, 8));

        var fmtChunkSize = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(16, 4));
        var audioFormat = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20, 2));
        var channels = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22, 2));
        var sampleRate = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24, 4));
        var byteRate = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(28, 4));
        var blockAlign = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(32, 2));
        var bitsPerSample = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34, 2));

        Assert.Equal(16, fmtChunkSize);
        Assert.Equal(1, audioFormat);
        Assert.Equal(1, channels);
        Assert.Equal(22050, sampleRate);
        Assert.Equal(44100, byteRate);
        Assert.Equal(2, blockAlign);
        Assert.Equal(16, bitsPerSample);

        Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));
        var dataSize = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40, 4));
        Assert.Equal(wav.Length - 44, dataSize);
        Assert.True(dataSize > 0);
        Assert.Equal(0, dataSize % 2);

        var lastSample = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(wav.Length - 2, 2));
        Assert.Equal((short)0, lastSample);
    }

    [Fact]
    public void SynthesizeTone_MuteOrInvalid_ReturnsEmpty()
    {
        Assert.Empty(SoundPlayerService.SynthesizeTone(SoundOption.Mute));
        Assert.Empty(SoundPlayerService.SynthesizeTone((SoundOption)999));
    }

    [Fact]
    public void IsFullScreenRect_NormalMaximizedFramedWindow_ReturnsFalse()
    {
        var monitorRect = new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
        var maximizedOvershootRect = new NativeMethods.RECT { Left = -8, Top = -8, Right = 1928, Bottom = 1088 };
        long framedStyle = NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME;

        var result = ForegroundMonitor.IsFullScreenRect(
            maximizedOvershootRect,
            monitorRect,
            isMaximized: true,
            windowStyle: framedStyle);

        Assert.False(result);
    }

    [Theory]
    [InlineData(false, 0L)]
    [InlineData(true, 0L)]
    [InlineData(true, NativeMethods.WS_CAPTION)]
    public void IsFullScreenRect_BorderlessFullScreenWindow_ReturnsTrue(bool isMaximized, long windowStyle)
    {
        var monitorRect = new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
        var fullRect = new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };

        var result = ForegroundMonitor.IsFullScreenRect(
            fullRect,
            monitorRect,
            isMaximized,
            windowStyle);

        Assert.True(result);
    }

    [Fact]
    public void IsFullScreenRect_NonCoveringWindow_ReturnsFalse()
    {
        var monitorRect = new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
        var partialRect = new NativeMethods.RECT { Left = 100, Top = 100, Right = 1600, Bottom = 900 };

        Assert.False(ForegroundMonitor.IsFullScreenRect(partialRect, monitorRect, isMaximized: false, windowStyle: 0));
    }

    [Fact]
    public void ForegroundMonitor_GuardsNullCtor_ZeroHwnd_AndIdempotentDispose()
    {
        Assert.Throws<ArgumentNullException>(() => new ForegroundMonitor(null!));
        Assert.Null(ForegroundMonitor.ResolveAppIdForWindow(IntPtr.Zero));

        using var monitor = new ForegroundMonitor(() => IntPtr.Zero);
        monitor.Dispose();
        monitor.Dispose();
    }

    [Fact]
    public void BuildCandidates_StripsTrailingExeSuffix()
    {
        var candidates = WindowActivator.BuildCandidates("Code.exe", AgentSource.Claude);
        Assert.Equal(["code", "claude", "windowsterminal", "powershell", "pwsh"], candidates);
    }

    [Fact]
    public void GlobalHotKeyManager_HandlesBeforeAttach_DisabledReset_AndPostDispose()
    {
        using var manager = new GlobalHotKeyManager();

        Assert.False(manager.Register(HotKeyPreset.AltShiftP));
        Assert.True(manager.LastRegistrationFailed);

        Assert.True(manager.Register(HotKeyPreset.Disabled));
        Assert.False(manager.LastRegistrationFailed);

        manager.Dispose();
        manager.Dispose();

        Assert.False(manager.Register(HotKeyPreset.AltShiftP));
        Assert.False(manager.Register(HotKeyPreset.Disabled));
    }
}
