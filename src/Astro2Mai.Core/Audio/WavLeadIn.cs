using System.Buffers.Binary;

namespace Astro2Mai.Core.Audio;

/// <summary>
/// Prepends a lead-in to a 48 kHz stereo 16-bit PCM WAV (the fixed format FfmpegDecoder produces) and
/// optionally renders maimai's 4-beat count-in as short ticks at the song BPM inside that lead-in —
/// reproducing the "4 beats before the song starts" that official tracks carry in their audio.
/// Pure C# so the result is deterministic and unit-testable (no ffmpeg filter graphs).
/// </summary>
public static class WavLeadIn
{
    /// <summary>
    /// Reads <paramref name="inWavPath"/>, prepends <paramref name="leadInSec"/> of silence, optionally
    /// mixes 4 count-in ticks (one per beat at <paramref name="countInBpm"/>, starting at t=0), and
    /// writes <paramref name="outWavPath"/>. Lead-in ≤ 0 → the file is copied unchanged.
    /// </summary>
    public static void Apply(string inWavPath, string outWavPath, double leadInSec, double? countInBpm)
    {
        var (fmt, data) = ReadPcm(inWavPath);
        if (fmt.BitsPerSample != 16)
            throw new NotSupportedException($"WAV must be 16-bit PCM (got {fmt.BitsPerSample}).");

        int bytesPerFrame = fmt.Channels * 2;
        int leadFrames = leadInSec > 0 ? (int)Math.Round(leadInSec * fmt.SampleRate) : 0;
        byte[] outData = new byte[(long)leadFrames * bytesPerFrame + data.Length];
        Buffer.BlockCopy(data, 0, outData, leadFrames * bytesPerFrame, data.Length);

        if (countInBpm is > 0)
            MixTicks(outData, fmt, countInBpm.Value);

        WritePcm(outWavPath, fmt, outData);
    }

    /// <summary>Four soft woodblock-style ticks at beats 0..3 (60/bpm apart), mixed additively.</summary>
    private static void MixTicks(byte[] pcm, WavFmt fmt, double bpm)
    {
        double beatSec = 60.0 / bpm;
        const double tickDur = 0.05;      // 50 ms
        const double freq = 1100.0;       // pitched click
        const double amp = 0.33;          // headroom-safe

        int totalFrames = pcm.Length / (fmt.Channels * 2);
        for (int beat = 0; beat < 4; beat++)
        {
            int start = (int)Math.Round(beat * beatSec * fmt.SampleRate);
            int len = (int)(tickDur * fmt.SampleRate);
            for (int i = 0; i < len; i++)
            {
                int frame = start + i;
                if (frame >= totalFrames) break;
                double t = i / (double)fmt.SampleRate;
                double env = Math.Exp(-t * 90.0); // fast decay
                double s = Math.Sin(2 * Math.PI * freq * t) * env * amp;
                short add = (short)(s * short.MaxValue);
                for (int ch = 0; ch < fmt.Channels; ch++)
                {
                    int off = (frame * fmt.Channels + ch) * 2;
                    int mixed = BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan(off, 2)) + add;
                    BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(off, 2),
                        (short)Math.Clamp(mixed, short.MinValue, short.MaxValue));
                }
            }
        }
    }

    public readonly record struct WavFmt(int Channels, int SampleRate, int BitsPerSample);

    /// <summary>Minimal RIFF reader: walks chunks, returns the fmt info + raw 'data' payload.</summary>
    public static (WavFmt fmt, byte[] data) ReadPcm(string path)
    {
        byte[] all = File.ReadAllBytes(path);
        if (all.Length < 44 || all[0] != 'R' || all[1] != 'I' || all[2] != 'F' || all[3] != 'F')
            throw new InvalidDataException("Not a RIFF/WAVE file.");

        WavFmt fmt = default;
        byte[]? data = null;
        int p = 12;
        while (p + 8 <= all.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(all, p, 4);
            int size = BinaryPrimitives.ReadInt32LittleEndian(all.AsSpan(p + 4, 4));
            int body = p + 8;
            if (id == "fmt ")
            {
                int channels = BinaryPrimitives.ReadInt16LittleEndian(all.AsSpan(body + 2, 2));
                int rate = BinaryPrimitives.ReadInt32LittleEndian(all.AsSpan(body + 4, 4));
                int bits = BinaryPrimitives.ReadInt16LittleEndian(all.AsSpan(body + 14, 2));
                fmt = new WavFmt(channels, rate, bits);
            }
            else if (id == "data")
            {
                int len = Math.Min(size, all.Length - body);
                data = new byte[len];
                Buffer.BlockCopy(all, body, data, 0, len);
            }
            p = body + size + (size & 1);
        }
        if (fmt.SampleRate == 0 || data is null) throw new InvalidDataException("WAV missing fmt/data chunk.");
        return (fmt, data);
    }

    private static void WritePcm(string path, WavFmt fmt, byte[] data)
    {
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        int byteRate = fmt.SampleRate * fmt.Channels * (fmt.BitsPerSample / 8);
        short blockAlign = (short)(fmt.Channels * (fmt.BitsPerSample / 8));
        w.Write("RIFF"u8); w.Write(36 + data.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)fmt.Channels);
        w.Write(fmt.SampleRate); w.Write(byteRate); w.Write(blockAlign); w.Write((short)fmt.BitsPerSample);
        w.Write("data"u8); w.Write(data.Length); w.Write(data);
    }
}
