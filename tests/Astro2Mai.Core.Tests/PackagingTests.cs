using System.IO.Compression;
using System.Text;
using Astro2Mai.Core.Metadata;
using Astro2Mai.Core.Metadata.Serialize;
using Astro2Mai.Core.Model;
using Astro2Mai.Core.Packaging;
using Xunit;

namespace Astro2Mai.Core.Tests;

public class PackageLayoutTests
{
    [Fact]
    public void ComputesExpectedPaths()
    {
        var alloc = new MusicIdAllocation { MusicId = 7005, BaseId = 7005, Kind = ChartKind.Standard };
        var layout = new PackageLayout("/stage", "A100", alloc, 250);
        Assert.EndsWith(Path.Combine("A100", "music", "music007005", "Music.xml"), layout.MusicXmlPath);
        Assert.EndsWith(Path.Combine("A100", "music", "music007005", "007005_03.ma2"), layout.Ma2Path(3));
        Assert.EndsWith(Path.Combine("A100", "SoundData", "music007005.acb"), layout.AcbPath);
        Assert.EndsWith(Path.Combine("A100", "AssetBundleImages", "jacket", "ui_jacket_007005.png"), layout.JacketPngPath);   // AquaMai
        Assert.EndsWith(Path.Combine("A100", "AssetBundleImages", "jacket", "ui_jacket_007005.ab"), layout.JacketAbPath);     // Stock
        Assert.EndsWith(Path.Combine("A100", "MovieData", "007005.dat"), layout.StockMoviePath);                             // Stock USM
        Assert.EndsWith(Path.Combine("LocalAssets", "007005.mp4"), layout.AquaMaiMoviePath);                                 // AquaMai
        Assert.EndsWith(Path.Combine("musicgenre000250", "MusicGenre.xml"), layout.GenreXmlPath);
    }
}

public class ConverterIntegrationTests : IDisposable
{
    private readonly List<string> _temp = new();

    private string MakeAdx()
    {
        string zip = Path.Combine(Path.GetTempPath(), "a2m_pkg_" + Guid.NewGuid().ToString("N")[..8] + ".adx");
        _temp.Add(zip);
        using var fs = File.Create(zip);
        using var ar = new ZipArchive(fs, ZipArchiveMode.Create);
        void Add(string name, byte[] data) { using var s = ar.CreateEntry($"Pkg Test/{name}").Open(); s.Write(data); }
        var maidata =
            "&title=Pkg Test\n&artist=Nobody\n&wholebpm=120\n&cabinet=SD\n&genre=TEST\n" +
            "&lv_4=9\n&inote_4=\n(120){4}1,2,3,4,\nE\n" +
            "&lv_5=12+\n&inote_5=\n(120){8}1,2,3,4,5,6,7,8,\nE\n";
        Add("maidata.txt", Encoding.UTF8.GetBytes(maidata));
        Add("track.mp3", new byte[2048]);
        Add("bg.jpg", new byte[1024]);
        Add("pv.mp4", new byte[4096]);
        return zip;
    }

    [Fact]
    public void BuildsChartsAndMetadataPackage()
    {
        string outDir = Path.Combine(Path.GetTempPath(), "a2m_out_" + Guid.NewGuid().ToString("N")[..8]);
        _temp.Add(outDir);

        var res = new Astro2MaiConverter().Convert(MakeAdx(), new ConversionOptions
        {
            OutputDir = outDir,
            Mode = OutputMode.AquaMai, // exercising chart/metadata; assets off → warnings, not stock errors
            BuildAudio = false, BuildJacket = false, BuildMovie = false, // no ffmpeg needed
            OptionFolder = "A100",
        });

        // Standard (from cabinet SD), id in the default band.
        Assert.Equal(ChartKind.Standard, res.Allocation.Kind);
        Assert.InRange(res.Allocation.MusicId, 7000, 7999);

        // Two difficulties (Expert _02, Master _03).
        Assert.Equal(2, res.Difficulties.Count);
        Assert.Contains(res.Difficulties, d => d.slot == MaimaiDifficulty.Master);

        var layout = new PackageLayout(outDir, "A100", res.Allocation, res.Genre_GenreIdOrDefault());
        Assert.True(File.Exists(layout.MusicXmlPath), "Music.xml written");
        Assert.True(File.Exists(layout.Ma2Path(2)), "Expert ma2 written");
        Assert.True(File.Exists(layout.Ma2Path(3)), "Master ma2 written");
        Assert.True(File.Exists(layout.GenreXmlPath), "genre written");

        // Music.xml round-trips and matches id.
        var data = MusicXml.Deserialize(File.ReadAllText(layout.MusicXmlPath));
        Assert.Equal(res.Allocation.MusicId, data.name.id);

        // Validation passes (errors=0) even though audio/jacket/movie were skipped (warnings only).
        Assert.NotNull(res.Validation);
        Assert.True(res.Validation!.Ok, "validation should pass: " + string.Join("; ", res.Validation.Errors));
        Assert.Contains(res.Validation.Warnings, w => w.Contains("audio"));
    }

    public void Dispose()
    {
        foreach (var p in _temp)
        {
            try { if (Directory.Exists(p)) Directory.Delete(p, true); else if (File.Exists(p)) File.Delete(p); }
            catch { }
        }
    }
}

internal static class TestExtensions
{
    // The converter uses the default genre id (250) when not overridden.
    public static int Genre_GenreIdOrDefault(this ConversionResult _) => 250;
}
