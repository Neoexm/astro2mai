using System.Windows.Controls;
using System.Windows.Input;
using Astro2Mai.App.ViewModels;

namespace Astro2Mai.App.Views;

public partial class ConvertView : UserControl
{
    public ConvertView() => InitializeComponent();

    private void DropZone_Click(object sender, MouseButtonEventArgs e)
        => (DataContext as ConvertViewModel)?.BrowseCommand.Execute(null);

    private void LogBox_TextChanged(object sender, TextChangedEventArgs e)
        => LogBox.ScrollToEnd();
}
