using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Teta.Models;
using Teta.Tasks;
using Teta.ViewModels;
using VirtualKey = Windows.System.VirtualKey;

namespace Teta;

/// <summary>"Gerir etiquetas": rename, recolour or delete each tag, across every task.</summary>
public sealed partial class TagsDialog : ContentDialog
{
    private readonly MainViewModel _viewModel;
    private readonly ObservableCollection<TagRow> _rows = [];

    public TagsDialog(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        TagRows.ItemsSource = _rows;
        Load();
    }

    private void Load()
    {
        _rows.Clear();
        foreach (var (name, count) in _viewModel.TagUsage())
            _rows.Add(new TagRow(name, count, _viewModel.Store.ColorOf(name)));
        Empty.Visibility = Ui.Visible(_rows.Count == 0);
    }

    private void ShowError(string message)
    {
        Error.Text = message;
        Error.Visibility = Ui.VisibleIf(message);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TagRow row)
            Rename(row);
    }

    // Enter saves the name, and mustn't reach the dialog, where it would close it.
    private void Name_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
            return;
        e.Handled = true;
        if ((sender as FrameworkElement)?.DataContext is TagRow row)
            Rename(row);
    }

    private void Rename(TagRow row)
    {
        if (!row.IsRenamed)
            return;
        if (TagOps.Check(row.Name) is var problem && problem != TagNameProblem.None)
        {
            ShowError(TagOps.Describe(problem));
            return;
        }
        ShowError("");
        _viewModel.RenameTag(row.OriginalName, row.Name);
        Load();
    }

    // The colours, each with its dot, the current one ticked.
    private void ColorMenu_Opening(object sender, object e)
    {
        if (sender is not MenuFlyout { Target: FrameworkElement { DataContext: TagRow row } } menu)
            return;
        menu.Items.Clear();
        for (var i = 0; i < TagColors.Count; i++)
        {
            var color = i;
            var item = new RadioMenuFlyoutItem
            {
                Text = Ui.TagColorNames[i],
                GroupName = "Cor",
                IsChecked = row.Color == i,
                Icon = new FontIcon { FontFamily = new FontFamily("Segoe UI"), Glyph = "\u25CF", Foreground = Ui.ColorBrush(i) },
            };
            item.Click += (_, _) =>
            {
                _viewModel.SetTagColor(row.OriginalName, color);
                row.Color = color;
            };
            menu.Items.Add(item);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TagRow row)
            row.IsConfirming = true;
    }

    private void CancelDelete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TagRow row)
            row.IsConfirming = false;
    }

    private void ConfirmDelete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not TagRow row)
            return;
        _viewModel.DeleteTag(row.OriginalName);
        _rows.Remove(row);
        Empty.Visibility = Ui.Visible(_rows.Count == 0);
    }
}
