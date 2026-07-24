using Astro2Mai.Core.Abstractions;

namespace Astro2Mai.Core.Audio;

/// <summary>Inputs for building a song's audio package.</summary>
public sealed class AudioBuildRequest
{
    public string SourceAudioPath { get; init; } = "";
    /// <summary>Asset base id → output files music{BaseId:000000}.acb/.awb.</summary>
    public int BaseId { get; init; }
    public string OutputDir { get; init; } = "";
    /// <summary>Preview start/length in seconds; null → PreviewTimer defaults.</summary>
    public double? PreviewStartSec { get; init; }
    public double? PreviewLengthSec { get; init; }
    /// <summary>AstroDX &first offset (seconds); reserved for audio/chart alignment.</summary>
    public double FirstOffsetSec { get; init; }
    /// <summary>
    /// Total lead-in adjustment in seconds, computed by the converter as
    /// (chart shift in seconds − &amp;first): positive → silence is prepended so chart t=0 lines up with
    /// audio t=0; negative → that much is trimmed from the source start. 0 = no adjustment.
    /// </summary>
    public double LeadInSec { get; init; }
    /// <summary>When set, four count-in ticks (one per beat at this BPM, from t=0) are rendered into the
    /// lead-in — the "4 beats before the song" official tracks carry. Null = no ticks.</summary>
    public double? CountInBpm { get; init; }
    /// <summary>Optional explicit donor acb path; otherwise the muxer/locator supplies one.</summary>
    public string? DonorAcbPath { get; init; }
    /// <summary>Encrypt the HCA with the maimai type-56 key to match the official on-disk format. Default true.</summary>
    public bool EncryptHca { get; init; } = true;
}

public sealed class AudioBuildResult
{
    public string AcbPath { get; init; } = "";
    public string AwbPath { get; init; } = "";
    public double PreviewStartSec { get; init; }
    public double PreviewLengthSec { get; init; }
    public double SongDurationSec { get; init; }
    public List<string> Warnings { get; init; } = new();
}

public interface IAudioPipeline
{
    string BackendName { get; }
    AudioBuildResult Build(AudioBuildRequest request);
}

/// <summary>Muxes encoded HCA streams into a donor acb/awb template. Cross-platform-agnostic seam;
/// the real implementation (Xv2CoreLib) is Windows-only and lives in Astro2Mai.Audio.</summary>
public interface IAcbMuxer
{
    string BackendName { get; }
    void Build(AcbMuxRequest request);
}

public sealed class AcbMuxRequest
{
    public string DonorAcbPath { get; init; } = "";
    public string DonorAwbPath { get; init; } = "";
    public byte[] SongHca { get; init; } = Array.Empty<byte>();
    public byte[]? PreviewHca { get; init; }
    public string OutAcbPath { get; init; } = "";
    public string OutAwbPath { get; init; } = "";
    // Song audio metadata used to correct the cloned donor's WaveformTable/CueTable.
    public int SongSampleCount { get; init; }
    public int SongSampleRate { get; init; }
    public int SongChannels { get; init; }
    public int SongLengthMs { get; init; }
}

/// <summary>
/// Orchestrates audio building: ffmpeg decode → VGAudio HCA encode (full + preview) → IAcbMuxer.
/// Everything except the muxer is cross-platform and unit-testable; the muxer is pluggable.
/// </summary>
public sealed class CriAudioPipeline : IAudioPipeline
{
    private readonly FfmpegDecoder _ffmpeg;
    private readonly HcaEncoder _hca;
    private readonly IAcbMuxer _muxer;
    private readonly DonorLocator _donors;
    private readonly ILog _log;

    public CriAudioPipeline(FfmpegDecoder ffmpeg, HcaEncoder hca, IAcbMuxer muxer, DonorLocator? donors = null, ILog? log = null)
    {
        _ffmpeg = ffmpeg;
        _hca = hca;
        _muxer = muxer;
        _log = log ?? new ConsoleLog(false);
        _donors = donors ?? new DonorLocator(_log);
    }

    public string BackendName => $"CRI pipeline (ffmpeg + VGAudio + {_muxer.BackendName})";

