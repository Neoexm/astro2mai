using Astro2Mai.Core.Metadata.Serialize;

namespace Astro2Mai.Core.Metadata;

public enum ChartKind { Standard, Dx }

/// <summary>A collision-safe id allocation for a new custom song.</summary>
public sealed class MusicIdAllocation
{
    /// <summary>Full song id written to Music.xml name.id (e.g. 17001 for a DX song).</summary>
    public int MusicId { get; init; }
    /// <summary>Asset base id = MusicId % 10000 for DX/utage, else MusicId. Used for acb/awb/jacket/movie.</summary>
    public int BaseId { get; init; }
    public ChartKind Kind { get; init; }
    /// <summary>Zero-padded 6-digit forms.</summary>
    public string MusicId6 => MusicId.ToString("000000");
    public string BaseId6 => BaseId.ToString("000000");
}

/// <summary>
/// Allocates a new song id that collides with neither an existing full id NOR an existing asset
/// base id (name.id % 10000). This matters because DX song 1_7001 and standard song 7001 would
/// share the same jacket/audio base (7001); the allocator keeps the whole asset namespace unique.
/// </summary>
public sealed class IdAllocator
{
    private readonly HashSet<int> _usedFullIds;
    private readonly HashSet<int> _usedBaseIds;

    public IdAllocator(IEnumerable<int> usedFullIds)
    {
        _usedFullIds = new HashSet<int>(usedFullIds);
        _usedBaseIds = new HashSet<int>(_usedFullIds.Select(AssetBaseOf));
    }

    /// <summary>Asset base id for a given full song id.</summary>
    public static int AssetBaseOf(int id)
        => id >= 100000 ? id % 10000
         : id >= 10000 ? id % 10000
         : id;

    /// <summary>
    /// Allocates the lowest free base in [<paramref name="bandStart"/>, <paramref name="bandEnd"/>]
    /// and returns the corresponding standard or DX id.
    /// </summary>
    public MusicIdAllocation Allocate(ChartKind kind, int bandStart = 7000, int bandEnd = 7999)
    {
        if (bandStart < 1 || bandEnd >= 10000 || bandStart > bandEnd)
            throw new ArgumentException($"Custom id band must be within 1..9999 (got {bandStart}..{bandEnd}).");

        for (int b = bandStart; b <= bandEnd; b++)
        {
            if (_usedBaseIds.Contains(b)) continue;
            int fullId = kind == ChartKind.Dx ? 10000 + b : b;
            if (_usedFullIds.Contains(fullId)) continue; // defensive; base check already implies this
            return new MusicIdAllocation { MusicId = fullId, BaseId = b, Kind = kind };
        }
        throw new InvalidOperationException(
            $"No free custom id in band {bandStart}..{bandEnd}. Widen the band or free some ids.");
    }

    /// <summary>True if a specific full id (and its asset base) is free — for GUI manual entry.</summary>
    public bool IsFree(int fullId)
        => !_usedFullIds.Contains(fullId) && !_usedBaseIds.Contains(AssetBaseOf(fullId));
}

/// <summary>Scans a game data tree (A000 + option Axxx dirs) for every used song id.</summary>
public static class MusicIdScanner
{
    /// <summary>
    /// Enumerates every Music.xml under the given roots and returns the set of used name.id values.
    /// Roots are directories that each contain a <c>music/</c> subtree (e.g. A000, A001, ...).
    /// </summary>
    public static HashSet<int> ScanUsedIds(IEnumerable<string> dataRoots)
    {
        var ids = new HashSet<int>();
        foreach (var root in dataRoots)
        {
            string musicDir = Path.Combine(root, "music");
            if (!Directory.Exists(musicDir)) musicDir = root; // allow passing the music dir directly
            if (!Directory.Exists(musicDir)) continue;

            foreach (var xml in Directory.EnumerateFiles(musicDir, "Music.xml", SearchOption.AllDirectories))
            {
                try
                {
                    var id = MusicXml.TryReadId(File.ReadAllText(xml));
                    if (id is int v) ids.Add(v);
                }
                catch { /* skip unreadable */ }
            }
        }
        return ids;
    }
}
