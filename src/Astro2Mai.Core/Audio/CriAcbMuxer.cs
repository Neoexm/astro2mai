using System.Security.Cryptography;
using Astro2Mai.Core.Abstractions;

namespace Astro2Mai.Core.Audio;

/// <summary>Parsed CRI AFS2 (AWB) header info.</summary>
internal sealed class Afs2Info
{
    public byte Version;
    public byte OffsetSize;      // 2 or 4
    public ushort Subkey;
    public int Count;
    public ushort Alignment;
    public int IdTableOffset;
    public int OffsetTableOffset;
    public int HeaderTableEnd;   // end of the offset table (unaligned)
    public long[] Offsets = Array.Empty<long>(); // count+1 entries
    public ushort[] Ids = Array.Empty<ushort>();
    public int FirstPayloadStart; // aligned start of stream 0

    public static Afs2Info Parse(byte[] awb)
    {
        if (awb.Length < 16 || awb[0] != (byte)'A' || awb[1] != (byte)'F' || awb[2] != (byte)'S' || awb[3] != (byte)'2')
            throw new InvalidDataException("AWB is not an AFS2 archive.");

        var i = new Afs2Info
        {
            Version = awb[4],
            OffsetSize = awb[5],
            Subkey = BitConverter.ToUInt16(awb, 6),
            Count = BitConverter.ToInt32(awb, 8),
            Alignment = BitConverter.ToUInt16(awb, 12),
        };
        i.IdTableOffset = 0x10;
        i.OffsetTableOffset = i.IdTableOffset + 2 * i.Count;
        i.Ids = new ushort[i.Count];
        for (int k = 0; k < i.Count; k++) i.Ids[k] = BitConverter.ToUInt16(awb, i.IdTableOffset + 2 * k);
        i.Offsets = new long[i.Count + 1];
        for (int k = 0; k <= i.Count; k++)
            i.Offsets[k] = i.OffsetSize == 4
                ? BitConverter.ToUInt32(awb, i.OffsetTableOffset + 4 * k)
                : BitConverter.ToUInt16(awb, i.OffsetTableOffset + 2 * k);
        i.HeaderTableEnd = i.OffsetTableOffset + i.OffsetSize * (i.Count + 1);
        i.FirstPayloadStart = Align((int)i.Offsets[0], i.Alignment);
        return i;
    }

    public static int Align(int x, int a) => a > 1 ? (x + a - 1) / a * a : x;
}

/// <summary>
/// Builds a working maimai <c>music%06d.acb</c>/<c>.awb</c> by cloning a single-stream donor and
/// swapping in our song's HCA. maimai audio is always a single stream (verified across the corpus),
/// so the ACB table structure is preserved byte-for-byte and only two fixed-size values change:
/// the embedded AFS2 header's total-size offset and the StreamAwbHash (MD5). Cross-platform.
/// </summary>
public sealed class CriAcbMuxer : IAcbMuxer
{
    private readonly ILog _log;
    public CriAcbMuxer(ILog? log = null) => _log = log ?? new ConsoleLog(false);

    public string BackendName => "CRI in-place (single-stream)";

    public void Build(AcbMuxRequest req)
    {
        byte[] donorAcb = File.ReadAllBytes(req.DonorAcbPath);
        byte[] donorAwb = File.ReadAllBytes(req.DonorAwbPath);
        var info = Afs2Info.Parse(donorAwb);

        if (info.Count != 1)
            throw new InvalidOperationException(
                $"Donor '{Path.GetFileName(req.DonorAwbPath)}' has {info.Count} streams; the single-stream muxer needs a 1-stream donor (all maimai song donors are single-stream).");

        byte[] newAwb = BuildSingleStreamAwb(donorAwb, info, req.SongHca);
        byte[] newAcb = PatchAcb(donorAcb, donorAwb, newAwb, info);
        PatchAudioMetadata(newAcb, req);

        File.WriteAllBytes(req.OutAwbPath, newAwb);
        File.WriteAllBytes(req.OutAcbPath, newAcb);
        _log.Info($"muxed {Path.GetFileName(req.OutAcbPath)} (+.awb) from donor {Path.GetFileNameWithoutExtension(req.DonorAcbPath)}");
    }

