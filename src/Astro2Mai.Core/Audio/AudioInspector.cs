using System.Security.Cryptography;
using System.Text;

namespace Astro2Mai.Core.Audio;

/// <summary>Read-only inspection of an ACB/AWB pair (and its first HCA stream).</summary>
public sealed class AudioInspectionReport
{
    public string AcbPath = "", AwbPath = "";
    public long AcbBytes, AwbBytes;
    public int AwbStreamCount, AwbAlignment, AwbVersion, AwbOffsetSize;
    public string AwbMd5 = "", StreamAwbHashInAcb = "";
    public int CueCount;
    public List<(int id, long length)> Cues = new();
    public int WfEncodeType = -1, WfStreaming = -1, WfChannels = -1, WfSampleRate = -1, WfSamples = -1, WfLoop = -1;
    public int FirstHcaCiph = -1;
    public string FirstHcaMagic = "";
    public List<string> Notes = new();
}

/// <summary>Dissects ACB/AWB/HCA structure for diagnostics. Never writes.</summary>
public static class AudioInspector
{
    public static AudioInspectionReport Inspect(string acbPath)
    {
        var r = new AudioInspectionReport { AcbPath = acbPath, AwbPath = Path.ChangeExtension(acbPath, ".awb") };
        byte[] acb = File.ReadAllBytes(acbPath);
        r.AcbBytes = acb.Length;

        // ACB @UTF tables
        try
        {
            var top = CriUtf.Parse(acb, 0);
            if (CriUtf.DataBlob(acb, top, "CueTable") is { } cb)
            {
                var ct = CriUtf.Parse(acb, cb.off);
                r.CueCount = ct.RowCount;
                for (int i = 0; i < ct.RowCount; i++)
                    r.Cues.Add(((int)CriUtf.ReadUInt(acb, ct, "CueId", i), CriUtf.ReadUInt(acb, ct, "Length", i)));
            }
            if (CriUtf.DataBlob(acb, top, "WaveformTable") is { } wb)
            {
                var wt = CriUtf.Parse(acb, wb.off);
                r.WfEncodeType = (int)CriUtf.ReadUInt(acb, wt, "EncodeType", 0);
                r.WfStreaming = (int)CriUtf.ReadUInt(acb, wt, "Streaming", 0);
                r.WfChannels = (int)CriUtf.ReadUInt(acb, wt, "NumChannels", 0);
                r.WfSampleRate = (int)CriUtf.ReadUInt(acb, wt, "SamplingRate", 0);
                r.WfSamples = (int)CriUtf.ReadUInt(acb, wt, "NumSamples", 0);
                r.WfLoop = (int)CriUtf.ReadUInt(acb, wt, "LoopFlag", 0);
            }
        }
        catch (Exception e) { r.Notes.Add("ACB @UTF parse: " + e.Message); }

        // AWB / AFS2
        if (File.Exists(r.AwbPath))
        {
            byte[] awb = File.ReadAllBytes(r.AwbPath);
            r.AwbBytes = awb.Length;
            r.AwbMd5 = Convert.ToHexString(MD5.HashData(awb)).ToLowerInvariant();
            if (acb.AsSpan().IndexOf(MD5.HashData(awb)) >= 0) r.StreamAwbHashInAcb = "present (matches)";
            else r.StreamAwbHashInAcb = "not found";
            try
            {
                var info = Afs2Info.Parse(awb);
                r.AwbStreamCount = info.Count;
                r.AwbAlignment = info.Alignment;
                r.AwbVersion = info.Version;
                r.AwbOffsetSize = info.OffsetSize;
                int start = info.FirstPayloadStart;
                r.FirstHcaMagic = Encoding.ASCII.GetString(new[] { (byte)(awb[start] & 0x7f), (byte)(awb[start + 1] & 0x7f), (byte)(awb[start + 2] & 0x7f) });
                r.FirstHcaCiph = ReadHcaCiph(awb, start);
            }
            catch (Exception e) { r.Notes.Add("AWB parse: " + e.Message); }
        }
        else r.Notes.Add("no sibling .awb");

        return r;
    }

    /// <summary>ciph type of an HCA whose header may be plaintext or byte|0x80 masked.</summary>
    private static int ReadHcaCiph(byte[] awb, int hcaStart)
    {
        // header size at +6,+7 (may be masked)
        int hs = (((awb[hcaStart + 6] & 0x7f) << 8) | (awb[hcaStart + 7] & 0x7f));
        var plain = "ciph"u8.ToArray();
        var masked = plain.Select(b => (byte)(b | 0x80)).ToArray();
        for (int i = hcaStart + 8; i < hcaStart + Math.Min(hs, 512); i++)
        {
            bool p = true, m = true;
            for (int j = 0; j < 4; j++) { if (awb[i + j] != plain[j]) p = false; if (awb[i + j] != masked[j]) m = false; }
            if (p) return (awb[i + 4] << 8) | awb[i + 5];
            if (m) return ((awb[i + 4] & 0x7f) << 8) | (awb[i + 5] & 0x7f);
        }
        return -1;
    }

    public static string Format(AudioInspectionReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"── {Path.GetFileName(r.AcbPath)} ({r.AcbBytes} B) + {Path.GetFileName(r.AwbPath)} ({r.AwbBytes} B)");
        sb.AppendLine($"   AWB: AFS2 v{r.AwbVersion} offsetSize={r.AwbOffsetSize} streams={r.AwbStreamCount} align={r.AwbAlignment}");
        sb.AppendLine($"   HCA[0]: magic={r.FirstHcaMagic} ciph={r.FirstHcaCiph} ({CiphName(r.FirstHcaCiph)})");
        sb.AppendLine($"   Waveform: EncodeType={r.WfEncodeType} Streaming={r.WfStreaming} ch={r.WfChannels} rate={r.WfSampleRate} samples={r.WfSamples} loop={r.WfLoop}");
        sb.AppendLine($"   Cues ({r.CueCount}): {string.Join(", ", r.Cues.Select(c => $"#{c.id} len={(c.length == 0xFFFFFFFF ? "∞" : c.length.ToString())}"))}");
        sb.AppendLine($"   StreamAwbHash: {r.StreamAwbHashInAcb}   md5(awb)={r.AwbMd5}");
        foreach (var n in r.Notes) sb.AppendLine($"   ! {n}");
        return sb.ToString();
    }

    private static string CiphName(int t) => t switch { 0 => "unencrypted", 1 => "static", 56 => "keyed(maimai)", -1 => "n/a", _ => "?" };
}
