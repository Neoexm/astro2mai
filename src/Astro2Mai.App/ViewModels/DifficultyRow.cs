using Astro2Mai.Core.Model;

namespace Astro2Mai.App.ViewModels;

/// <summary>Editable row in the difficulty list, coloured like the in-game difficulty tabs.</summary>
public sealed class DifficultyRow : ObservableObject
{
    public int SimaiIndex { get; init; }
    public MaimaiDifficulty Slot { get; init; }
    public string SlotName => Slot.DisplayName();

    /// <summary>MaiChartManager LEVEL_COLOR palette (Basic .. Re:Master) + utage pink.</summary>
    public string SlotColor => Slot switch
    {
        MaimaiDifficulty.Basic => "#22BB5B",
        MaimaiDifficulty.Advanced => "#FB9C2D",
        MaimaiDifficulty.Expert => "#F64861",
        MaimaiDifficulty.Master => "#9E45E2",
        MaimaiDifficulty.ReMaster => "#E4A6FF",
        _ => "#E94FB7",
    };

    private string _levelText = "";
    public string LevelText { get => _levelText; set => Set(ref _levelText, value); }

    private string _designer = "";
    public string Designer { get => _designer; set => Set(ref _designer, value); }

    private int _notes;
    public int Notes { get => _notes; set { if (Set(ref _notes, value)) Raise(nameof(NotesText)); } }
    public string NotesText => _notes > 0 ? $"{_notes} notes" : "";
}
