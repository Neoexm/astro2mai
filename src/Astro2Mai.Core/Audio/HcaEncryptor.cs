namespace Astro2Mai.Core.Audio;

/// <summary>
/// Applies CRI HCA "type 56" keyed encryption to an already-encoded (plaintext, ciph=0) HCA stream,
/// so the output matches the format official maimai streams use. The algorithm (key → 256-byte
/// substitution table, per-frame byte substitution excluding the trailing CRC16, header ciph=56) is
/// the standard type-56 cipher (cross-checked against vgmstream clHca and VGAudio CriHcaEncryption).
///
/// This is needed because the VGAudio NuGet build emits only plaintext HCA; official SDEZ 1.66 HCA
/// streams are encrypted (ciph type 56). Encrypting here is cross-platform and requires no extra tool.
/// NOTE: matches the official on-disk format; final confirmation that the game decodes it is an
/// in-game test (runtime-unverified until then).
/// </summary>
public static class HcaEncryptor
{
    public const ulong MaimaiKey = 9170825592834449000UL; // 0x7F4551499DF55E68

    /// <summary>Encrypts an unencrypted HCA in place-copy; returns a new keyed (ciph=56) HCA.</summary>
    public static byte[] Encrypt(byte[] hca, ulong key = MaimaiKey) => Crypt(hca, key, encrypt: true);

    /// <summary>Inverse of <see cref="Encrypt"/> (for round-trip tests): returns a plaintext (ciph=0) HCA.</summary>
    public static byte[] Decrypt(byte[] hca, ulong key = MaimaiKey) => Crypt(hca, key, encrypt: false);

    private static byte[] Crypt(byte[] input, ulong key, bool encrypt)
    {
        var data = (byte[])input.Clone();
        if (!(data.Length > 8 && data[0] == 'H' && data[1] == 'C' && data[2] == 'A'))
            throw new InvalidDataException("Not a plaintext HCA header (expected 'HCA'). VGAudio output is plaintext.");

        int headerSize = (data[6] << 8) | data[7];              // dataOffset (BE u16)
        int compIdx = IndexOf(data, "comp"u8, 8, headerSize);
        int fmtIdx = IndexOf(data, "fmt\0"u8, 8, headerSize);
        int ciphIdx = IndexOf(data, "ciph"u8, 8, headerSize);
        if (compIdx < 0 || fmtIdx < 0)
            throw new InvalidDataException("HCA header missing 'comp'/'fmt' chunks.");

        int frameSize = (data[compIdx + 4] << 8) | data[compIdx + 5];
        int frameCount = (data[fmtIdx + 8] << 24) | (data[fmtIdx + 9] << 16) | (data[fmtIdx + 10] << 8) | data[fmtIdx + 11];
        if (frameSize <= 2 || frameCount <= 0 || headerSize + (long)frameCount * frameSize > data.Length)
            throw new InvalidDataException($"HCA frame geometry invalid (frameSize={frameSize}, frameCount={frameCount}).");

        byte[] table = encrypt ? EncryptionTable(key) : DecryptionTable(key);

        // Substitute each frame's audio bytes (all but the trailing 2-byte CRC) and recompute the CRC.
        for (int f = 0; f < frameCount; f++)
        {
            int start = headerSize + f * frameSize;
            int end = start + frameSize - 2;
            for (int b = start; b < end; b++) data[b] = table[data[b]];
            ushort crc = Crc16(data, start, frameSize - 2);
            data[end] = (byte)(crc >> 8);
            data[end + 1] = (byte)crc;
        }

        // Update the ciph chunk (56 when encrypting, 0 when decrypting) and fix the header CRC.
        if (ciphIdx >= 0)
        {
            ushort ciph = (ushort)(encrypt ? 56 : 0);
            data[ciphIdx + 4] = (byte)(ciph >> 8);
            data[ciphIdx + 5] = (byte)ciph;
        }
        ushort hcrc = Crc16(data, 0, headerSize - 2);
        data[headerSize - 2] = (byte)(hcrc >> 8);
        data[headerSize - 1] = (byte)hcrc;
        return data;
    }

