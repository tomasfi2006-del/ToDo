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
        var headerArea = new MenuFlyoutSubItem { Text = "Mover para área", Icon = new FontIcon { Glyph = "\uE80F" } };
        HeaderListActions.Items.Insert(HeaderListActions.Items.Count - 1, headerArea);
        HeaderListActions.Opening += (_, _) =>
        {
            FillAreaMenu(headerArea, () => ViewModel.CurrentProject);
            ListStyleMenu.Sync(HeaderListActions.Items, ViewModel.CurrentProject);
        };
        ViewModel.Store.Areas.CollectionChanged += (_, _) => SyncListItems();
        ViewModel.Lists.CollectionChanged += (_, _) => SyncListItems();
        SyncListItems();
    }

    private readonly Dictionary<Area, NavigationViewItemHeader> _areaHeaders = [];

    // The menu shows the lists below their header: first the ones without an area, then each area
    // with its lists, in the order they were made.
    private void SyncListItems()
    {
        var entries = ViewModel.Lists;
        var areas = ViewModel.Store.Areas;
        foreach (var (entry, gone) in _listItems.Where(p => !entries.Contains(p.Key)).ToList())
        {
            Nav.MenuItems.Remove(gone);
            entry.PropertyChanged -= OnListEntryChanged;
            _listItems.Remove(entry);
        }
        foreach (var (area, gone) in _areaHeaders.Where(p => !areas.Contains(p.Key)).ToList())
        {
            Nav.MenuItems.Remove(gone);
            _areaHeaders.Remove(area);
        }

        var wanted = new List<object>();
        wanted.AddRange(entries.Where(e => e.AreaId is null).Select(ItemOf));
        foreach (var area in areas)
        {
            wanted.Add(HeaderOf(area));
            wanted.AddRange(entries.Where(e => e.AreaId == area.Id).Select(ItemOf));
        }

        var start = Nav.MenuItems.IndexOf(ListsHeader) + 1;
        for (var i = 0; i < wanted.Count; i++)
        {
            var at = Nav.MenuItems.IndexOf(wanted[i]);
            if (at == start + i)
                continue;
            if (at >= 0)
                Nav.MenuItems.RemoveAt(at);
            Nav.MenuItems.Insert(start + i, wanted[i]);
        }

        var any = Ui.Visible(entries.Count > 0 || areas.Count > 0);
        ListsHeader.Visibility = any;
        ListsSeparator.Visibility = any;
        // Moving an item takes it out of the menu for a moment, and its selection with it.
        SyncNavSelection();
    }

    private NavigationViewItem ItemOf(ListEntry entry)
    {
        if (!_listItems.TryGetValue(entry, out var item))
            _listItems[entry] = item = CreateListItem(entry);
        return item;
    }

    // An area is a small title in the menu, with its own right-click menu.
    private NavigationViewItemHeader HeaderOf(Area area)
    {
        if (_areaHeaders.TryGetValue(area, out var header))
            return header;
        header = new NavigationViewItemHeader { Content = area.Name, ContextFlyout = AreaActions(area) };
        AutomationProperties.SetName(header, area.Name);
        area.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(Area.Name))
                return;
            header.Content = area.Name;
            AutomationProperties.SetName(header, area.Name);
        };
        return _areaHeaders[area] = header;
    }

    private MenuFlyout AreaActions(Area area)
    {
        var rename = new MenuFlyoutItem { Text = "Mudar o nome da área", Icon = new FontIcon { Glyph = "\uE8AC" } };
        rename.Click += (_, _) => _ = RenameAreaAsync(area);
        var delete = new MenuFlyoutItem { Text = "Eliminar área", Icon = new FontIcon { Glyph = "\uE74D" } };
        delete.Click += (_, _) => _ = DeleteAreaAsync(area);
        return new MenuFlyout { Items = { rename, delete } };
    }

    private async Task RenameAreaAsync(Area area)
    {
        var others = ViewModel.Store.Areas.Where(a => a != area).Select(a => a.Name);
        if (await AskNameAsync("Mudar o nome da área", "Guardar", others, area.Name, "Nome da área", "Por exemplo, Casa ou Trabalho") is { } name && name != area.Name)
            ViewModel.Store.RenameArea(area, name);
    }

    private async Task DeleteAreaAsync(Area area)
    {
        var count = ViewModel.Store.Projects.Count(p => p.AreaId == area.Id);
        var message = count == 0
            ? $"A área «{area.Name}» vai ser eliminada."
            : $"A área «{area.Name}» vai ser eliminada. As {count} listas dela ficam, sem área.";
        if (await Dialogs.ConfirmAsync(XamlRoot, "Eliminar a área?", message, "Eliminar"))
            ViewModel.Store.DeleteArea(area);
    }

    /// <summary>Asks for a name and makes an area; null if cancelled.</summary>
    private async Task<Area?> NewAreaAsync()
    {
        if (await AskNameAsync("Nova área", "Criar", ViewModel.Store.Areas.Select(a => a.Name), null, "Nome da área", "Por exemplo, Casa ou Trabalho") is not { } name)
            return null;
        return ViewModel.Store.AddArea(name);
    }

    // "Mover para área": the areas there are, "Sem área" and a new one. Filled each time the menu opens.
    private void FillAreaMenu(MenuFlyoutSubItem menu, Func<Project?> target)
    {
        menu.Items.Clear();
        var current = target()?.AreaId;

        MenuFlyoutItem Choice(string text, Area? area, string glyph)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = area?.Id == current && (area is not null || current is null) ? "\uE73E" : glyph } };
            item.Click += (_, _) =>
            {
                if (target() is { } project)
                    project.AreaId = area?.Id;
            };
            return item;
        }

        menu.Items.Add(Choice("Sem área", null, "\uE7B8"));
        foreach (var area in ViewModel.Store.Areas)
            menu.Items.Add(Choice(area.Name, area, "\uE80F"));
        menu.Items.Add(new MenuFlyoutSeparator());
        var create = new MenuFlyoutItem { Text = "Nova área…", Icon = new FontIcon { Glyph = "\uE710" } };
        create.Click += async (_, _) =>
        {
            if (await NewAreaAsync() is { } area && target() is { } project)
                project.AreaId = area.Id;
        };
        menu.Items.Add(create);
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
        StyleItem(item, entry);
        entry.PropertyChanged += OnListEntryChanged;
        AllowDrops(item);
        return item;
    }

    private void OnListEntryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ListEntry entry || !_listItems.TryGetValue(entry, out var item))
            return;
        // A list moved to another area (or out of one) goes to its place in the menu.
        if (e.PropertyName == nameof(ListEntry.AreaId))
        {
            SyncListItems();
            return;
        }
        Describe(item, entry);
        if (e.PropertyName is nameof(ListEntry.Icon) or nameof(ListEntry.Color))
            StyleItem(item, entry);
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
        AutomationProperties.SetName(item, entry.Name);
        AutomationProperties.SetHelpText(item, entry.ProgressText);
        ToolTipService.SetToolTip(item, $"{entry.Name} · {entry.ProgressText}");
    }

    // The menu entry's icon, in the list's colour if it has one, and the entry itself washed with that
    // colour. The icon is made once and changed in place, never swapped for a new one (a Foreground set
    // to null would hide it, so without a colour the value is cleared instead).
    private static void StyleItem(NavigationViewItem item, ListEntry entry)
    {
        if (item.Icon is not FontIcon icon)
        {
            icon = new FontIcon { FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets") };
            item.Icon = icon;
        }
        icon.Glyph = entry.Icon;
        if (ListStyleMenu.BrushOf(entry.Project) is { } brush)
            icon.Foreground = brush;
        else
            icon.ClearValue(IconElement.ForegroundProperty);

        if (Ui.Tint(entry.Color, 22) is { } wash)
            item.Background = wash;
        else
            item.ClearValue(Control.BackgroundProperty);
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
        var area = new MenuFlyoutSubItem { Text = "Mover para área", Icon = new FontIcon { Glyph = "\uE80F" } };
        menu.Items.Add(area);
        menu.Opening += (_, _) =>
        {
            FillAreaMenu(area, () => project);
            ListStyleMenu.Sync(menu.Items, project);
        };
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

    private Task<string?> AskListNameAsync(string title, string action, Project? renaming, string? suggestion = null) =>
        AskNameAsync(title, action, ViewModel.Store.Projects.Where(p => p != renaming).Select(p => p.Name), renaming?.Name ?? suggestion, "Nome da lista", "Por exemplo, Casa ou Trabalho");

    /// <summary>
    /// The name dialog, for a list, an area or a heading. The button only turns on for a name that can
    /// be used (one that none of <paramref name="others"/> has), and a name that can't says why. Null if cancelled.
    /// </summary>
    private async Task<string?> AskNameAsync(string title, string action, IEnumerable<string> others, string? suggestion, string fieldName, string placeholder)
    {
        var taken = others.ToList();
        var initial = ListNames.Clean(suggestion ?? "");
        if (initial.Length > ListNames.MaxLength)
            initial = initial[..ListNames.MaxLength];
        var box = new TextBox
        {
            Text = initial,
            PlaceholderText = placeholder,
            MaxLength = ListNames.MaxLength,
        };
        AutomationProperties.SetName(box, fieldName);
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
            var problem = ListNames.Check(box.Text, taken);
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
