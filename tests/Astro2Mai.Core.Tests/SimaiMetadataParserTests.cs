using Astro2Mai.Core.Model;
using Astro2Mai.Core.Simai;
using Xunit;

namespace Astro2Mai.Core.Tests;

public class SimaiMetadataParserTests
{
    private const string Sample = """
        &title=あ・え・い・う・え・お・あお!!
        &wholebpm=145
        &artist=劇団ひととせ
        &des=玉子豆腐
        &shortid=669
        &genre=POPSアニメ
        &cabinet=SD
        &version=maimai MiLK

        &lv_2=4
        &des_2=-

        &lv_3=8
        &des_3=-

        &lv_4=10+
        &des_4=rioN

        &lv_5=12+
        &des_5=玉子豆腐

        &des_6=

        &inote_2=
        (145){1},
        1,2,3,
        E

        &inote_3=
        (145){1},
        4,5,6,
        E

        &inote_4=
        (145){1},
        1h[2:1],
        E

        &inote_5=
        (145){1},
        3V14[4:1],
        E
        """;

    [Fact]
    public void ParsesHeaderFields()
    {
        var m = SimaiMetadataParser.Parse(Sample);
        Assert.Equal("あ・え・い・う・え・お・あお!!", m.Title);
        Assert.Equal("玉子豆腐", m.Designer);
        Assert.Equal("POPSアニメ", m.Genre);
        Assert.Equal("SD", m.Cabinet);
        Assert.Equal("maimai MiLK", m.SourceVersion);
        Assert.Equal(145.0, m.WholeBpm);
        Assert.Equal(0.0, m.FirstOffsetSeconds);
    }

    [Fact]
    public void DetectsFourPlayableDifficulties()
    {
        var m = SimaiMetadataParser.Parse(Sample);
        var playable = m.PlayableDifficulties.ToList();
        Assert.Equal(4, playable.Count);
        Assert.Equal(
            new[] { MaimaiDifficulty.Basic, MaimaiDifficulty.Advanced, MaimaiDifficulty.Expert, MaimaiDifficulty.Master },
            playable.Select(d => d.Slot!.Value).ToArray());
    }

    [Fact]
    public void MapsSimaiIndexToSlot()
    {
        Assert.Null(SimaiMetadataParser.SlotForSimaiIndex(1)); // Easy → no slot
        Assert.Equal(MaimaiDifficulty.Basic, SimaiMetadataParser.SlotForSimaiIndex(2));
        Assert.Equal(MaimaiDifficulty.Master, SimaiMetadataParser.SlotForSimaiIndex(5));
        Assert.Equal(MaimaiDifficulty.ReMaster, SimaiMetadataParser.SlotForSimaiIndex(6));
        Assert.Equal(MaimaiDifficulty.Utage, SimaiMetadataParser.SlotForSimaiIndex(7));
    }

    [Fact]
    public void Ma2SlotSuffixMatchesConvention()
    {
        Assert.Equal("00", MaimaiDifficulty.Basic.Slot2());
        Assert.Equal("03", MaimaiDifficulty.Master.Slot2());
        Assert.Equal("05", MaimaiDifficulty.Utage.Slot2());
    }

    [Theory]
    [InlineData("12+", 12, 7)]
    [InlineData("10", 10, 0)]
    [InlineData("13.7", 13, 7)]
    [InlineData("7", 7, 0)]
    [InlineData("", 0, 0)]
    public void ParsesLevels(string raw, int level, int dec)
    {
        var (l, d, _) = SimaiMetadataParser.ParseLevel(raw);
        Assert.Equal(level, l);
        Assert.Equal(dec, d);
    }

    [Fact]
    public void EmptyDesignerFallsBackToGlobal()
    {
        var m = SimaiMetadataParser.Parse(Sample);
        // des_2 = "-" (placeholder) → falls back to global &des
        var basic = m.Difficulties.First(d => d.SimaiIndex == 2);
        Assert.Equal("玉子豆腐", basic.Designer);
        // des_4 = rioN (explicit)
        var expert = m.Difficulties.First(d => d.SimaiIndex == 4);
        Assert.Equal("rioN", expert.Designer);
    }

    [Fact]
    public void EmptyInoteIsNotPlayable()
    {
        // &des_6 present but no &inote_6 → not counted.
        var m = SimaiMetadataParser.Parse(Sample);
        Assert.DoesNotContain(m.Difficulties, d => d.SimaiIndex == 6 && d.HasChart);
    }
}
