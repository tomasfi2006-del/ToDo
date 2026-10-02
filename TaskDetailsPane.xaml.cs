using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Teta.Models;
using Teta.Tasks;
using Teta.ViewModels;
using VirtualKey = Windows.System.VirtualKey;

namespace Teta;

/// <summary>
/// The details pane: edits the selected task in place. Built once and reused; switching tasks
/// only changes <see cref="EditorViewModel.Item"/>, so opening another task is instant.
/// </summary>
public sealed partial class TaskDetailsPane : UserControl
{
    public TaskDetailsPane(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        ViewModel.Editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EditorViewModel.When))
                SyncChips();
        };
        SyncChips();
    }

    public MainViewModel ViewModel { get; }

    /// <summary>Asks for a new list, from the "Lista" menu. The page sets it: it owns the dialog.</summary>
    public Func<Task<Project?>>? CreateList { get; set; }

    private TodoItem? Item => ViewModel.Editor.Item;

    public void FocusTitle() => TitleBox.Focus(FocusState.Programmatic);

    // The chips follow the task, which can also change elsewhere (or when the day turns).
    private void SyncChips()
    {
        var when = ViewModel.Editor.When.ToString();
        foreach (var chip in WhenChips.Children.OfType<RadioButton>())
            chip.IsChecked = chip.Tag as string == when;
    }

    private void WhenChip_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tag } || !Enum.TryParse<WhenChoice>(tag, out var when) || when == ViewModel.Editor.When)
            return;
        ViewModel.Editor.Choose(when);
        // "Escolher dia" opens the calendar straight away.
        if (when == WhenChoice.Date)
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                if (DatePicker is not null)
                    DatePicker.IsCalendarOpen = true;
            });
    }

    private void Pane_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            ViewModel.CloseEditor();
            e.Handled = true;
        }
    }

    // A title is one line: Enter moves on to the notes.
    private void Title_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            NotesBox.Focus(FocusState.Programmatic);
            e.Handled = true;
        }
    }

    private void Tags_LostFocus(object sender, RoutedEventArgs e)
    {
        if (Item is not { } item)
            return;
        item.Tags = TagText.Normalize(item.Tags);
        ViewModel.TagsEdited();
    }

    private void ListMenu_Opening(object sender, object e) =>
        ListMenu.Fill((MenuFlyout)sender, ViewModel.Store.Projects, Item?.ProjectId, ViewModel.Editor.ChooseProject, CreateList);

    private void Close_Click(object sender, RoutedEventArgs e) => ViewModel.CloseEditor();

    private void Check_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } item)
            ViewModel.ToggleDone(item);
    }

    private void ClearDeadline_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } item)
            item.Deadline = null;
    }

    private void NewChecklistItem_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || Item is not { } item)
            return;
        var text = NewChecklistItem.Text.Trim();
        if (text.Length > 0)
            item.Checklist.Add(new ChecklistItem { Text = text.Length > TaskDraft.MaxChecklistItemLength ? text[..TaskDraft.MaxChecklistItemLength] : text });
        NewChecklistItem.Text = "";
        e.Handled = true;
    }

    private void ChecklistItem_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
            return;
        NewChecklistItem.Focus(FocusState.Programmatic);
        e.Handled = true;
    }

    private void RemoveChecklistItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ChecklistItem entry)
            Item?.Checklist.Remove(entry);
    }

    private void Trash_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } item)
            ViewModel.Trash(item);
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } item)
            ViewModel.Restore(item);
    }

    private async void DeleteForever_Click(object sender, RoutedEventArgs e)
    {
        if (Item is not { } item)
            return;
        if (await Dialogs.ConfirmAsync(XamlRoot, "Apagar de vez?", $"«{item.DisplayTitle}» vai ser apagada e não pode ser recuperada.", "Apagar de vez"))
            ViewModel.DeletePermanently(item);
    }
}

/// <summary>Dialogs, one at a time (a second one would throw).</summary>
public static class Dialogs
{
    private static bool _isOpen;

    /// <summary>Confirmation for things that can't be undone. The safe answer is the default.</summary>
    public static async Task<bool> ConfirmAsync(XamlRoot root, string title, string message, string action)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = title,
            Content = message,
            PrimaryButtonText = action,
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
        };
        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    /// <summary>Shows the dialog in the app's style. Null if another one is already open.</summary>
    public static async Task<ContentDialogResult?> ShowAsync(ContentDialog dialog)
    {
        if (_isOpen)
            return null;
        _isOpen = true;
        try
        {
            dialog.Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"];
            return await dialog.ShowAsync();
        }
        finally
        {
            _isOpen = false;
        }
    }
}
