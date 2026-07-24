using Astro2Mai.Core.Audio;
using Xunit;

namespace Astro2Mai.Core.Tests;

public class HcaEncryptorTests
{
    private static byte[] SynthWav(double seconds = 0.5, int sr = 48000)
    {
        int n = (int)(sr * seconds), ch = 1, bps = 2, dataLen = n * ch * bps;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8.ToArray()); w.Write(36 + dataLen); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)ch);
        w.Write(sr); w.Write(sr * ch * bps); w.Write((short)(ch * bps)); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(dataLen);
        for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(2 * Math.PI * 440 * i / sr) * 8000));
        return ms.ToArray();
    }

    [Fact]
    public void EncryptsToType56()
    {
        var hca = new HcaEncoder().EncodeWav(SynthWav());
        Assert.Equal(0, HcaEncryptor.ReadCiphType(hca));      // VGAudio emits plaintext
        var enc = HcaEncryptor.Encrypt(hca);
        Assert.Equal(56, HcaEncryptor.ReadCiphType(enc));     // now keyed
        Assert.NotEqual(hca, enc);                            // audio bytes actually changed
        Assert.Equal(hca.Length, enc.Length);                // size-preserving (muxer patches stay valid)
    }

    [Fact]
    public void EncryptDecryptRoundTrips()
    {
        var hca = new HcaEncoder().EncodeWav(SynthWav());
        var back = HcaEncryptor.Decrypt(HcaEncryptor.Encrypt(hca));
        Assert.Equal(hca, back); // decrypt(encrypt(x)) == x, byte-for-byte
    }
}
