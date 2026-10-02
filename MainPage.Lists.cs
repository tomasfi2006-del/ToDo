using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Teta.Models;
using Teta.Tasks;
using Teta.ViewModels;
using VirtualKey = Windows.System.VirtualKey;

namespace Teta;

// The user's lists: their entries in the side menu, and making, renaming and deleting them.
public sealed partial class MainPage
{
    private readonly Dictionary<ListEntry, NavigationViewItem> _listItems = [];

    private void InitializeLists()
    {
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
            AllowDrops(item);
        // The "⋯" menu in the header serves the list on screen: its colour and icon.
        foreach (var style in ListStyleMenu.Items(() => ViewModel.CurrentProject))
            HeaderListActions.Items.Insert(HeaderListActions.Items.Count - 1, style);
        ViewModel.Lists.CollectionChanged += (_, _) => SyncListItems();
        SyncListItems();
    }

    // The menu shows the lists below their header, in the view model's order.
    private void SyncListItems()
    {
        var entries = ViewModel.Lists;
        foreach (var (entry, gone) in _listItems.Where(p => !entries.Contains(p.Key)).ToList())
        {
            Nav.MenuItems.Remove(gone);
            entry.PropertyChanged -= OnListEntryChanged;
            _listItems.Remove(entry);
        }

        var start = Nav.MenuItems.IndexOf(ListsHeader) + 1;
        for (var i = 0; i < entries.Count; i++)
        {
            if (!_listItems.TryGetValue(entries[i], out var item))
                _listItems[entries[i]] = item = CreateListItem(entries[i]);
            var at = Nav.MenuItems.IndexOf(item);
            if (at == start + i)
                continue;
            if (at >= 0)
                Nav.MenuItems.RemoveAt(at);
            Nav.MenuItems.Insert(start + i, item);
        }

        var any = Ui.Visible(entries.Count > 0);
        ListsHeader.Visibility = any;
        ListsSeparator.Visibility = any;
    }

    private NavigationViewItem CreateListItem(ListEntry entry)
    {
        var item = new NavigationViewItem
        {
            Content = entry,
            ContentTemplate = (DataTemplate)Resources["ListNavTemplate"],
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Tag = entry,
            ContextFlyout = ListActions(entry.Project),
        };
        Describe(item, entry);
        entry.PropertyChanged += OnListEntryChanged;
        AllowDrops(item);
        return item;
    }

