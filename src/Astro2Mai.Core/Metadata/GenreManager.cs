using Astro2Mai.Core.Metadata.Serialize;

namespace Astro2Mai.Core.Metadata;

/// <summary>Settings for the custom song category ("Custom" genre tab).</summary>
public sealed class CustomGenreOptions
{
    public int GenreId { get; init; } = 250;
    public string Name { get; init; } = "Custom";
    public ColorRgb Color { get; init; } = new(64, 156, 255);
    /// <summary>Tab-title sprite name. Reuse an existing one to avoid a missing graphic.</summary>
    public string FileName { get; init; } = "UI_CMN_TabTitle_All";
    public int Priority { get; init; } = 0;
}

/// <summary>
/// Builds the "Custom" genre files and merges its entry into a MusicGenreSort.xml, preserving all
/// existing genres. The genre definition ships inside the option package; the sort entry is merged
/// into the game's MusicGenreSort at install time (with a backup) so official ordering is kept.
/// </summary>
public sealed class GenreManager
{
    /// <summary>Folder name for the genre inside <c>musicGenre/</c>, e.g. "musicgenre000250".</summary>
    public static string GenreFolderName(int genreId) => "musicgenre" + genreId.ToString("000000");

    public MusicGenreData BuildGenre(CustomGenreOptions o) => new()
    {
        dataName = GenreFolderName(o.GenreId),
        name = new IdStr(o.GenreId, o.Name),
        genreName = o.Name,
        genreNameTwoLine = o.Name,
        Color = o.Color,
        FileName = o.FileName,
        priority = o.Priority,
        disable = false,
    };

    public string BuildGenreXml(CustomGenreOptions o) => GenreXml.SerializeGenre(BuildGenre(o));

    /// <summary>
    /// Returns an updated MusicGenreSort.xml that includes the custom genre. If
    /// <paramref name="existingSortXml"/> is provided, its entries are preserved and the custom
    /// entry appended (idempotent). Otherwise a fresh sort file is created.
    /// </summary>
    public string MergeSort(CustomGenreOptions o, string? existingSortXml)
    {
        SerializeSortData sort = existingSortXml is { Length: > 0 }
            ? GenreXml.DeserializeSort(existingSortXml)
            : new SerializeSortData { dataName = "musicGenre" };

        if (!sort.SortList.Any(s => s.id == o.GenreId))
            sort.SortList.Add(new StringID(o.GenreId, o.Name));

        return GenreXml.SerializeSort(sort);
    }
}
