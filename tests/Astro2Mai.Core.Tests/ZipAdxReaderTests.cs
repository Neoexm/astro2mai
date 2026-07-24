using System.IO.Compression;
using System.Text;
using Astro2Mai.Core.Adx;
using Astro2Mai.Core.Model;
using Xunit;

namespace Astro2Mai.Core.Tests;

public class ZipAdxReaderTests : IDisposable
{
    private readonly List<string> _temp = new();

    private string MakeAdx(string songFolder, bool bom = false)
    {
        string zip = Path.Combine(Path.GetTempPath(), "a2m_test_" + Guid.NewGuid().ToString("N")[..8] + ".adx");
        _temp.Add(zip);
        using var fs = File.Create(zip);
        using var ar = new ZipArchive(fs, ZipArchiveMode.Create);

        void Add(string name, byte[] data)
        {
            var e = ar.CreateEntry($"{songFolder}/{name}");
            using var s = e.Open();
            s.Write(data);
        }

        var maidata = "&title=Test Song\n&artist=Nobody\n&wholebpm=120\n&cabinet=SD\n&lv_5=13+\n&inote_5=\n(120){1},1,2,3,\nE\n";
        var bytes = bom
            ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(maidata)).ToArray()
            : Encoding.UTF8.GetBytes(maidata);
        Add("maidata.txt", bytes);
        Add("track.mp3", new byte[2048]);
        Add("bg.jpg", new byte[1024]);
        Add("pv.mp4", new byte[4096]);
        return zip;
    }

    [Fact]
    public void ReadsAsciiPackage()
    {
        var adx = MakeAdx("Test Song");
        var pkg = new ZipAdxReader().Read(adx);
        _temp.Add(pkg.WorkingDirectory);

        Assert.Equal("zip", pkg.ContainerFormat);
        Assert.Equal(1, pkg.SongCount);
        Assert.NotNull(pkg.Audio);
        Assert.NotNull(pkg.Jacket);
        Assert.NotNull(pkg.Movie);
        Assert.Equal(".mp3", pkg.Audio!.Extension);
        Assert.Contains("Test Song", pkg.MaidataText);
    }

    [Fact]
    public void HandlesUnicodeAndBangFolderNames()
    {
        var adx = MakeAdx("あ・え・お!!", bom: true);
        var pkg = new ZipAdxReader().Read(adx);
        _temp.Add(pkg.WorkingDirectory);

        Assert.Equal("UTF-8 (BOM)", pkg.MaidataEncoding);
        Assert.Contains("あ・え・お", pkg.SongFolderName);
        Assert.NotNull(pkg.Audio);
    }

    [Fact]
    public void RejectsNonZip()
    {
        string fake = Path.Combine(Path.GetTempPath(), "fake_" + Guid.NewGuid().ToString("N")[..8] + ".adx");
        _temp.Add(fake);
        File.WriteAllText(fake, "not a zip file");
        Assert.Throws<InvalidDataException>(() => new ZipAdxReader().Read(fake));
    }

    public void Dispose()
    {
        foreach (var p in _temp)
        {
            try
            {
                if (Directory.Exists(p)) Directory.Delete(p, true);
                else if (File.Exists(p)) File.Delete(p);
            }
            catch { /* best effort */ }
        }
    }
}
