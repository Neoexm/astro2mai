using Astro2Mai.Core.Abstractions;
using MaiLib;

namespace Astro2Mai.Core.Charts;

/// <summary>
/// In-process chart backend built on MaiLib (GPL). Pipeline mirrors MaichartConverter's
/// validated CompileSimai path: SimaiTokenizer → SimaiParser.ChartOfToken → Ma2.Compose.
/// </summary>
public sealed class MaiLibConverter : IChartConverter
{
    private readonly ILog _log;
    public MaiLibConverter(ILog? log = null) => _log = log ?? new ConsoleLog(false);

    public string BackendName => "MaiLib (in-process)";

    public ChartConversionResult Convert(string maidataText, int simaiIndex, Ma2FormatVersion version = Ma2FormatVersion.V104)
    {
        var warnings = new List<string>();
        string clean = SimaiPreprocessor.Clean(maidataText, warnings);

        SimaiTokenizer tokenizer;
        try
        {
            tokenizer = new SimaiTokenizer();
            tokenizer.UpdateFromText(clean);
        }
        catch (Exception ex)
        {
            throw new ChartConversionException("MaiLib failed to tokenize the maidata.", ex);
        }

        string key = simaiIndex.ToString();
        if (!tokenizer.ChartCandidates.TryGetValue(key, out var tokens))
            throw new ChartConversionException(
                $"maidata has no inote_{simaiIndex} chart (available: {string.Join(",", tokenizer.ChartCandidates.Keys)}).");

        Chart chart;
        try
        {
            chart = new SimaiParser().ChartOfToken(tokens);
        }
        catch (Exception ex)
        {
            // Surface an AstroDX-only construct (e.g. a touch-zone slide) as a clear, actionable reason
            // rather than a raw parser stack trace. The parser wraps the original in a ParsingException,
            // so walk the inner chain to find the specific cause.
            if (FindUnsupported(ex) is { } unsupported)
                throw new ChartConversionException(
                    $"inote_{simaiIndex} uses notation maimai can't represent: {unsupported.Message}", ex)
                    { Unsupported = true };
            throw new ChartConversionException($"MaiLib failed to parse inote_{simaiIndex}: {ex.Message}", ex);
        }

        var chartVersion = version switch
        {
            Ma2FormatVersion.V103 => ChartEnum.ChartVersion.Ma2_103,
            Ma2FormatVersion.V105 => ChartEnum.ChartVersion.Ma2_105,
            _ => ChartEnum.ChartVersion.Ma2_104,
        };

        string ma2Text;
        try
        {
            ma2Text = new Ma2(chart) { ChartVersion = chartVersion }.Compose();
        }
        catch (Exception ex)
        {
            throw new ChartConversionException($"MaiLib failed to compose ma2 for inote_{simaiIndex}: {ex.Message}", ex);
        }

        int notes = ExtractNoteCount(ma2Text);
        if (notes == 0) warnings.Add($"inote_{simaiIndex}: T_NUM_ALL is 0 — chart may be empty or unparsed.");

        _log.Info($"Converted inote_{simaiIndex} → ma2 {version} ({notes} notes)");
        return new ChartConversionResult
        {
            SimaiIndex = simaiIndex,
            Ma2Text = ma2Text,
            NoteCount = notes,
            Version = version,
            Warnings = warnings,
        };
    }

    /// <summary>Walks the inner-exception chain for an AstroDX-only notation that ma2 can't represent.</summary>
    private static UnsupportedChartNotationException? FindUnsupported(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
            if (ex is UnsupportedChartNotationException u) return u;
        return null;
    }

    /// <summary>Reads the total note count from the ma2 statistics block (T_NUM_ALL).</summary>
    internal static int ExtractNoteCount(string ma2Text)
    {
        foreach (var line in ma2Text.Split('\n'))
        {
            if (!line.StartsWith("T_NUM_ALL")) continue;
            var parts = line.Split('\t');
            if (parts.Length >= 2 && int.TryParse(parts[1].Trim(), out var n)) return n;
        }
        return 0;
    }
}
