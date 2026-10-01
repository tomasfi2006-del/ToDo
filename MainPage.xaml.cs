using Microsoft.UI.Xaml.Controls;
using Teta.ViewModels;

namespace Teta;

public sealed partial class MainPage : Page
{
    public MainViewModel ViewModel { get; } = new();

    public MainPage()
    {
        InitializeComponent();
        Nav.SelectedItem = TodayItem;
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if ((args.SelectedItem as NavigationViewItem)?.Tag is string tag && Enum.TryParse<ViewKind>(tag, out var view))
            ViewModel.Navigate(view);
    }
}
