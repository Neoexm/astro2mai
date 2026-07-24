using Astro2Mai.Core.Metadata.Serialize;

namespace Astro2Mai.Core.Metadata;

/// <summary>
/// Settings for the custom "Custom" <b>version</b> category (the music-select VERSION filter tab).
///
/// The game builds the version filter by bucketing songs on <c>Music.xml</c>'s <c>AddVersion.id</c> and
/// orders tabs by ascending id, so a new id greater than every official one (0..26 in 1.66, CiRCLEPLUS=26)
/// sorts <b>last</b> = newest. The id must be contiguous (27) because the stock sprite array is filled
/// positionally; AquaMai's gap fix relaxes this but 27 is safe either way.
/// </summary>
public sealed class CustomVersionOptions
{
    /// <summary>
    /// AddVersion id — the music-select VERSION bucket. Set deliberately <b>high (99)</b> so future official
    /// maimai versions (27, 28, …) never collide with the custom "Custom" tab. It still sorts last (newest)
    /// because tabs order by ascending id. A non-contiguous id needs AquaMai's <c>fixGetMusicVersion</c>
    /// (default-on for game ≥ 26000) to fill the version-sprite array past the gap — which every modded PC
    /// cabinet runs; on a bone-stock game a gap would crash music-select, so stock users should keep it
    /// contiguous (27).
    /// </summary>
    public int VersionId { get; init; } = 99;
    public string Name { get; init; } = "Custom";
    /// <summary>Two-line tab caption (the game shows this on the tab).</summary>
    public string NameTwoLine { get; init; } = "Custom";
    public ColorRgb Color { get; init; } = new(64, 156, 255);
    /// <summary>Internal version code shown/sorted within the tab; &gt; game version (26600) so it sorts newest.</summary>
    public int VersionCode { get; init; } = 27000;
    /// <summary>Tab-title sprite base name (loose PNG for AquaMai, or a future AssetBundle). No extension.
    /// Follows maimai's version-title convention; matches the bundled artwork shipped by TabTitleImage.</summary>
    public string FileName { get; init; } = "UI_CMN_TabTitle_MaimaiTitle_Custom";
    public int Priority { get; init; } = 0;
}

/// <summary>
/// Builds the <c>musicVersion/MusicVersion%06d/MusicVersion.xml</c> that defines the "Custom" version
/// entry. Shipping this inside the option package makes the Custom tab appear in the version filter; the
/// tab image is provided separately (loose PNG picked up by AquaMai's LoadLocalImages, or an AssetBundle).
/// </summary>
public sealed class VersionManager
{
    /// <summary>Folder name inside <c>musicVersion/</c>, e.g. "MusicVersion000027".</summary>
    public static string VersionFolderName(int versionId) => "MusicVersion" + versionId.ToString("000000");

    public MusicVersionData BuildVersion(CustomVersionOptions o) => new()
    {
        dataName = VersionFolderName(o.VersionId),
        name = new IdStr(o.VersionId, o.Name),
        genreName = o.Name,
        genreNameTwoLine = o.NameTwoLine,
        version = o.VersionCode,
        Color = o.Color,
        FileName = o.FileName,
        priority = o.Priority,
        disable = false,
    };

    public string BuildVersionXml(CustomVersionOptions o) => VersionXml.Serialize(BuildVersion(o));
}
