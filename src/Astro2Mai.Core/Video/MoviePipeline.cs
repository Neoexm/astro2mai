using Astro2Mai.Core.Abstractions;
using Astro2Mai.Core.Audio;
using Astro2Mai.Core.Video.WannaCRI;

namespace Astro2Mai.Core.Video;

public sealed class MovieResult
{
    public string Path { get; init; } = "";
    public long Bytes { get; init; }
    public string Format { get; init; } = "";
}

/// <summary>What to turn into the song's play-field background movie.</summary>
public sealed class MovieBuildRequest
{
    /// <summary>Preferred source: the .adx package's pv.mp4 (or any video). May be null.</summary>
    public string? SourceVideoPath { get; init; }
    /// <summary>Fallback still image (the jacket) used when there is no source video. May be null.</summary>
    public string? FallbackImagePath { get; init; }
    /// <summary>Destination file. Stock → MovieData/%06d.dat; AquaMai → LocalAssets/%06d.mp4.</summary>
    public string OutputPath { get; init; } = "";
    /// <summary>Seconds to hold a still-image movie (ignored for real video). The game loops it.</summary>
    public double StillSeconds { get; init; } = 5.0;
}

public interface IMoviePipeline
{
    string BackendName { get; }
    MovieResult Build(MovieBuildRequest req);
}

/// <summary>
/// Stock mode: a CRI <b>USM</b> (renamed <c>%06d.dat</c>) played by CriMana — the normal SDEZ movie
/// path, self-contained (no manifest). Pipeline: ffmpeg → VP9 <c>.ivf</c> → in-process USM muxer
/// (native C# port of WannaCRI, encrypted with maimai's video key) → <c>%06d.dat</c>.
///
/// This exists because a custom song with <b>no</b> <c>MovieData/%06d.dat</c> relies on the game's
/// <c>dummy.dat</c> fallback; shipping a real per-song USM is the robust, stock-correct behaviour and
/// removes that dependency. When the .adx has no video, a short looping still is built from the jacket.
/// </summary>
public sealed class StockMoviePipeline : IMoviePipeline
{
    // maimai's CRI video key (same value CriMana uses to decrypt SDEZ movies). Also used by MaiChartManager.
    public const ulong MaimaiVideoKey = 0x7F4551499DF55E68UL;

    private readonly string _ffmpeg;
    private readonly string _ffprobe;
    private readonly ProcessRunner _runner;
    private readonly ILog _log;

    public StockMoviePipeline(string ffmpegPath = "ffmpeg", string? ffprobePath = null, ProcessRunner? runner = null, ILog? log = null)
    {
        _ffmpeg = ffmpegPath;
        _ffprobe = ffprobePath ?? DeriveFfprobe(ffmpegPath);
        _log = log ?? new ConsoleLog(false);
        _runner = runner ?? new ProcessRunner(_log);
    }

    public string BackendName => "Stock CRI USM (native)";

