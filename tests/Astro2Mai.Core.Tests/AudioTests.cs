using Astro2Mai.Core.Audio;
using Xunit;

namespace Astro2Mai.Core.Tests;

public class PreviewTimerTests
{
    [Fact]
    public void DefaultsToThirtyPercentAndTenSeconds()
    {
        var (s, l) = PreviewTimer.Resolve(null, null, songDurationSec: 100);
        Assert.Equal(30, s);
        Assert.Equal(10, l);
    }

    [Fact]
    public void ClampsWhenStartPlusLengthExceedsSong()
    {
        var (s, l) = PreviewTimer.Resolve(95, 10, songDurationSec: 100);
        Assert.Equal(90, s);   // pulled back so 90+10 == 100
        Assert.Equal(10, l);
    }

    [Fact]
    public void HonorsExplicitValues()
    {
        var (s, l) = PreviewTimer.Resolve(12.5, 8, songDurationSec: 200);
        Assert.Equal(12.5, s);
        Assert.Equal(8, l);
    }

    [Fact]
    public void UnknownDurationLeavesLengthDefault()
    {
        var (s, l) = PreviewTimer.Resolve(null, null, songDurationSec: 0);
        Assert.Equal(0, s);
        Assert.Equal(10, l);
    }
}

public class DonorLocatorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "a2m_donor_" + Guid.NewGuid().ToString("N")[..8]);

    public DonorLocatorTests() => Directory.CreateDirectory(_dir);

    private void Pair(string name, int awbBytes)
    {
        File.WriteAllBytes(Path.Combine(_dir, name + ".acb"), new byte[64]);
        File.WriteAllBytes(Path.Combine(_dir, name + ".awb"), new byte[awbBytes]);
    }

    [Fact]
    public void FindsSmallestPair()
    {
        Pair("music000001", 5000);
        Pair("music000002", 1000);
        File.WriteAllBytes(Path.Combine(_dir, "music000003.acb"), new byte[64]); // no awb → skipped

        var d = new DonorLocator().FindSmallest(_dir);
        Assert.NotNull(d);
        Assert.Equal("music000002", d!.Name);
    }

    [Fact]
    public void ForBaseIdResolves()
    {
        Pair("music001255", 2000);
        var d = new DonorLocator().ForBaseId(_dir, 1255);
        Assert.NotNull(d);
        Assert.EndsWith("music001255.acb", d!.AcbPath);
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
}

public class HcaEncoderTests
{
    private static byte[] SynthWav(double seconds = 0.5, int sr = 48000)
    {
        int n = (int)(sr * seconds);
        int bytesPerSample = 2, ch = 1, dataLen = n * ch * bytesPerSample;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8.ToArray()); w.Write(36 + dataLen); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)ch);
        w.Write(sr); w.Write(sr * ch * bytesPerSample); w.Write((short)(ch * bytesPerSample)); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(dataLen);
        for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(2 * Math.PI * 440 * i / sr) * 8000));
        return ms.ToArray();
    }

    [Fact]
    public void EncodesWavToHca()
    {
        var hca = new HcaEncoder().EncodeWav(SynthWav());
        Assert.True(hca.Length > 0);
        Assert.True(HcaEncoder.LooksLikeHca(hca), "Output should have an HCA header.");
    }

    [Fact]
    public void MaimaiKeyConstantIsCorrect()
        => Assert.Equal(0x7F4551499DF55E68UL, HcaEncoder.MaimaiHcaKey);
}

public class PassthroughMuxerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "a2m_mux_" + Guid.NewGuid().ToString("N")[..8]);
    public PassthroughMuxerTests() => Directory.CreateDirectory(_dir);

    [Fact]
    public void WritesHcaAndCopiesDonor()
    {
        string donorAcb = Path.Combine(_dir, "donor.acb");
        string donorAwb = Path.Combine(_dir, "donor.awb");
        File.WriteAllBytes(donorAcb, new byte[] { 1, 2, 3 });
        File.WriteAllBytes(donorAwb, new byte[] { 4, 5, 6 });
        string outAcb = Path.Combine(_dir, "music007000.acb");

        new PassthroughAcbMuxer().Build(new AcbMuxRequest
        {
            DonorAcbPath = donorAcb, DonorAwbPath = donorAwb,
            SongHca = new byte[] { 9, 9 }, PreviewHca = new byte[] { 8 },
            OutAcbPath = outAcb, OutAwbPath = Path.Combine(_dir, "music007000.awb"),
        });

        Assert.True(File.Exists(outAcb));
        Assert.True(File.Exists(Path.ChangeExtension(outAcb, ".song.hca")));
        Assert.True(File.Exists(Path.ChangeExtension(outAcb, ".preview.hca")));
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
}
