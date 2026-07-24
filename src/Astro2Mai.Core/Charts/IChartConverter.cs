namespace Astro2Mai.Core.Charts;

/// <summary>Target ma2 format version. The 1.66 game reads all three (no version gate).</summary>
public enum Ma2FormatVersion { V103, V104, V105 }

/// <summary>Outcome of converting a single simai difficulty to ma2.</summary>
public sealed class ChartConversionResult
{
    /// <summary>The simai inote index that was converted (2..7).</summary>
    public int SimaiIndex { get; init; }
    /// <summary>The composed ma2 file text.</summary>
    public string Ma2Text { get; init; } = "";
    /// <summary>Total note count (from the ma2 <c>T_NUM_ALL</c>); becomes Music.xml maxNotes.</summary>
    public int NoteCount { get; init; }
    public Ma2FormatVersion Version { get; init; }
    /// <summary>Non-fatal notes about the conversion (e.g. pre-processing that was applied).</summary>
    public List<string> Warnings { get; init; } = new();
}

/// <summary>
/// Converts simai chart data into maimai ma2. Implemented in-process by <see cref="MaiLibConverter"/>;
/// the interface lets the backend be swapped (e.g. a subprocess converter) without touching callers.
/// </summary>
public interface IChartConverter
{
    string BackendName { get; }

    /// <summary>
    /// Converts the <paramref name="simaiIndex"/> difficulty (<c>&amp;inote_N</c>) from a full
    /// maidata.txt into ma2. Throws <see cref="ChartConversionException"/> if that difficulty
    /// is absent or cannot be parsed.
    /// </summary>
    ChartConversionResult Convert(string maidataText, int simaiIndex, Ma2FormatVersion version = Ma2FormatVersion.V104);
}

public sealed class ChartConversionException : Exception
{
    public ChartConversionException(string message, Exception? inner = null) : base(message, inner) { }

    /// <summary>
    /// True when the difficulty uses AstroDX-specific notation that maimai's ma2 format cannot
    /// represent (e.g. touch-zone slides) — i.e. a genuine format limitation, not a converter bug.
    /// Lets callers give the user an accurate reason.
    /// </summary>
    public bool Unsupported { get; init; }
}
