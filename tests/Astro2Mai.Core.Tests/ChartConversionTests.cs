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
}