    /// <summary>Clones the donor's AFS2 header (same size), rewrites the total-size offset, appends our HCA.</summary>
    internal static byte[] BuildSingleStreamAwb(byte[] donorAwb, Afs2Info info, byte[] songHca)
    {
        int headerLen = info.FirstPayloadStart;             // header + padding to alignment
        long newTotal = headerLen + (long)songHca.Length;

        var awb = new byte[newTotal];
        Array.Copy(donorAwb, 0, awb, 0, headerLen);         // preserve magic/info/count/align/ids/offset[0]/padding

        // offset[1] (total file size) lives at offsetTableOffset + offsetSize*1
        int off1Pos = info.OffsetTableOffset + info.OffsetSize * 1;
        if (info.OffsetSize == 4) BitConverter.GetBytes((uint)newTotal).CopyTo(awb, off1Pos);
        else BitConverter.GetBytes((ushort)newTotal).CopyTo(awb, off1Pos);

        Array.Copy(songHca, 0, awb, headerLen, songHca.Length);
        return awb;
    }

    /// <summary>Patches the donor ACB's embedded AFS2 header and StreamAwbHash to match the new AWB.</summary>
    internal byte[] PatchAcb(byte[] donorAcb, byte[] donorAwb, byte[] newAwb, Afs2Info info)
    {
        var acb = (byte[])donorAcb.Clone();
        int headerLen = info.FirstPayloadStart;

        // 1) Embedded StreamAwbAfs2Header: find the donor AWB's header bytes verbatim inside the ACB.
        var donorHeader = donorAwb.AsSpan(0, headerLen).ToArray();
        int hp = IndexOf(acb, donorHeader, 0);
        if (hp < 0)
        {
            // fall back to the unpadded header table
            donorHeader = donorAwb.AsSpan(0, info.HeaderTableEnd).ToArray();
            headerLen = info.HeaderTableEnd;
            hp = IndexOf(acb, donorHeader, 0);
        }
        if (hp < 0)
            throw new InvalidDataException("Could not locate the embedded AFS2 header (StreamAwbAfs2Header) in the donor ACB.");
        Array.Copy(newAwb, 0, acb, hp, headerLen);

        // 2) StreamAwbHash: replace the donor AWB's MD5 with the new AWB's MD5.
        byte[] donorMd5 = MD5.HashData(donorAwb);
        int mp = IndexOf(acb, donorMd5, 0);
        if (mp >= 0) Array.Copy(MD5.HashData(newAwb), 0, acb, mp, 16);
        else _log.Warn("StreamAwbHash (donor MD5) not found in ACB — leaving as-is (game may or may not validate it).");

        return acb;
    }

    /// <summary>
    /// Corrects the cloned donor's audio metadata to match the new song: WaveformTable
    /// (NumSamples/SamplingRate/NumChannels) and CueTable[0].Length. In-place, fixed-size patches.
    /// </summary>
    private void PatchAudioMetadata(byte[] acb, AcbMuxRequest req)
    {
        if (req.SongSampleCount <= 0) return;
        try
        {
            var top = CriUtf.Parse(acb, 0);
            if (CriUtf.DataBlob(acb, top, "WaveformTable") is { } wf)
            {
                var wt = CriUtf.Parse(acb, wf.off);
                CriUtf.PatchField(acb, wt, "NumSamples", 0, req.SongSampleCount);
                if (req.SongSampleRate > 0) CriUtf.PatchField(acb, wt, "SamplingRate", 0, req.SongSampleRate);
                if (req.SongChannels > 0) CriUtf.PatchField(acb, wt, "NumChannels", 0, req.SongChannels);
            }
            if (req.SongLengthMs > 0 && CriUtf.DataBlob(acb, top, "CueTable") is { } cue)
            {
                var ct = CriUtf.Parse(acb, cue.off);
                CriUtf.PatchField(acb, ct, "Length", 0, req.SongLengthMs);
            }
        }
        catch (Exception ex)
        {
            _log.Warn($"Audio metadata patch skipped ({ex.Message}); full song still plays from the HCA.");
        }
    }

    private static int IndexOf(byte[] haystack, byte[] needle, int start)
    {
        for (int i = start; i <= haystack.Length - needle.Length; i++)
        {
            int j = 0;
            while (j < needle.Length && haystack[i + j] == needle[j]) j++;
            if (j == needle.Length) return i;
        }
        return -1;
    }
}
