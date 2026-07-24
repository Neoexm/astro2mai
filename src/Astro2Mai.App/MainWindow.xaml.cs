using System;
using System.Linq;
using System.Windows;
using Astro2Mai.App.Services;
using Astro2Mai.App.ViewModels;

namespace Astro2Mai.App;

// Code-behind for the WPF-UI FluentWindow shell (base type comes from the XAML root ui:FluentWindow).
public partial class MainWindow
{
    private readonly ShellViewModel _shell = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _shell;
        Loaded += OnLoaded;
    }

    // ── Drag & drop an .adx onto the window → load it on the Convert page ────────────────────
    private void Window_DragOver(object sender, DragEventArgs e)
    {
        bool ok = e.Data.GetDataPresent(DataFormats.FileDrop)
                  && ((string[])e.Data.GetData(DataFormats.FileDrop)).Any(IsAdx);
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var adx = ((string[])e.Data.GetData(DataFormats.FileDrop)).FirstOrDefault(IsAdx);
        if (adx is null) return;
        _shell.CurrentNav = "convert";
        _shell.Convert.LoadPath(adx);
    }

    private static bool IsAdx(string p)
        => p.EndsWith(".adx", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    // ── Auto-update: check GitHub Releases once at startup and offer to update ───────────────
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var svc = new UpdateService();
            var info = await svc.CheckAsync();
            if (info is null) return;

            var choice = MessageBox.Show(
                this,
                $"Astro2Mai {info.Tag} is available (you have {AppInfo.CurrentVersionString}).\n\n" +
                "Download and install it now? The app will close, update, and reopen.",
                "Update available",
                MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (choice != MessageBoxResult.Yes) return;

            bool applying = !string.IsNullOrEmpty(info.GuiZipUrl) && await svc.DownloadAndApplyAsync(info);
            if (applying)
                Application.Current.Shutdown();
            else
                UpdateService.OpenReleasesPage();
        }
        catch { /* the updater must never crash the app */ }
    }
}
