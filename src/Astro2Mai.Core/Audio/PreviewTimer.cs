namespace Astro2Mai.Core.Audio;

/// <summary>
/// Resolves the song-select preview segment [start, length] in seconds. The preview is baked into
/// the acb as a pre-cut clip (cue #1), so these numbers drive how the source is trimmed before
/// encoding. Values may come from AstroDX metadata or a GUI override; otherwise a sensible default.
/// </summary>
public static class PreviewTimer
{
    public const double DefaultLengthSeconds = 10.0;

    /// <summary>
    /// Returns a clamped (start, length) that fits within the song. Defaults: start ≈ 30% in,
    /// length 10 s. Guarantees 0 ≤ start and start+length ≤ songDuration (when duration is known).
    /// </summary>
    public static (double start, double length) Resolve(
        double? startSec, double? lengthSec, double songDurationSec, double defaultLength = DefaultLengthSeconds)
    {
        double len = lengthSec is > 0 ? lengthSec.Value : defaultLength;
        double start = startSec is >= 0 ? startSec.Value : (songDurationSec > 0 ? songDurationSec * 0.30 : 0);

        if (songDurationSec > 0)
        {
            if (len > songDurationSec) len = songDurationSec;
            if (start < 0) start = 0;
            if (start + len > songDurationSec) start = Math.Max(0, songDurationSec - len);
        }
        return (Math.Round(start, 3), Math.Round(len, 3));
    }
}