    /// <summary>Reads the ciph chunk value (0=none, 1=static, 56=keyed), or -1 if absent.</summary>
    public static int ReadCiphType(byte[] hca)
    {
        if (hca.Length < 8) return -1;
        int headerSize = (hca[6] << 8) | hca[7];
        int idx = IndexOf(hca, "ciph"u8, 8, Math.Min(headerSize, hca.Length));
        return idx < 0 ? -1 : (hca[idx + 4] << 8) | hca[idx + 5];
    }

    // ── type-56 cipher table (key → 256-byte substitution) ───────────────────
    private static byte[] RowGen(byte key)
    {
        int mul = ((key & 1) << 3) | 5;
        int add = (key & 0xE) | 1;
        key >>= 4;
        var r = new byte[16];
        for (int i = 0; i < 16; i++) { key = (byte)((key * mul + add) & 0xF); r[i] = key; }
        return r;
    }

    private static byte[] DecryptionTable(ulong keyCode)
    {
        byte[] kc = BitConverter.GetBytes(keyCode - 1); // little-endian; kc[0..6] used
        byte[] seed =
        {
            kc[1], (byte)(kc[6] ^ kc[1]), (byte)(kc[2] ^ kc[3]), kc[2],
            (byte)(kc[1] ^ kc[2]), (byte)(kc[3] ^ kc[4]), kc[3], (byte)(kc[2] ^ kc[3]),
            (byte)(kc[4] ^ kc[5]), kc[4], (byte)(kc[3] ^ kc[4]), (byte)(kc[5] ^ kc[6]),
            kc[5], (byte)(kc[4] ^ kc[5]), (byte)(kc[6] ^ kc[1]), kc[6],
        };
        byte[] baseRow = RowGen(kc[0]);
        var t = new byte[256];
        for (int r = 0; r < 16; r++)
        {
            byte[] col = RowGen(seed[r]);
            for (int c = 0; c < 16; c++) t[16 * r + c] = (byte)((baseRow[r] << 4) | col[c]);
        }
        // Shuffle: walk +17 mod 256, skip 0x00/0xFF, fill 1..254; endpoints fixed.
        var outp = new byte[256];
        int x = 0, pos = 1;
        for (int i = 0; i < 256; i++)
        {
            x = (x + 17) & 0xFF;
            if (t[x] != 0 && t[x] != 0xFF) outp[pos++] = t[x];
        }
        outp[0] = 0x00;
        outp[0xFF] = 0xFF;
        return outp; // ciphertext → plaintext
    }

    private static byte[] EncryptionTable(ulong keyCode)
    {
        var dec = DecryptionTable(keyCode);
        var enc = new byte[256];
        for (int i = 0; i < 256; i++) enc[dec[i]] = (byte)i; // inverse
        return enc;
    }

    // HCA CRC-16 (poly 0x8005, init 0, non-reflected).
    private static ushort Crc16(byte[] data, int offset, int length)
    {
        int crc = 0;
        for (int i = 0; i < length; i++)
        {
            crc ^= data[offset + i] << 8;
            for (int b = 0; b < 8; b++)
                crc = (crc & 0x8000) != 0 ? ((crc << 1) ^ 0x8005) & 0xFFFF : (crc << 1) & 0xFFFF;
        }
        return (ushort)crc;
    }

    private static int IndexOf(byte[] hay, ReadOnlySpan<byte> needle, int start, int end)
    {
        end = Math.Min(end, hay.Length - needle.Length + 1);
        for (int i = start; i < end; i++)
        {
            int j = 0;
            while (j < needle.Length && hay[i + j] == needle[j]) j++;
            if (j == needle.Length) return i;
        }
        return -1;
    }
}
