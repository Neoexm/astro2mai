using Astro2Mai.App.Services;

namespace Astro2Mai.App.ViewModels;

/// <summary>Owns settings + the resolved game, and switches between pages.</summary>
public sealed class ShellViewModel : ObservableObject
{
    public AppSettings Settings { get; }

    public SetupViewModel Setup { get; }
    public ConvertViewModel Convert { get; }
    public LibraryViewModel Library { get; }
    public SettingsViewModel SettingsPage { get; }

    public ShellViewModel()
    {
        Settings = SettingsService.Load();
        Setup = new SetupViewModel(this);
        Convert = new ConvertViewModel(this);
        Library = new LibraryViewModel(this);
        SettingsPage = new SettingsViewModel(this);

        _currentPage = Setup;
        Setup.TryAutoRestore();
    }

    private GameProbeResult? _game;
    public GameProbeResult? Game
    {
        get => _game;
        private set { if (Set(ref _game, value)) { Raise(nameof(IsSetupComplete)); } }
    }

    public bool IsSetupComplete => Game?.Ok == true;

    private object _currentPage;
    public object CurrentPage { get => _currentPage; private set => Set(ref _currentPage, value); }

    private string _currentNav = "setup";
    public string CurrentNav
    {
        get => _currentNav;
        set
        {
            if (!Set(ref _currentNav, value)) return;
            CurrentPage = value switch
            {
                "convert" => Convert,
                "library" => Library,
                "settings" => SettingsPage,
                _ => Setup,
            };
            if (value == "library") Library.Refresh();
            if (value == "settings") SettingsPage.RefreshFromShell();
        }
    }

    /// <summary>Called by Setup (or Settings) once a game folder validated. Persists and enters the app.</summary>
    public void ApplyGame(GameProbeResult probe, bool navigateHome)
    {
        Game = probe;
        Settings.GameDir = probe.Root;
        SettingsService.Save(Settings);
        Convert.OnGameChanged();
        SettingsPage.RefreshFromShell();
        if (navigateHome) CurrentNav = "convert";
    }

    public void SaveSettings() => SettingsService.Save(Settings);
}
