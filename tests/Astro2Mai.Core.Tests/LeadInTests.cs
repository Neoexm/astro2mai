using Astro2Mai.Core.Audio;
using Astro2Mai.Core.Charts;

namespace Astro2Mai.Core.Tests;

public class Ma2ShifterTests
{
    private const string Sample =
        "VERSION\t0.00.00\t1.04.00\n" +
        "FES_MODE\t0\n" +
        "BPM_DEF\t158.000\t158.000\t158.000\t158.000\n" +
        "MET_DEF\t4\t4\n" +
        "RESOLUTION\t384\n" +
        "CLK_DEF\t384\n" +
        "COMPATIBLE_CODE\tMA2\n" +
        "\n" +
        "BPM\t0\t0\t158\n" +
        "BPM\t4\t192\t79\n" +
        "MET\t0\t0\t4\t4\n" +
        "\n" +
        "NMTAP\t0\t0\t3\n" +
        "NMHLD\t2\t96\t4\t72\n" +
        "NMSTR\t3\t0\t5\n" +
        "NMSCR\t3\t0\t5\t96\t576\t5\n" +
        "\n" +
        "T_REC_TAP\t1\n" +
        "T_NUM_ALL\t3\n" +
        "TTM_RAT_ACV\t10000\n";

    [Fact]
    public void FirstNoteBar_FindsBarZero() => Assert.Equal(0, Ma2Shifter.FirstNoteBar(Sample));

    [Fact]
    public void FirstBpm_ReadsInitialBpm() => Assert.Equal(158, Ma2Shifter.FirstBpm(Sample), 3);

    [Fact]
    public void ShiftBars_MovesNotesAndLaterTimeline_KeepsDefsAndTotals()
    {
        string shifted = Ma2Shifter.ShiftBars(Sample, 1);

        Assert.Contains("BPM\t0\t0\t158", shifted);      // initial BPM stays at 0/0
        Assert.Contains("BPM\t5\t192\t79", shifted);     // mid-song BPM change moves +1 bar
        Assert.Contains("MET\t0\t0\t4\t4", shifted);     // initial MET stays
        Assert.Contains("NMTAP\t1\t0\t3", shifted);      // bar-0 note → bar 1
        Assert.Contains("NMHLD\t3\t96\t4\t72", shifted); // durations untouched
        Assert.Contains("NMSCR\t4\t0\t5\t96\t576\t5", shifted);
        Assert.Contains("BPM_DEF\t158.000", shifted);    // header untouched
        Assert.Contains("T_NUM_ALL\t3", shifted);        // totals untouched
        Assert.Equal(1, Ma2Shifter.FirstNoteBar(shifted));
        Assert.Equal(Sample, Ma2Shifter.ShiftBars(Sample, 0));
    }
}

public class WavLeadInTests
{
    private static string MakeWav(double seconds, short value = 1000)
    {
        string p = Path.Combine(Path.GetTempPath(), $"a2m_wav_{Guid.NewGuid():N}.wav");
        int rate = 48000, ch = 2;
        int frames = (int)(seconds * rate);
        var data = new byte[frames * ch * 2];
        for (int i = 0; i < frames * ch; i++)
            BitConverter.GetBytes(value).CopyTo(data, i * 2);
        using var w = new BinaryWriter(File.Create(p));
        w.Write("RIFF"u8); w.Write(36 + data.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)ch);
        w.Write(rate); w.Write(rate * ch * 2); w.Write((short)(ch * 2)); w.Write((short)16);
        w.Write("data"u8); w.Write(data.Length); w.Write(data);
        return p;
    }

    [Fact]
    public void Apply_PrependsSilence_AndRendersTicks()
    {
        string src = MakeWav(1.0);
        string dst = src + ".out.wav";
        try
        {
            double lead = 240.0 / 158; // one 4/4 bar at 158 BPM
            WavLeadIn.Apply(src, dst, lead, countInBpm: 158);
            var (fmt, data) = WavLeadIn.ReadPcm(dst);
            int frames = data.Length / (fmt.Channels * 2);
            Assert.Equal((int)Math.Round(lead * 48000) + 48000, frames); // lead + 1s source

            // A tick is present near t=0 (non-silent sample within the first 50 ms)...
            bool tickAtStart = false;
            for (int f = 0; f < 48000 / 20; f++)
                if (Math.Abs(BitConverter.ToInt16(data, f * fmt.Channels * 2)) > 500) { tickAtStart = true; break; }
            Assert.True(tickAtStart);

            // ...and the region between ticks (0.15s..0.25s, beat gap is 0.38s) is silent lead-in.
            int q = (int)(0.2 * 48000);
            Assert.True(Math.Abs(BitConverter.ToInt16(data, q * fmt.Channels * 2)) < 50);
        }
        finally { File.Delete(src); File.Delete(dst); }
    }

    [Fact]
    public void Apply_NoLead_NoTicks_CopiesData()
    {
        string src = MakeWav(0.5);
        string dst = src + ".out.wav";
        try
        {
            WavLeadIn.Apply(src, dst, 0, null);
            var (_, a) = WavLeadIn.ReadPcm(src);
            var (_, b) = WavLeadIn.ReadPcm(dst);
            Assert.Equal(a.Length, b.Length);
        }
        finally { File.Delete(src); File.Delete(dst); }
    }
}
