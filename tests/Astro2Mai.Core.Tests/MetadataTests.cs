using Astro2Mai.Core.Charts;
using Astro2Mai.Core.Metadata;
using Astro2Mai.Core.Metadata.Serialize;
using Astro2Mai.Core.Model;
using Xunit;

namespace Astro2Mai.Core.Tests;

public class MusicLevelIdTests
{
    [Theory]
    [InlineData(4, 0, 4)]
    [InlineData(7, 0, 7)]
    [InlineData(7, 7, 8)]   // 7+
    [InlineData(8, 0, 9)]
    [InlineData(8, 8, 10)]  // 8+  (matches real quiet room chart)
    [InlineData(10, 7, 14)] // 10+
    [InlineData(12, 5, 17)] // 12
    [InlineData(12, 7, 18)] // 12+
    [InlineData(15, 0, 23)]
    [InlineData(15, 9, 24)] // 15+
    [InlineData(0, 0, 0)]
    public void ComputesMusicLevelId(int level, int dec, int expected)
        => Assert.Equal(expected, MusicLevelId.Compute(level, dec));
}

public class IdAllocatorTests
{
    [Fact]
    public void AllocatesDxAndStandardInBand()
    {
        var a = new IdAllocator(new[] { 1, 2, 11078 });
        var dx = a.Allocate(ChartKind.Dx);
        Assert.Equal(17000, dx.MusicId);
        Assert.Equal(7000, dx.BaseId);

        var std = a.Allocate(ChartKind.Standard);
        Assert.Equal(7000, std.MusicId);
        Assert.Equal(7000, std.BaseId);
    }

    [Fact]
    public void AvoidsAssetBaseCollision()
    {
        // A DX song 17001 occupies asset base 7001, so a standard 7001 must be avoided too.
        var a = new IdAllocator(new[] { 17001 });
        Assert.False(a.IsFree(7001));         // shares base 7001
        Assert.False(a.IsFree(17001));        // exact
        Assert.True(a.IsFree(7000));
        var std = a.Allocate(ChartKind.Standard);
        Assert.NotEqual(7001, std.MusicId);   // skipped
    }

    [Fact]
    public void ThrowsWhenBandExhausted()
    {
        var a = new IdAllocator(new[] { 17001 });
        Assert.Throws<InvalidOperationException>(() => a.Allocate(ChartKind.Standard, 7001, 7001));
    }
}

public class GenreManagerTests
{
    [Fact]
    public void BuildsGenreXml()
    {
        var xml = new GenreManager().BuildGenreXml(new CustomGenreOptions());
        Assert.Contains("<dataName>musicgenre000250</dataName>", xml);
        Assert.Contains("<id>250</id>", xml);
        Assert.Contains("Custom", xml);
        Assert.Contains("UI_CMN_TabTitle_All", xml);
    }

    [Fact]
    public void MergeSortPreservesExistingAndIsIdempotent()
    {
        var existing = GenreXml.SerializeSort(new SerializeSortData
        {
            dataName = "musicGenre",
            SortList = { new StringID(101, "POPSアニメ"), new StringID(105, "maimai") },
        });
        var mgr = new GenreManager();
        var once = mgr.MergeSort(new CustomGenreOptions(), existing);
        var twice = mgr.MergeSort(new CustomGenreOptions(), once);

        var parsed = GenreXml.DeserializeSort(twice);
        Assert.Equal(3, parsed.SortList.Count);                 // 2 existing + 1 custom, no dupes
        Assert.Contains(parsed.SortList, s => s.id == 101);
        Assert.Contains(parsed.SortList, s => s.id == 250);
    }

    [Fact]
    public void MergeSortFromNullCreatesFresh()
    {
        var xml = new GenreManager().MergeSort(new CustomGenreOptions(), null);
        var parsed = GenreXml.DeserializeSort(xml);
        Assert.Equal("musicGenre", parsed.dataName);
        Assert.Single(parsed.SortList);
        Assert.Equal(250, parsed.SortList[0].id);
    }
}

public class MusicXmlBuilderTests
{
    private static (SimaiDifficulty, ChartConversionResult) Ch(MaimaiDifficulty slot, int idx, int lv, int dec, int notes, string des) =>
        (new SimaiDifficulty { SimaiIndex = idx, Slot = slot, Level = lv, LevelDecimal = dec, Designer = des, HasChart = true },
         new ChartConversionResult { SimaiIndex = idx, NoteCount = notes });

    [Fact]
    public void BuildsCompleteMusicXml()
    {
        var meta = new SimaiMetadata { Title = "テスト", Artist = "作者", WholeBpm = 145.0 };
        var alloc = new MusicIdAllocation { MusicId = 17000, BaseId = 7000, Kind = ChartKind.Dx };
        var charts = new[]
        {
            Ch(MaimaiDifficulty.Basic, 2, 4, 0, 138, "玉子豆腐"),
            Ch(MaimaiDifficulty.Advanced, 3, 8, 0, 263, "-"),
            Ch(MaimaiDifficulty.Expert, 4, 10, 7, 370, "rioN"),
            Ch(MaimaiDifficulty.Master, 5, 12, 7, 540, "玉子豆腐"),
        };

        var data = MusicXmlBuilder.Build(meta, alloc, charts);

        Assert.Equal("music017000", data.dataName);
        Assert.Equal(17000, data.name.id);
        Assert.Equal("テスト", data.name.str);
        Assert.Equal(145, data.bpm);
        Assert.Equal(7000, data.cueName.id);   // asset base id
        Assert.Equal(7000, data.movieName.id);
        Assert.Equal(6, data.notesData.Count);

        var master = data.notesData[3];
        Assert.True(master.isEnable);
        Assert.Equal("017000_03.ma2", master.file.path);
        Assert.Equal(540, master.maxNotes);
        Assert.Equal(18, master.musicLevelID);  // 12+

        Assert.False(data.notesData[4].isEnable); // Re:Master absent
        Assert.Equal(0, data.notesData[4].maxNotes);

        // Round-trips through the game's serializer format.
        string xml = MusicXml.Serialize(data);
        Assert.Contains("<dataName>music017000</dataName>", xml);
        Assert.Equal(17000, MusicXml.Deserialize(xml).name.id);
    }
}