    public AudioBuildResult Build(AudioBuildRequest req)
    {
        var warnings = new List<string>();
        if (!File.Exists(req.SourceAudioPath))
            throw new FileNotFoundException("Source audio not found.", req.SourceAudioPath);
        if (string.IsNullOrEmpty(req.DonorAcbPath))
            throw new InvalidOperationException("No donor acb provided for the audio muxer.");

        Directory.CreateDirectory(req.OutputDir);
        string tmp = Path.Combine(req.OutputDir, ".audio_tmp");
        Directory.CreateDirectory(tmp);

        double duration = _ffmpeg.ProbeDurationSeconds(req.SourceAudioPath);
        var (pStart, pLen) = PreviewTimer.Resolve(req.PreviewStartSec, req.PreviewLengthSec, duration);
        _log.Info($"song {duration:0.0}s; preview {pStart:0.0}s..+{pLen:0.0}s");

        // Full song → WAV (with chart-alignment lead-in) → HCA (+ metadata).
        // LeadInSec > 0: prepend that much silence (rendering the 4-beat count-in when requested);
        // LeadInSec < 0: trim that much off the source start. Aligns chart t=0 with audio t=0.
        string songWav = Path.Combine(tmp, "song.wav");
        if (req.LeadInSec < -0.005)
        {
            _ffmpeg.DecodeToWav(req.SourceAudioPath, songWav, startSec: -req.LeadInSec);
        }
        else
        {
            string rawWav = Path.Combine(tmp, "song_raw.wav");
            _ffmpeg.DecodeToWav(req.SourceAudioPath, rawWav);
            if (req.LeadInSec > 0.005 || req.CountInBpm is > 0)
            {
                WavLeadIn.Apply(rawWav, songWav, Math.Max(0, req.LeadInSec), req.CountInBpm);
                _log.Info($"lead-in {Math.Max(0, req.LeadInSec):0.00}s prepended" +
                          (req.CountInBpm is > 0 ? $" with 4-beat count-in @ {req.CountInBpm:0.#} BPM" : ""));
            }
            else
            {
                File.Move(rawWav, songWav, true);
            }
        }
        var (songHca, info) = _hca.EncodeWavFileWithInfo(songWav);
        int lengthMs = info.SampleRate > 0 ? (int)Math.Round(info.SampleCount / (double)info.SampleRate * 1000) : 0;

        // Preview clip → WAV → HCA
        string prevWav = Path.Combine(tmp, "preview.wav");
        _ffmpeg.DecodeToWav(req.SourceAudioPath, prevWav, startSec: pStart, durationSec: pLen);
        byte[] prevHca = _hca.EncodeWavFile(prevWav);

        // Encrypt to the official type-56 keyed format (size-preserving, so muxer patches still hold).
        if (req.EncryptHca)
        {
            songHca = HcaEncryptor.Encrypt(songHca);
            prevHca = HcaEncryptor.Encrypt(prevHca);
            warnings.Add("HCA encrypted (type-56 maimai key) to match official format — decode confirmed only in-game.");
        }

        string donorAwb = Path.ChangeExtension(req.DonorAcbPath, ".awb");
        string outAcb = Path.Combine(req.OutputDir, $"music{req.BaseId:000000}.acb");
        string outAwb = Path.Combine(req.OutputDir, $"music{req.BaseId:000000}.awb");

        _muxer.Build(new AcbMuxRequest
        {
            DonorAcbPath = req.DonorAcbPath,
            DonorAwbPath = donorAwb,
            SongHca = songHca,
            PreviewHca = prevHca,
            OutAcbPath = outAcb,
            OutAwbPath = outAwb,
            SongSampleCount = info.SampleCount,
            SongSampleRate = info.SampleRate,
            SongChannels = info.Channels,
            SongLengthMs = lengthMs,
        });

        try { Directory.Delete(tmp, true); } catch { /* keep on failure */ }

        return new AudioBuildResult
        {
            AcbPath = outAcb,
            AwbPath = outAwb,
            PreviewStartSec = pStart,
            PreviewLengthSec = pLen,
            SongDurationSec = duration,
            Warnings = warnings,
        };
    }
}

/// <summary>
/// Test/cloud stub: writes the encoded HCA streams to disk and copies the donor acb as a placeholder
/// so the pipeline can be exercised end-to-end WITHOUT the Windows CRI library. NOT a valid game acb.
/// </summary>
public sealed class PassthroughAcbMuxer : IAcbMuxer
{
    private readonly ILog _log;
    public PassthroughAcbMuxer(ILog? log = null) => _log = log ?? new ConsoleLog(false);
    public string BackendName => "passthrough-stub";

    public void Build(AcbMuxRequest req)
    {
        File.WriteAllBytes(Path.ChangeExtension(req.OutAcbPath, ".song.hca"), req.SongHca);
        if (req.PreviewHca is not null) File.WriteAllBytes(Path.ChangeExtension(req.OutAcbPath, ".preview.hca"), req.PreviewHca);
        File.Copy(req.DonorAcbPath, req.OutAcbPath, true);
        if (File.Exists(req.DonorAwbPath)) File.Copy(req.DonorAwbPath, req.OutAwbPath, true);
        _log.Warn("PassthroughAcbMuxer: wrote HCA + copied donor as placeholder — NOT a real acb/awb. Use the Windows CRI muxer for a working package.");
    }
}
