using System.IO;
using Astro2Mai.App.Services;
using Microsoft.Win32;

namespace Astro2Mai.App.ViewModels;

/// <summary>First-run experience: pick + validate the game folder, then enter the app.</summary>
public sealed class SetupViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private GameProbeResult? _probe;

    public SetupViewModel(ShellViewModel shell)
    {
        _shell = shell;
        BrowseCommand = new RelayCommand(Browse, () => !IsBusy);
        ContinueCommand = new RelayCommand(Continue, () => !IsBusy && _probe?.Ok == true);
    }

    public RelayCommand BrowseCommand { get; }
    public RelayCommand ContinueCommand { get; }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; set { if (Set(ref _isBusy, value)) RefreshCommands(); } }

    private string _busyText = "";
    public string BusyText { get => _busyText; set => Set(ref _busyText, value); }

    private bool _hasResult;
    public bool HasResult { get => _hasResult; set => Set(ref _hasResult, value); }

    private bool _resultOk;
    public bool ResultOk { get => _resultOk; set { if (Set(ref _resultOk, value)) Raise(nameof(ResultFailed)); } }
    public bool ResultFailed => HasResult && !ResultOk;

    private string _gamePathDisplay = "";
    public string GamePathDisplay { get => _gamePathDisplay; set => Set(ref _gamePathDisplay, value); }

    private string _resultHeadline = "";
    public string ResultHeadline { get => _resultHeadline; set => Set(ref _resultHeadline, value); }

    private string _songsLine = "";
    public string SongsLine { get => _songsLine; set => Set(ref _songsLine, value); }

    private string _donorLine = "";
    public string DonorLine { get => _donorLine; set => Set(ref _donorLine, value); }

    private string _modeLine = "";
    public string ModeLine { get => _modeLine; set => Set(ref _modeLine, value); }

    /// <summary>On startup: silently re-validate a remembered game folder and skip setup when it still checks out.</summary>
    public async void TryAutoRestore()
    {
        var dir = _shell.Settings.GameDir;
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return;

        IsBusy = true;
        BusyText = "Checking your game...";
        var probe = await Task.Run(() => GameEnvironment.Probe(dir));
        IsBusy = false;
        BusyText = "";

        if (probe.Ok)
        {
            ApplyProbe(probe);
            _shell.ApplyGame(probe, navigateHome: true);
        }
        else
        {
            ApplyProbe(probe); // show why the remembered folder no longer works
        }
    }

    private void Browse()
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Select your maimai DX folder (the one containing Package or Sinmai_Data)",
        };
        if (Directory.Exists(_shell.Settings.GameDir)) dlg.InitialDirectory = _shell.Settings.GameDir;
        if (dlg.ShowDialog() != true) return;
        _ = ValidateAsync(dlg.FolderName);
    }

    private async Task ValidateAsync(string dir)
    {
        IsBusy = true;
        BusyText = "Checking that folder...";
        HasResult = false;
        var probe = await Task.Run(() => GameEnvironment.Probe(dir));
        IsBusy = false;
        BusyText = "";
        ApplyProbe(probe);
    }

    private void ApplyProbe(GameProbeResult probe)
    {
        _probe = probe;
        GamePathDisplay = probe.Root;
        ResultOk = probe.Ok;
        HasResult = true;
        Raise(nameof(ResultFailed));

        if (probe.Ok)
        {
            ResultHeadline = "Looks good!";
            SongsLine = $"{probe.SongCount:N0} songs across {probe.OptionCount} data folder{(probe.OptionCount == 1 ? "" : "s")}";
            DonorLine = probe.DonorAvailable
                ? "Audio template available - custom songs will get real audio"
                : "No audio template found - songs would play without sound";
            ModeLine = probe.AquaMaiDetected
                ? "AquaMai detected - jackets and videos load as loose files"
                : "Stock game - no AquaMai mod detected";
        }
        else
        {
            ResultHeadline = probe.Error ?? "That folder does not look like a maimai install.";
            SongsLine = DonorLine = ModeLine = "";
        }
        RefreshCommands();
    }

    private void Continue()
    {
        if (_probe?.Ok != true) return;
        _shell.ApplyGame(_probe, navigateHome: true);
    }

    private void RefreshCommands()
    {
        BrowseCommand.RaiseCanExecuteChanged();
        ContinueCommand.RaiseCanExecuteChanged();
    }
}
