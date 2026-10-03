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
    }

    public MainViewModel ViewModel { get; }

    /// <summary>Asks for a new list, from the "Lista" menu. The page sets it: it owns the dialog.</summary>
    public Func<Task<Project?>>? CreateList { get; set; }

    /// <summary>Asks for a name and turns a task into a list; set by the page, which owns the dialog.</summary>
    public Func<TodoItem, Task>? ConvertToList { get; set; }

    private TodoItem? Item => ViewModel.Editor.Item;

    public void FocusTitle() => TitleBox.Focus(FocusState.Programmatic);

    // The "Quando" menu: "Escolher dia" opens the calendar straight away.
    private void EditWhen_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag } || !Enum.TryParse<WhenChoice>(tag, out var when))
            return;
        ViewModel.Editor.Choose(when);
        if (when == WhenChoice.Date)
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => DatePicker.IsCalendarOpen = true);
    }

    // The box is ready to type in as soon as the "Etiquetas" menu opens.
    private void TagsFlyout_Opened(object? sender, object e) => TagBox.Focus(FocusState.Programmatic);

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

    private void TagBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            sender.ItemsSource = TagOps.Suggest(ViewModel.AllTags(), sender.Text, Item?.Tags ?? "");
    }

    private void TagBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args) =>
        AddTag(args.ChosenSuggestion as string ?? sender.Text);

    // Leaving the box keeps what was typed, as a tag.
    private void TagBox_LostFocus(object sender, RoutedEventArgs e)
    {
        // Picking a suggestion moves the focus into the list for a moment: that isn't leaving.
        if (TagBox.IsSuggestionListOpen)
            return;
        AddTag(TagBox.Text);
    }

    private void AddTag(string typed)
    {
        if (Item is { } item && TagText.Split(typed).Count > 0)
        {
            item.Tags = TagText.Add(item.Tags, typed);
            ViewModel.TagsEdited();
        }
        TagBox.Text = "";
        TagBox.ItemsSource = null;
    }

    private void RemoveTag_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not TagLabel tag || Item is not { } item)
            return;
        item.Tags = TagText.Remove(item.Tags, tag.Name);
        ViewModel.TagsEdited();
    }

    private void ListMenu_Opening(object sender, object e) =>
        ListMenu.Fill((MenuFlyout)sender, ViewModel.Store.Projects, Item?.ProjectId, ViewModel.Editor.ChooseProject, CreateList);

    // The "Cabeçalho" button of the details pane builds its menu from the headings of the task's list.
    private void HeadingMenu_Opening(object sender, object e)
    {
        if (ViewModel.Editor.Item is not { } item || sender is not MenuFlyout menu)
            return;
        menu.Items.Clear();

        MenuFlyoutItem Choice(string text, Heading? heading)
        {
            var choice = new MenuFlyoutItem
            {
                Text = text,
                Icon = new FontIcon { Glyph = heading?.Id == item.HeadingId ? "" : "" },
            };
            choice.Click += (_, _) => ViewModel.AssignHeading([item], heading);
            return choice;
        }

        menu.Items.Add(Choice("Sem cabeçalho", null));
        foreach (var heading in HeadingOps.Of(ViewModel.Store.Headings, item.ProjectId))
            menu.Items.Add(Choice(heading.Title, heading));
    }

    private void ClearReminder_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } item)
            item.Reminder = null;
    }

    private void RepeatMenu_Opening(object sender, object e)
    {
        if (Item is { } item)
            RepeatMenu.Fill((MenuFlyout)sender, item.Repeat, repeat => item.Repeat = repeat);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => ViewModel.CloseEditor();

    private void Check_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } item)
            ViewModel.ToggleDone(item);
    }

    private void Favorite_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } item)
            ViewModel.ToggleFavorite(item);
    }

    private void ClearDeadline_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } item)
            item.Deadline = null;
    }

    private void AddChecklist_Click(object sender, RoutedEventArgs e)
    {
        if (Item is not { } item)
            return;
        item.Checklists.Add(new Checklist());
        // Straight to the new checklist's title, once it's laid out.
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (ChecklistsList.ContainerFromIndex(ChecklistsList.Items.Count - 1) is DependencyObject block)
                Ui.FocusTagged(block, "Title");
        });
    }

    private async void RemoveChecklist_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not Checklist checklist || Item is not { } item)
            return;
        // A checklist with items can't come back: ask first.
        if (checklist.Items.Count > 0 &&
            !await Dialogs.ConfirmAsync(XamlRoot, "Apagar a checklist?", $"«{checklist.DisplayTitle}» e os {checklist.Items.Count} itens dela vão ser apagados.", "Apagar"))
            return;
        item.Checklists.Remove(checklist);
    }

    // Enter in a checklist's title or in one of its items moves on to adding the next item.
    private void ChecklistTitle_KeyDown(object sender, KeyRoutedEventArgs e) => FocusNewItem(sender, e);

    private void ChecklistItem_KeyDown(object sender, KeyRoutedEventArgs e) => FocusNewItem(sender, e);

    private static void FocusNewItem(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || sender is not DependencyObject field)
            return;
        if (Ui.FindAncestor(field, a => a is FrameworkElement { Tag: "ChecklistBlock" }) is { } block)
            Ui.FocusTagged(block, "NewItem");
        e.Handled = true;
    }

    private void NewChecklistItem_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || sender is not TextBox box)
            return;
        AddItem(box);
        e.Handled = true;
    }

    // Leaving the box keeps what was typed, as an item.
    private void NewChecklistItem_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box)
            AddItem(box);
    }

    private static void AddItem(TextBox box)
    {
        if (box.DataContext is Checklist checklist && Checklist.Clip(box.Text) is { Length: > 0 } text)
            checklist.Items.Add(new ChecklistItem { Text = text });
        box.Text = "";
    }

    private void RemoveChecklistItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ChecklistItem entry || Item is not { } item)
            return;
        foreach (var checklist in item.Checklists)
            if (checklist.Items.Remove(entry))
                return;
    }

    private void Parent_Click(object sender, RoutedEventArgs e) => ViewModel.SelectParent();

    private void Subtask_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TodoItem child)
            ViewModel.Select(child);
    }

    private void SubtaskCheck_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TodoItem child)
            ViewModel.ToggleDone(child);
    }

    private void NewSubtask_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || Item is not { } item)
            return;
        ViewModel.AddSubtask(item, NewSubtask.Text);
        NewSubtask.Text = "";
        e.Handled = true;
    }

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } item)
            ViewModel.Duplicate(item);
    }

    private void ConvertToList_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } item && ConvertToList is not null)
            _ = ConvertToList(item);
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
            // A dialog sits outside the window's content: it takes the theme picked in "Aparência" itself.
            dialog.RequestedTheme = Ui.ThemeOverride;
            return await dialog.ShowAsync();
        }
        finally
        {
            _isOpen = false;
        }
    }
}