    public MovieResult Build(MovieBuildRequest req)
    {
        bool haveVideo = !string.IsNullOrEmpty(req.SourceVideoPath) && File.Exists(req.SourceVideoPath);
        bool haveImage = !string.IsNullOrEmpty(req.FallbackImagePath) && File.Exists(req.FallbackImagePath);
        if (!haveVideo && !haveImage)
            throw new FileNotFoundException("No movie source and no fallback jacket image to build a movie from.");

        Directory.CreateDirectory(Path.GetDirectoryName(req.OutputPath)!);
        string tmp = Path.Combine(Path.GetTempPath(), "astro2mai_usm_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        string ivf = Path.Combine(tmp, "movie.ivf");
        try
        {
            // 1) Encode to VP9 in an IVF container (the USM muxer consumes IVF-wrapped VP9).
            string[] enc = haveVideo
                ? new[] { "-y", "-i", req.SourceVideoPath!, "-an", "-sn", "-map", "0:v:0",
                          "-c:v", "libvpx-vp9", "-cpu-used", "5", "-pix_fmt", "yuv420p",
                          "-vf", "scale=w='min(1080,iw)':h='min(1080,ih)':force_original_aspect_ratio=decrease:force_divisible_by=2",
                          "-f", "ivf", ivf }
                // Still: 30fps + a 1s keyframe interval to match official movies (all 30fps); a 5fps still
                // produced a movie CriMana refused to prepare (→ play-start hang).
                : new[] { "-y", "-loop", "1", "-framerate", "30", "-i", req.FallbackImagePath!,
                          "-t", req.StillSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                          "-r", "30", "-an", "-sn", "-map", "0:v:0",
                          "-c:v", "libvpx-vp9", "-cpu-used", "5", "-pix_fmt", "yuv420p", "-g", "30", "-keyint_min", "30",
                          "-vf", "scale=1080:1080:force_original_aspect_ratio=decrease:force_divisible_by=2,pad=1080:1080:(ow-iw)/2:(oh-ih)/2:color=black",
                          "-f", "ivf", ivf };
            var r = _runner.Run(_ffmpeg, enc, 600_000);
            if (!r.Success || !File.Exists(ivf) || new FileInfo(ivf).Length == 0)
                throw new ExternalToolException($"ffmpeg VP9 encode failed (exit {r.ExitCode}). {Trunc(r.StdErr)}", r.CommandLine);

            // 2) Mux IVF → USM (native), encrypted with maimai's video key, then place as %06d.dat.
            UsmCreator.FfmpegPath = _ffmpeg;
            UsmCreator.FfprobePath = _ffprobe;
            string usmOut = Path.Combine(tmp, "movie.usm");
            UsmCreator.Create(ivf, usmOut, MaimaiVideoKey);
            if (!File.Exists(usmOut) || new FileInfo(usmOut).Length == 0)
                throw new ExternalToolException("USM muxer produced no output.", "UsmCreator.Create");

            File.Copy(usmOut, req.OutputPath, true);
            _log.Info($"movie (Stock USM{(haveVideo ? "" : ", still from jacket")}) → {Path.GetFileName(req.OutputPath)}");
            return new MovieResult { Path = req.OutputPath, Bytes = new FileInfo(req.OutputPath).Length, Format = haveVideo ? "usm-vp9" : "usm-vp9-still" };
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { /* temp */ }
        }
    }

    private static string DeriveFfprobe(string ffmpeg)
    {
        if (string.IsNullOrWhiteSpace(ffmpeg) || ffmpeg == "ffmpeg") return "ffprobe";
        string probe = ffmpeg.Replace("ffmpeg", "ffprobe");
        return File.Exists(probe) ? probe : "ffprobe";
    }

    private static string Trunc(string s) => string.IsNullOrEmpty(s) ? "" : (s.Length <= 400 ? s : s[..400]);
}

/// <summary>
/// AquaMai mode: a loose H.264 MP4 played by AquaMai's MovieLoader (Unity VideoPlayer). No USM.
/// Requires AquaMai — will NOT play on a stock game. When the .adx has no video, a still from the jacket.
/// </summary>
public sealed class AquaMaiMoviePipeline : IMoviePipeline
{
    private readonly string _ffmpeg;
    private readonly ProcessRunner _runner;
    private readonly ILog _log;

    public AquaMaiMoviePipeline(string ffmpegPath = "ffmpeg", ProcessRunner? runner = null, ILog? log = null)
    {
        _ffmpeg = ffmpegPath;
        _log = log ?? new ConsoleLog(false);
        _runner = runner ?? new ProcessRunner(_log);
    }

    public string BackendName => "AquaMai loose H.264 MP4";

    public MovieResult Build(MovieBuildRequest req)
    {
        bool haveVideo = !string.IsNullOrEmpty(req.SourceVideoPath) && File.Exists(req.SourceVideoPath);
        bool haveImage = !string.IsNullOrEmpty(req.FallbackImagePath) && File.Exists(req.FallbackImagePath);
        if (!haveVideo && !haveImage)
            throw new FileNotFoundException("No movie source and no fallback jacket image to build a movie from.");
        Directory.CreateDirectory(Path.GetDirectoryName(req.OutputPath)!);

        string[] args = haveVideo
            ? new[] { "-y", "-i", req.SourceVideoPath!, "-an", "-c:v", "libx264", "-pix_fmt", "yuv420p",
                      "-vf", "scale=w='min(1080,iw)':h='min(1080,ih)':force_original_aspect_ratio=decrease:force_divisible_by=2",
                      "-preset", "veryfast", "-crf", "23", "-movflags", "+faststart", req.OutputPath }
            : new[] { "-y", "-loop", "1", "-i", req.FallbackImagePath!, "-t", req.StillSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                      "-r", "5", "-an", "-c:v", "libx264", "-pix_fmt", "yuv420p",
                      "-vf", "scale=1080:1080:force_original_aspect_ratio=decrease:force_divisible_by=2,pad=1080:1080:(ow-iw)/2:(oh-ih)/2:color=black",
                      "-preset", "veryfast", "-crf", "23", "-movflags", "+faststart", req.OutputPath };
        var r = _runner.Run(_ffmpeg, args, 600_000);
        if (!r.Success || !File.Exists(req.OutputPath))
            throw new ExternalToolException($"ffmpeg failed to transcode the movie (exit {r.ExitCode}).", r.CommandLine);
        _log.Info($"movie (AquaMai MP4{(haveVideo ? "" : ", still from jacket")}) → {Path.GetFileName(req.OutputPath)}");
        return new MovieResult { Path = req.OutputPath, Bytes = new FileInfo(req.OutputPath).Length, Format = haveVideo ? "h264-mp4" : "h264-mp4-still" };
    }
}
