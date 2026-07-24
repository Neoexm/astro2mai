using System.Globalization;
using System.Text;

namespace Astro2Mai.Core.Charts;

/// <summary>
/// Deterministic post-processing of composed ma2 text.
///
/// maimai's official charting convention (mirrored by MaiChartManager's importer) is that the first
/// note lands no earlier than the start of bar 1 (the second measure): bar 0 is the lead-in during
/// which official tracks carry their 4-beat count-in. Custom charts that start notes at bar 0 throw
/// the player straight into the song. <see cref="ShiftBars"/> moves the whole timeline later by N bars
/// so the converter can prepend matching audio; the initial BPM/MET definitions at 0/0 stay put
/// (NotesReader expects the first BPM at bar 0 tick 0), while later BPM/MET changes shift with the notes.
/// </summary>
public static class Ma2Shifter
{
    private static readonly HashSet<string> HeaderTags = new(StringComparer.Ordinal)
    {
        "VERSION", "FES_MODE", "BPM_DEF", "MET_DEF", "RESOLUTION", "CLK_DEF", "COMPATIBLE_CODE",
    };

    private static bool IsTotalsTag(string tag) => tag.StartsWith("T_", StringComparison.Ordinal)
                                                || tag.StartsWith("TTM_", StringComparison.Ordinal);

    private static bool IsTimelineTag(string tag) => tag is "BPM" or "MET" or "CLK" or "SEF";

    private static bool IsNoteTag(string tag) =>
        !HeaderTags.Contains(tag) && !IsTotalsTag(tag) && !IsTimelineTag(tag) && tag.Length >= 3;

    /// <summary>Bar of the earliest real note record, or int.MaxValue if the chart has none.</summary>
    public static int FirstNoteBar(string ma2Text)
    {
        int min = int.MaxValue;
        foreach (var line in ma2Text.Split('\n'))
        {
            var f = line.TrimEnd('\r').Split('\t');
            if (f.Length < 3 || !IsNoteTag(f[0])) continue;
            if (int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bar) && bar < min)
                min = bar;
        }
        return min;
    }

    /// <summary>The initial BPM (from the record at bar 0 tick 0, else BPM_DEF), or 0 if absent.</summary>
    public static double FirstBpm(string ma2Text)
    {
        double def = 0;
        foreach (var line in ma2Text.Split('\n'))
        {
            var f = line.TrimEnd('\r').Split('\t');
            if (f.Length >= 4 && f[0] == "BPM" && f[1] == "0" && f[2] == "0"
                && double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double b))
                return b;
            if (f.Length >= 2 && f[0] == "BPM_DEF"
                && double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && def == 0)
                def = d;
        }
        return def;
    }

    /// <summary>
    /// Returns the chart with every note (and every BPM/MET/CLK/SEF change except the initial 0/0
    /// definitions) moved <paramref name="bars"/> bars later. Header and totals lines are untouched.
    /// </summary>
    public static string ShiftBars(string ma2Text, int bars)
    {
        if (bars == 0) return ma2Text;
        if (bars < 0) throw new ArgumentOutOfRangeException(nameof(bars), "Only forward shifts are supported.");

        var sb = new StringBuilder(ma2Text.Length + 64);
        foreach (var raw in ma2Text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            var f = line.Split('\t');
            string tag = f.Length > 0 ? f[0] : "";

            bool shiftable =
                (IsTimelineTag(tag) && f.Length >= 3 && !(f[1] == "0" && f[2] == "0")) // keep initial defs at 0/0
                || (IsNoteTag(tag) && f.Length >= 3);

            if (shiftable && int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bar))
            {
                f[1] = (bar + bars).ToString(CultureInfo.InvariantCulture);
                line = string.Join('\t', f);
            }
            sb.Append(line).Append('\n');
        }
        return sb.ToString();
    }
}
