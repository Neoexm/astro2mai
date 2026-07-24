using System.Security.Cryptography;
using Astro2Mai.Core.Audio;
using Xunit;

namespace Astro2Mai.Core.Tests;

public class CriAcbMuxerTests
{
    // Builds a minimal single-stream AFS2 (AWB) matching the real maimai layout.
    private static byte[] MakeAwb(byte[] payload)
    {
        const int align = 32, count = 1;
        int headerTableEnd = 0x10 + 2 * count + 4 * (count + 1); // 26
        int firstStart = ((headerTableEnd + align - 1) / align) * align; // 32
        long total = firstStart + payload.Length;
        var awb = new byte[total];
        awb[0] = (byte)'A'; awb[1] = (byte)'F'; awb[2] = (byte)'S'; awb[3] = (byte)'2';
        awb[4] = 2; awb[5] = 4;
        BitConverter.GetBytes((ushort)2).CopyTo(awb, 6);
        BitConverter.GetBytes((uint)count).CopyTo(awb, 8);
        BitConverter.GetBytes((ushort)align).CopyTo(awb, 12);
        BitConverter.GetBytes((ushort)0).CopyTo(awb, 14);
        BitConverter.GetBytes((ushort)0).CopyTo(awb, 0x10);      // id[0]
        BitConverter.GetBytes((uint)headerTableEnd).CopyTo(awb, 0x12); // offset[0]=26
        BitConverter.GetBytes((uint)total).CopyTo(awb, 0x16);    // offset[1]=total
        Array.Copy(payload, 0, awb, firstStart, payload.Length);
        return awb;
    }

    private static byte[] Hca(int n) { var b = new byte[n]; b[0] = 0xC8; b[1] = 0xC3; b[2] = 0xC1; b[3] = 0; return b; } // masked "HCA\0"

    [Fact]
    public void ParsesAfs2()
    {
        var awb = MakeAwb(Hca(200));
        var info = Afs2Info.Parse(awb);
        Assert.Equal(1, info.Count);
        Assert.Equal(4, info.OffsetSize);
        Assert.Equal(32, info.FirstPayloadStart);
        Assert.Equal(awb.Length, info.Offsets[1]);
    }

    [Fact]
    public void RebuildWithSameStreamIsByteIdentical()
    {
        var payload = Hca(2048);
        var awb = MakeAwb(payload);
        var info = Afs2Info.Parse(awb);
        var rebuilt = CriAcbMuxer.BuildSingleStreamAwb(awb, info, payload);
        Assert.Equal(awb, rebuilt); // round-trip
    }

    [Fact]
    public void RebuildWithLargerStreamFixesTotalOffset()
    {
        var awb = MakeAwb(Hca(1000));
        var info = Afs2Info.Parse(awb);
        var bigger = Hca(5000);
        var rebuilt = CriAcbMuxer.BuildSingleStreamAwb(awb, info, bigger);

        var info2 = Afs2Info.Parse(rebuilt);
        Assert.Equal(32 + 5000, rebuilt.Length);
        Assert.Equal(rebuilt.Length, info2.Offsets[1]);
        Assert.Equal(bigger, rebuilt[32..]);
    }

    [Fact]
    public void PatchAcbUpdatesEmbeddedHeaderAndHash()
    {
        var donorAwb = MakeAwb(Hca(3000));
        var info = Afs2Info.Parse(donorAwb);
        // Fake ACB: prefix + embedded 32-byte header + middle + donor MD5 + suffix.
        byte[] donorMd5 = MD5.HashData(donorAwb);
        var acb = new List<byte>();
        acb.AddRange(new byte[40]);
        int headerPos = acb.Count;
        acb.AddRange(donorAwb[..32]);
        acb.AddRange(new byte[16]);
        int md5Pos = acb.Count;
        acb.AddRange(donorMd5);
        acb.AddRange(new byte[8]);
        var donorAcb = acb.ToArray();

        var newAwb = CriAcbMuxer.BuildSingleStreamAwb(donorAwb, info, Hca(9000));
        var patched = new CriAcbMuxer().PatchAcb(donorAcb, donorAwb, newAwb, info);

        // Embedded header now matches the new AWB header.
        Assert.Equal(newAwb[..32], patched[headerPos..(headerPos + 32)]);
        // Hash updated to the new AWB MD5.
        Assert.Equal(MD5.HashData(newAwb), patched[md5Pos..(md5Pos + 16)]);
    }
}
