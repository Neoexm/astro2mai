using System.Windows;
using System.Windows.Media;
using Astro2Mai.App.Services;
using Wpf.Ui.Appearance;

namespace Astro2Mai.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // maimai pink accent across all WPF-UI controls.
        ApplicationAccentColorManager.Apply(Color.FromRgb(0xE4, 0x47, 0x8B), ApplicationTheme.Light, false);

        // Housekeeping: drop staging folders older than a week.
        Task.Run(() => GameEnvironment.CleanupStaging(TimeSpan.FromDays(7)));
    }
}
