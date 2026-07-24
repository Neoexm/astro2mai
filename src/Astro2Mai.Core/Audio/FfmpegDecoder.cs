using System.Globalization;
using System.Text.RegularExpressions;
using Astro2Mai.Core.Abstractions;

namespace Astro2Mai.Core.Audio;

/// <summary>
/// Decodes/segments source audio to 16-bit PCM WAV via ffmpeg (detected on PATH or a configured path).
/// Used to produce the full-song WAV and the pre-cut preview-clip WAV for HCA encoding.
/// </summary>
public sealed partial class FfmpegDecoder
{
    private readonly string _ffmpeg;
    private readonly ProcessRunner _runner;
    private readonly ILog _log;

    public FfmpegDecoder(string ffmpegPath = "ffmpeg", ProcessRunner? runner = null, ILog? log = null)
    {
        _ffmpeg = ffmpegPath;
        _log = log ?? new ConsoleLog(false);
        _runner = runner ?? new ProcessRunner(_log);
    }

    public bool IsAvailable()
    {
        try { return _runner.Run(_ffmpeg, new[] { "-version" }, 15_000).Success; }
        catch (ExternalToolException) { return false; }
    }

    /// <summary>Parses container duration (seconds) from ffmpeg's banner. Returns 0 if unknown.</summary>
    public double ProbeDurationSeconds(string sourcePath)
    {
        var r = _runner.Run(_ffmpeg, new[] { "-i", sourcePath }, 30_000);
        var m = DurationRegex().Match(r.StdErr);
        if (!m.Success) return 0;
        return int.Parse(m.Groups[1].Value) * 3600
             + int.Parse(m.Groups[2].Value) * 60
             + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Decodes (optionally a segment) to 16-bit stereo PCM WAV. <paramref name="startSec"/>/<paramref name="durationSec"/>
    /// null = whole file. Sample rate defaults to 48 kHz.
    /// </summary>
    public void DecodeToWav(string sourcePath, string outWavPath, double? startSec = null, double? durationSec = null, int sampleRate = 48000)
    {
        var args = new List<string> { "-y" };
        if (startSec is > 0) { args.Add("-ss"); args.Add(startSec.Value.ToString("0.###", CultureInfo.InvariantCulture)); }
        args.Add("-i"); args.Add(sourcePath);
        if (durationSec is > 0) { args.Add("-t"); args.Add(durationSec.Value.ToString("0.###", CultureInfo.InvariantCulture)); }
        args.Add("-ac"); args.Add("2");
        args.Add("-ar"); args.Add(sampleRate.ToString());
        args.Add("-c:a"); args.Add("pcm_s16le");
        args.Add(outWavPath);

        var r = _runner.Run(_ffmpeg, args, 180_000);
        if (!r.Success || !File.Exists(outWavPath))
            throw new ExternalToolException(
                $"ffmpeg failed to decode '{Path.GetFileName(sourcePath)}' (exit {r.ExitCode}). {FirstError(r.StdErr)}",
                r.CommandLine);
    }

    private static string FirstError(string stderr)
        => stderr.Split('\n').Reverse().FirstOrDefault(l => l.Contains("Error", StringComparison.OrdinalIgnoreCase))?.Trim() ?? "";

    [GeneratedRegex(@"Duration:\s*(\d+):(\d+):(\d+\.\d+)")]
    private static partial Regex DurationRegex();
}
