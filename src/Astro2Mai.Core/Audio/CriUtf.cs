namespace Astro2Mai.Core.Audio;

/// <summary>
/// Minimal reader/patcher for CRI <c>@UTF</c> tables (big-endian) as used inside an ACB. Supports
/// locating nested table blobs and patching fixed-size fields in place — enough to correct a cloned
/// donor's WaveformTable/CueTable to match new audio, without rebuilding the table.
/// </summary>
internal static class CriUtf
{
    public sealed class Column
    {
        public string Name = "";
        public int Type;      // 0=u8,1=s8,2=u16,3=s16,4=u32,5=s32,6=u64,8=float,9=double,0xA=string,0xB=data
        public int Storage;   // 0x10=zero, 0x30=constant, 0x50=per-row
        public int ConstPos = -1;
        public int RowOffset = -1;
    }

    public sealed class Table
    {
        public int Base;
        public int RowsOffset, StringsOffset, DataOffset, RowWidth, RowCount;
        public List<Column> Columns = new();
    }

    private static ushort U16(byte[] d, int o) => (ushort)((d[o] << 8) | d[o + 1]);
    private static uint U32(byte[] d, int o) => (uint)((d[o] << 24) | (d[o + 1] << 16) | (d[o + 2] << 8) | d[o + 3]);

    private static int TypeSize(int t) => t switch
    {
        0 or 1 => 1, 2 or 3 => 2, 4 or 5 or 8 => 4, 6 or 9 => 8, 0xA => 4, 0xB => 8, _ => 4,
    };

    public static bool IsUtf(byte[] d, int b) => b + 4 <= d.Length && d[b] == '@' && d[b + 1] == 'U' && d[b + 2] == 'T' && d[b + 3] == 'F';

    public static Table Parse(byte[] d, int b)
    {
        if (!IsUtf(d, b)) throw new InvalidDataException("Not an @UTF table.");
        int strOff = (int)U32(d, b + 0x0C) + b + 8;
        var t = new Table
        {
            Base = b,
            RowsOffset = U16(d, b + 0x0A) + b + 8,
            StringsOffset = strOff,
            DataOffset = (int)U32(d, b + 0x10) + b + 8,
            RowWidth = U16(d, b + 0x1A),
            RowCount = (int)U32(d, b + 0x1C),
        };
        int ncols = U16(d, b + 0x18);
        int p = b + 0x20, rowPos = 0;

        string CStr(int o)
        {
            int e = Array.IndexOf(d, (byte)0, strOff + o);
            return System.Text.Encoding.UTF8.GetString(d, strOff + o, e - (strOff + o));
        }

        for (int i = 0; i < ncols; i++)
        {
            byte flags = d[p++];
            int typ = flags & 0x0F, storage = flags & 0xF0;
            int nameOff = (int)U32(d, p); p += 4;
            var c = new Column { Name = CStr(nameOff), Type = typ, Storage = storage };
            if (storage == 0x30) { c.ConstPos = p; p += TypeSize(typ); }
            else if (storage == 0x50) { c.RowOffset = rowPos; rowPos += TypeSize(typ); }
            t.Columns.Add(c);
        }
        return t;
    }

    /// <summary>Absolute (offset,size) of a nested table stored in a data (0xB) column.</summary>
    public static (int off, int size)? DataBlob(byte[] d, Table t, string col, int row = 0)
    {
        var c = t.Columns.Find(x => x.Name == col);
        if (c is null || c.Type != 0xB) return null;
        int fieldOff = c.Storage == 0x30 ? c.ConstPos
                     : c.Storage == 0x50 ? t.RowsOffset + row * t.RowWidth + c.RowOffset
                     : -1;
        if (fieldOff < 0) return null;
        return (t.DataOffset + (int)U32(d, fieldOff), (int)U32(d, fieldOff + 4));
    }

    /// <summary>Absolute byte offset of a scalar field, or -1. Sets <paramref name="type"/>.</summary>
    public static int FieldOffset(byte[] d, Table t, string col, int row, out int type)
    {
        var c = t.Columns.Find(x => x.Name == col);
        type = c?.Type ?? -1;
        if (c is null) return -1;
        return c.Storage == 0x30 ? c.ConstPos
             : c.Storage == 0x50 ? t.RowsOffset + row * t.RowWidth + c.RowOffset
             : -1; // zero-storage: nothing to patch
    }

    /// <summary>Reads a scalar field as a long (big-endian). Returns -1 if the column is absent.</summary>
    public static long ReadUInt(byte[] d, Table t, string col, int row)
    {
        var c = t.Columns.Find(x => x.Name == col);
        if (c is null) return -1;
        int off = c.Storage == 0x30 ? c.ConstPos
                : c.Storage == 0x50 ? t.RowsOffset + row * t.RowWidth + c.RowOffset
                : -1;
        if (off < 0) return 0; // zero-storage ⇒ value 0
        return c.Type switch
        {
            0 => d[off],
            1 => (sbyte)d[off],
            2 => U16(d, off),
            3 => (short)U16(d, off),
            4 => U32(d, off),
            5 => (int)U32(d, off),
            6 => ((long)U32(d, off) << 32) | U32(d, off + 4),
            _ => -1,
        };
    }

    /// <summary>Patches a scalar field (big-endian) in place. Returns false if not patchable.</summary>
    public static bool PatchField(byte[] d, Table t, string col, int row, long value)
    {
        int off = FieldOffset(d, t, col, row, out int type);
        if (off < 0) return false;
        switch (type)
        {
            case 0: case 1: d[off] = (byte)value; return true;
            case 2: case 3: d[off] = (byte)(value >> 8); d[off + 1] = (byte)value; return true;
            case 4: case 5:
                d[off] = (byte)(value >> 24); d[off + 1] = (byte)(value >> 16);
                d[off + 2] = (byte)(value >> 8); d[off + 3] = (byte)value; return true;
            default: return false;
        }
    }
}
