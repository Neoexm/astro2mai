using Astro2Mai.Core.Abstractions;

namespace Astro2Mai.Core.Audio;

/// <summary>A donor acb/awb pair from the game, reused as the template for a new song's audio.</summary>
public sealed class Donor
{
    public string AcbPath { get; init; } = "";
    public string AwbPath { get; init; } = "";
    public long AwbBytes { get; init; }
    public string Name => Path.GetFileNameWithoutExtension(AcbPath);
}

/// <summary>
/// Finds a donor acb/awb pair in the game's SoundData. maimai song acbs are 2-cue (full + preview),
/// so any <c>music%06d.acb</c> with a matching <c>.awb</c> works as a template. Prefers the smallest.
/// </summary>
public sealed class DonorLocator
{
    private readonly ILog _log;
    public DonorLocator(ILog? log = null) => _log = log ?? new ConsoleLog(false);

    public Donor? FindSmallest(string soundDataDir)
    {
        if (!Directory.Exists(soundDataDir)) return null;
        Donor? best = null;
        foreach (var acb in Directory.EnumerateFiles(soundDataDir, "music*.acb"))
        {
            string awb = Path.ChangeExtension(acb, ".awb");
            if (!File.Exists(awb)) continue;
            long bytes = new FileInfo(awb).Length;
            if (best is null || bytes < best.AwbBytes)
                best = new Donor { AcbPath = acb, AwbPath = awb, AwbBytes = bytes };
        }
        if (best is not null) _log.Info($"Donor: {best.Name} (awb {best.AwbBytes / 1024} KB)");
        else _log.Warn($"No donor acb/awb pair found in {soundDataDir}");
        return best;
    }

    /// <summary>
    /// Finds the smallest donor that is actually COMPATIBLE with the single-stream muxer: its AWB has
    /// exactly 1 stream and its ACB has ≥2 cues (cue 0 = full, cue 1 = preview). Falls back to the
    /// smallest pair with a warning if none validate. This avoids blindly using the first acb found.
    /// </summary>
    public Donor? FindCompatible(string soundDataDir)
    {
        if (!Directory.Exists(soundDataDir)) return null;
        Donor? best = null, smallestAny = null;
        foreach (var acb in Directory.EnumerateFiles(soundDataDir, "music*.acb"))
        {
            string awb = Path.ChangeExtension(acb, ".awb");
            if (!File.Exists(awb)) continue;
            long bytes = new FileInfo(awb).Length;
            var cand = new Donor { AcbPath = acb, AwbPath = awb, AwbBytes = bytes };
            if (smallestAny is null || bytes < smallestAny.AwbBytes) smallestAny = cand;
            if (IsCompatible(cand) && (best is null || bytes < best.AwbBytes)) best = cand;
        }
        if (best is not null) { _log.Info($"Donor (validated 1-stream, ≥2 cues): {best.Name}"); return best; }
        if (smallestAny is not null) _log.Warn($"No donor validated as 1-stream/2-cue; using smallest ({smallestAny.Name}).");
        return smallestAny;
    }

    /// <summary>True if the pair is a single-stream AWB whose ACB has ≥2 cues.</summary>
    public bool IsCompatible(Donor d)
    {
        try
        {
            var r = AudioInspector.Inspect(d.AcbPath);
            return r.AwbStreamCount == 1 && r.CueCount >= 2;
        }
        catch { return false; }
    }

    /// <summary>Finds a specific donor by base id, e.g. 1255 → music001255.acb/.awb.</summary>
    public Donor? ForBaseId(string soundDataDir, int baseId)
    {
        string acb = Path.Combine(soundDataDir, $"music{baseId:000000}.acb");
        string awb = Path.Combine(soundDataDir, $"music{baseId:000000}.awb");
        return File.Exists(acb) && File.Exists(awb)
            ? new Donor { AcbPath = acb, AwbPath = awb, AwbBytes = new FileInfo(awb).Length }
            : null;
    }
}
