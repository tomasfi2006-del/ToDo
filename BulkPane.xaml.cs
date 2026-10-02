using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Teta.Models;
using Teta.Tasks;
using Teta.ViewModels;

namespace Teta;

/// <summary>The pane for two or more selected tasks: complete, schedule, move, tag or delete them together.</summary>
public sealed partial class BulkPane : UserControl
{
    private bool _syncing;

    public BulkPane(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.SelectionWhen))
                SyncChips();
        };
        SyncChips();
    }

    public MainViewModel ViewModel { get; }

    /// <summary>Asks for a new list, from the "Lista" menu. The page sets it: it owns the dialog.</summary>
    public Func<Task<Project?>>? CreateList { get; set; }

    // A chip is picked only when every selected task has that "Quando".
    private void SyncChips()
    {
        _syncing = true;
        try
        {
            var when = ViewModel.SelectionWhen?.ToString();
            foreach (var chip in WhenChips.Children.OfType<RadioButton>())
                chip.IsChecked = when is not null && chip.Tag as string == when;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void WhenChip_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncing || sender is not RadioButton { Tag: string tag } || !Enum.TryParse<WhenChoice>(tag, out var when))
            return;
        ViewModel.BulkChoose(when);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => ViewModel.ClearSelection();

    private void Done_Click(object sender, RoutedEventArgs e) => ViewModel.BulkToggleDone();

    private void Favorite_Click(object sender, RoutedEventArgs e) => ViewModel.BulkToggleFavorite();

    private void Trash_Click(object sender, RoutedEventArgs e) => ViewModel.BulkTrash();

    private void ListMenu_Opening(object sender, object e) =>
        ListMenu.Fill((MenuFlyout)sender, ViewModel.Store.Projects, BulkOps.CommonProject(ViewModel.SelectedItems), ViewModel.BulkProject, CreateList);

    private void TagBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            sender.ItemsSource = TagOps.Suggest(ViewModel.AllTags(), sender.Text, "");
    }

    private void TagBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) =>
        AddTag(args.ChosenSuggestion as string ?? sender.Text);

    private void AddTag_Click(object sender, RoutedEventArgs e) => AddTag(TagBox.Text);

    private void AddTag(string tag)
    {
        ViewModel.BulkAddTag(tag);
        TagBox.Text = "";
        TagBox.ItemsSource = null;
    }

    private void RemoveTag_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TagLabel tag)
            ViewModel.BulkRemoveTag(tag.Name);
    }
}