    private void OnListEntryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ListEntry entry || !_listItems.TryGetValue(entry, out var item))
            return;
        Describe(item, entry);
        // The header of that list on screen follows too.
        if (e.PropertyName is nameof(ListEntry.Icon) or nameof(ListEntry.Color) && ViewModel.IsProjectView && ViewModel.CurrentProject == entry.Project)
        {
            ViewModel.Glyph = entry.Icon;
            UpdateHeaderIcon();
        }
    }

    // Screen readers, and the tooltip when the pane is narrow, get the name and the progress.
    private static void Describe(NavigationViewItem item, ListEntry entry)
    {
        // Its icon, in the list's colour if it has one.
        item.Icon = new FontIcon { Glyph = entry.Icon, Foreground = ListStyleMenu.BrushOf(entry.Project) };
        AutomationProperties.SetName(item, entry.Name);
        AutomationProperties.SetHelpText(item, entry.ProgressText);
        ToolTipService.SetToolTip(item, $"{entry.Name} · {entry.ProgressText}");
    }

    // Right-click on a list in the menu.
    private MenuFlyout ListActions(Project project)
    {
        var rename = new MenuFlyoutItem { Text = "Mudar o nome", Icon = new FontIcon { Glyph = "\uE8AC" } };
        rename.Click += (_, _) => _ = RenameListAsync(project);
        var delete = new MenuFlyoutItem { Text = "Eliminar lista", Icon = new FontIcon { Glyph = "\uE74D" } };
        delete.Click += (_, _) => _ = DeleteListAsync(project);
        var menu = new MenuFlyout { Items = { rename } };
        foreach (var style in ListStyleMenu.Items(() => project))
            menu.Items.Add(style);
        menu.Items.Add(delete);
        return menu;
    }

    // The "⋯" button in the header of a list.
    private void RenameCurrentList_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CurrentProject is { } project)
            _ = RenameListAsync(project);
    }

    private void CompleteCurrentList_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CurrentProject is { } project)
            ViewModel.CompleteList(project);
    }

    /// <summary>"Transformar em lista": asks for the name (the task's title to start with) and makes the task the list.</summary>
    private async Task ConvertToListAsync(TodoItem task)
    {
        if (await AskListNameAsync("Transformar em lista", "Criar", null, task.Title) is not { } name || ViewModel.AddProject(name) is not { } project)
            return;
        ViewModel.ConvertToList(task, project);
        ViewModel.Navigate(ViewKind.Project, project);
    }

    private void DeleteCurrentList_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CurrentProject is { } project)
            _ = DeleteListAsync(project);
    }

    /// <summary>Asks for a name and makes the list; <paramref name="open"/> shows it straight away.</summary>
    private async Task<Project?> NewListAsync(bool open)
    {
        if (await AskListNameAsync("Nova lista", "Criar", null) is not { } name || ViewModel.AddProject(name) is not { } project)
            return null;
        if (open)
            ViewModel.Navigate(ViewKind.Project, project);
        return project;
    }

    private async Task RenameListAsync(Project project)
    {
        if (await AskListNameAsync("Mudar o nome da lista", "Guardar", project) is { } name && name != project.Name)
            ViewModel.RenameProject(project, name);
    }

    private async Task DeleteListAsync(Project project)
    {
        var count = ViewModel.Store.Items.Count(i => i.ProjectId == project.Id && !i.IsTrashed);
        var message = count switch
        {
            0 => $"A lista «{project.Name}» vai ser eliminada.",
            1 => $"A lista «{project.Name}» vai ser eliminada e a tarefa dela vai para o Lixo, de onde a podes restaurar.",
            _ => $"A lista «{project.Name}» vai ser eliminada e as {count} tarefas dela vão para o Lixo, de onde as podes restaurar.",
        };
        if (await Dialogs.ConfirmAsync(XamlRoot, "Eliminar a lista?", message, "Eliminar"))
            ViewModel.DeleteProject(project);
    }

    /// <summary>
    /// The name dialog, for a new list or for renaming <paramref name="renaming"/>. The button only
    /// turns on for a name that can be used, and a name that can't says why. Null if cancelled.
    /// </summary>
    private async Task<string?> AskListNameAsync(string title, string action, Project? renaming, string? suggestion = null)
    {
        var initial = ListNames.Clean(suggestion ?? "");
        if (initial.Length > ListNames.MaxLength)
            initial = initial[..ListNames.MaxLength];
        var box = new TextBox
        {
            Text = renaming?.Name ?? initial,
            PlaceholderText = "Por exemplo, Casa ou Trabalho",
            MaxLength = ListNames.MaxLength,
        };
        AutomationProperties.SetName(box, "Nome da lista");
        var error = new TextBlock
        {
            Style = (Style)Application.Current.Resources["ErrorText"],
            Visibility = Visibility.Collapsed,
        };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = title,
            Content = new StackPanel { MinWidth = 320, Spacing = 8, Children = { box, error } },
            PrimaryButtonText = action,
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
        };

        void Validate()
        {
            var problem = ListNames.Check(box.Text, ViewModel.Store.Projects, renaming);
            dialog.IsPrimaryButtonEnabled = problem == ListNameProblem.None;
            // An empty name only keeps the button off; anything else says what's wrong.
            error.Text = problem == ListNameProblem.Missing ? "" : ListNames.Describe(problem);
            error.Visibility = Ui.VisibleIf(error.Text);
        }

        var submitted = false;
        box.TextChanged += (_, _) => Validate();
        box.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Enter)
                return;
            e.Handled = true;
            if (!dialog.IsPrimaryButtonEnabled)
                return;
            submitted = true;
            dialog.Hide();
        };
        dialog.Opened += (_, _) =>
        {
            box.Focus(FocusState.Programmatic);
            box.SelectAll();
        };
        Validate();

        var result = await Dialogs.ShowAsync(dialog);
        return result == ContentDialogResult.Primary || submitted ? ListNames.Clean(box.Text) : null;
    }
}
