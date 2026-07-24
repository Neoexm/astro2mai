using VGAudio.Containers.Hca;
using VGAudio.Containers.Wave;
using VGAudio.Codecs.CriHca;

namespace Astro2Mai.Core.Audio;

/// <summary>
/// Encodes WAV to CRI HCA using VGAudio (cross-platform). The maimai HCA key is
/// 0x7F4551499DF55E68 (9170825592834449000). NOTE: upstream VGAudio does not encrypt HCA on
/// output — the key is accepted for forward-compatibility but current output is plaintext HCA,
/// which the game accepts. If in-game testing shows encryption is required, the Windows CRI
/// muxer's encoder (which supports keyed HCA) is used instead.
/// </summary>
public sealed class HcaEncoder
{
    public const ulong MaimaiHcaKey = 9170825592834449000UL; // 0x7F4551499DF55E68

    public readonly record struct WaveInfo(int SampleCount, int SampleRate, int Channels);

    public byte[] EncodeWav(byte[] wavBytes, ulong? encryptionKey = null)
        => EncodeWavWithInfo(wavBytes, encryptionKey).hca;

    public (byte[] hca, WaveInfo info) EncodeWavWithInfo(byte[] wavBytes, ulong? encryptionKey = null)
    {
        var audio = new WaveReader().Read(wavBytes);
        var fmt = audio.GetAllFormats().First();
        var cfg = new HcaConfiguration();
        if (encryptionKey is ulong k) cfg.EncryptionKey = new CriHcaKey(k);
        var hca = new HcaWriter { Configuration = cfg }.GetFile(audio);
        return (hca, new WaveInfo(fmt.SampleCount, fmt.SampleRate, fmt.ChannelCount));
    }

    public byte[] EncodeWavFile(string wavPath, ulong? encryptionKey = null)
        => EncodeWav(File.ReadAllBytes(wavPath), encryptionKey);

    public (byte[] hca, WaveInfo info) EncodeWavFileWithInfo(string wavPath, ulong? encryptionKey = null)
        => EncodeWavWithInfo(File.ReadAllBytes(wavPath), encryptionKey);

    /// <summary>True if the bytes start with a plausible HCA header ("HCA\0", possibly 0x80-masked).</summary>
    public static bool LooksLikeHca(byte[] data)
    {
        if (data.Length < 8) return false;
        static bool M(byte b, char c) => b == (byte)c || b == (byte)((byte)c | 0x80);
        return M(data[0], 'H') && M(data[1], 'C') && M(data[2], 'A');
    }
}
