using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using System.Media;
using System.Text;
using Seekinward.App.Models;
using Seekinward.App.State;

namespace Seekinward.App.Platform;

/// <summary>
/// Synthesizes and caches lightweight in-memory PCM WAV notification chimes and plays them off the UI thread.
/// </summary>
public sealed class SoundPlayerService : ISoundPlayer
{
    private const int SampleRate = 22050;
    private const short Channels = 1;
    private const short BitsPerSample = 16;
    private const int HeaderSize = 44;

    private readonly ConcurrentDictionary<SoundOption, byte[]> _wavCache = new();

    public void Play(SoundOption option)
    {
        if (option == SoundOption.Mute || !Enum.IsDefined(option))
        {
            return;
        }

        var wavBytes = _wavCache.GetOrAdd(option, SynthesizeTone);
        if (wavBytes.Length == 0)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                using var stream = new MemoryStream(wavBytes, writable: false);
                using var player = new SoundPlayer(stream);
                player.PlaySync();
            }
            catch
            {
                // Audio playback is best-effort; ignore missing or unavailable audio devices.
            }
        });
    }

    internal static byte[] SynthesizeTone(SoundOption option)
    {
        if (option == SoundOption.Mute || !Enum.IsDefined(option))
        {
            return Array.Empty<byte>();
        }

        var (durationMs, startHz, endHz, harmonicRatio, decayRate) = option switch
        {
            SoundOption.Glass => (220, 1568.0, 1568.0, 0.35, 9.0),
            SoundOption.Pop => (95, 520.0, 880.0, 0.15, 18.0),
            SoundOption.Tink => (110, 1975.5, 1975.5, 0.25, 16.0),
            SoundOption.Hero => (240, 523.25, 783.99, 0.30, 7.5),
            SoundOption.Ping => (200, 1318.5, 1318.5, 0.20, 10.0),
            SoundOption.Submarine => (250, 392.0, 329.63, 0.25, 6.5),
            _ => (0, 0.0, 0.0, 0.0, 0.0)
        };

        if (durationMs <= 0)
        {
            return Array.Empty<byte>();
        }

        var sampleCount = SampleRate * durationMs / 1000;
        var dataSize = sampleCount * (BitsPerSample / 8);
        var wav = new byte[HeaderSize + dataSize];

        WriteWaveHeader(wav.AsSpan(0, HeaderSize), dataSize);

        var attackSamples = Math.Max(1, SampleRate * 6 / 1000);
        var releaseSamples = Math.Min(sampleCount, 120);
        var phase = 0.0;
        var harmonicPhase = 0.0;

        for (var i = 0; i < sampleCount; i++)
        {
            var t = (double)i / sampleCount;
            var freq = option == SoundOption.Hero
                ? (t < 0.45 ? startHz : endHz)
                : startHz + (endHz - startHz) * t;

            phase += 2.0 * Math.PI * freq / SampleRate;
            harmonicPhase += 2.0 * Math.PI * (freq * 1.5) / SampleRate;

            var attack = i < attackSamples ? (double)i / attackSamples : 1.0;
            var release = i >= sampleCount - releaseSamples
                ? (double)(sampleCount - 1 - i) / releaseSamples
                : 1.0;
            var seconds = (double)i / SampleRate;
            var envelope = attack * release * Math.Exp(-decayRate * seconds);

            var rawSample = (Math.Sin(phase) + harmonicRatio * Math.Sin(harmonicPhase)) / (1.0 + harmonicRatio);
            var pcm = (short)Math.Clamp(rawSample * envelope * 0.42 * short.MaxValue, short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(HeaderSize + i * 2, 2), pcm);
        }

        return wav;
    }

    private static void WriteWaveHeader(Span<byte> header, int dataSize)
    {
        const int byteRate = SampleRate * Channels * (BitsPerSample / 8);
        const short blockAlign = Channels * (BitsPerSample / 8);

        Encoding.ASCII.GetBytes("RIFF", header[0..4]);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..8], 36 + dataSize);
        Encoding.ASCII.GetBytes("WAVE", header[8..12]);
        Encoding.ASCII.GetBytes("fmt ", header[12..16]);
        BinaryPrimitives.WriteInt32LittleEndian(header[16..20], 16);
        BinaryPrimitives.WriteInt16LittleEndian(header[20..22], 1);
        BinaryPrimitives.WriteInt16LittleEndian(header[22..24], Channels);
        BinaryPrimitives.WriteInt32LittleEndian(header[24..28], SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(header[28..32], byteRate);
        BinaryPrimitives.WriteInt16LittleEndian(header[32..34], blockAlign);
        BinaryPrimitives.WriteInt16LittleEndian(header[34..36], BitsPerSample);
        Encoding.ASCII.GetBytes("data", header[36..40]);
        BinaryPrimitives.WriteInt32LittleEndian(header[40..44], dataSize);
    }
}
