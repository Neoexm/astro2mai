using Astro2Mai.Core.Charts;
using Xunit;

namespace Astro2Mai.Core.Tests;

public class ChartConversionTests
{
    private static string Maidata(string inote5) =>
        "&title=Synthetic\n&artist=Test\n&wholebpm=120\n&cabinet=DX\n&lv_5=13\n&inote_5=\n" + inote5 + "\nE\n";

    [Fact]
    public void ConvertsPureTaps_CountAndVersion()
    {
        var conv = new MaiLibConverter();
        var r = conv.Convert(Maidata("(120){4}1,2,3,4,"), simaiIndex: 5);
        Assert.Equal(4, r.NoteCount);
        Assert.Contains("VERSION\t0.00.00\t1.04.00", r.Ma2Text);
        Assert.Contains("FES_MODE\t0", r.Ma2Text);
        Assert.Equal(4, r.Ma2Text.Split('\n').Count(l => l.StartsWith("NMTAP")));
    }

    [Fact]
    public void GrandSlideProducesSllOrSlr()
    {
        // "V" is the grand slide the 2023 guide warned MaichartConverter reversed — verify it survives.
        var conv = new MaiLibConverter();
        var r = conv.Convert(Maidata("(120){1}1V35[4:1],"), simaiIndex: 5);
        Assert.True(r.Ma2Text.Contains("SLL") || r.Ma2Text.Contains("SLR"),
            "Expected a grand-slide token (SLL/SLR) in the ma2 output.");
    }

    [Fact]
    public void HoldAndSlideTokensAppear()
    {
        var conv = new MaiLibConverter();
        var r = conv.Convert(Maidata("(120){4}1h[4:1],2,1-5[8:1],"), simaiIndex: 5);
        Assert.Contains("NMHLD", r.Ma2Text);
        Assert.True(r.Ma2Text.Contains("NMSI_") || r.Ma2Text.Contains("SI_"),
            "Expected a straight-slide token.");
        Assert.True(r.NoteCount > 0);
    }

    [Fact]
    public void V103HeaderWhenRequested()
    {
        var conv = new MaiLibConverter();
        var r = conv.Convert(Maidata("(120){4}1,2,3,4,"), simaiIndex: 5, version: Ma2FormatVersion.V103);
        Assert.Contains("1.03.00", r.Ma2Text);
    }

    [Fact]
    public void MissingDifficultyThrows()
    {
        var conv = new MaiLibConverter();
        var ex = Assert.Throws<ChartConversionException>(() => conv.Convert(Maidata("(120){4}1,2,3,4,"), simaiIndex: 3));
        Assert.Contains("inote_3", ex.Message);
    }

    [Fact]
    public void StripsCommentsWithoutCrashing()
    {
        var conv = new MaiLibConverter();
        var md = "&wholebpm=120\n&inote_5=\n(120){4}1,2,|| this is a comment\n3,4,\nE\n";
        var r = conv.Convert(md, simaiIndex: 5);
        Assert.Equal(4, r.NoteCount);
        Assert.Contains(r.Warnings, w => w.Contains("comment"));
    }

    [Fact]
    public void ConnectingSlide_WithDecimalBeatDuration_Converts()
    {
        // Utage/joke charts use fractional beat counts like [10:0.01]. The connecting-slide splitter
        // previously did int.Parse on the beat count and threw. It must now convert.
        var conv = new MaiLibConverter();
        var r = conv.Convert(Maidata("(120){8}1p4>3q6>5p8<7v2<1[10:0.01]b,"), simaiIndex: 5);
        Assert.True(r.NoteCount > 0, "Decimal-duration connecting slide should produce notes.");
    }

    [Fact]
    public void SubTickSlideDuration_DoesNotCollapseToZero()
    {
        // A positive but sub-tick slide duration used to round to 0 ticks and trip SlideGroup's guard.
        var conv = new MaiLibConverter();
        var r = conv.Convert(Maidata("(120){8}1-5[100:0.01],"), simaiIndex: 5);
        Assert.True(r.NoteCount > 0, "A tiny-but-positive slide duration must still convert.");
    }

    [Fact]
    public void OmittedWifiEndKey_Converts()
    {
        // A wifi slide with the end key omitted ("1w[2##1]") — maimai wifi always spans to the opposite
        // lane, so the omitted end key defaults there instead of crashing.
        var conv = new MaiLibConverter();
        var r = conv.Convert(Maidata("(120){4}1w[2##1],"), simaiIndex: 5);
        Assert.True(r.Ma2Text.Contains("SF_"), "Expected a wifi (SF_) slide in the ma2 output.");
    }

    [Fact]
    public void TouchZoneSlide_ReportedAsUnsupported_NotRawCrash()
    {
        // Sliding between touch sensors (A/B/C/D/E) is an AstroDX-only effect with no ma2 equivalent.
        // It must surface as a clear, flagged reason — not a raw parser stack trace.
        var conv = new MaiLibConverter();
        var ex = Assert.Throws<ChartConversionException>(
            () => conv.Convert(Maidata("(120){4}E6-D6[8:1],"), simaiIndex: 5));
        Assert.True(ex.Unsupported, "Touch-zone slide should be flagged Unsupported.");
        Assert.Contains("touch", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
