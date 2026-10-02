using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Teta.Models;
using Teta.ViewModels;
using Windows.System;

namespace Teta;

public sealed partial class MainPage : Page
{
    private readonly Dictionary<Project, (TextBlock Name, TextBlock Progress)> _projectLabels = [];
    private bool _rebuildingNav;

    public MainViewModel ViewModel { get; } = new(App.Store);

    public MainPage()
    {
        InitializeComponent();

        App.Store.Projects.CollectionChanged += (_, _) => BuildProjectItems();
        App.Store.Changed += (_, _) => UpdateProjectLabels();
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsQuickEntryOpen) && ViewModel.IsQuickEntryOpen)
                DispatcherQueue.TryEnqueue(() => QuickEntryBox.Focus(FocusState.Programmatic));
        };

        BuildProjectItems();
        Nav.SelectedItem = TodayItem;
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        // Rebuilding the list items re-selects the open list; that isn't a navigation.
        if (_rebuildingNav)
            return;
        switch ((args.SelectedItem as NavigationViewItem)?.Tag)
        {
            case Project project:
                ViewModel.Navigate(ViewKind.Project, project);
                break;
            case string tag when Enum.TryParse<ViewKind>(tag, out var view):
                ViewModel.Navigate(view);
                break;
        }
    }

    // Headers in the flat list shouldn't hover or take focus like task rows do.
    private void TaskList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        var isTask = args.Item is TodoItem;
        args.ItemContainer.IsHitTestVisible = isTask;
        args.ItemContainer.IsTabStop = isTask;
    }

    private void Row_Tapped(object sender, TappedRoutedEventArgs e)
    {
        // Clicking into the title box of an open card shouldn't close it.
        for (var element = e.OriginalSource as DependencyObject; element is not null && !ReferenceEquals(element, sender); element = VisualTreeHelper.GetParent(element))
            if (element is TextBox)
                return;

        if ((sender as FrameworkElement)?.DataContext is TodoItem item)
            ViewModel.ToggleExpanded(item);
    }

    private void Title_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            ViewModel.CollapseAll();
            e.Handled = true;
        }
    }

    private void Checklist_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || sender is not TextBox { DataContext: TodoItem item } box)
            return;
        item.AddChecklistItem(box.Text);
        box.Text = "";
        e.Handled = true;
    }

    private void ProjectFlyout_Opening(object sender, object e)
    {
        var flyout = (MenuFlyout)sender;
        if (flyout.Target?.DataContext is not TodoItem item)
            return;

        flyout.Items.Clear();
        var none = new MenuFlyoutItem { Text = "Sem projeto" };
        none.Click += (_, _) => item.ProjectId = null;
        flyout.Items.Add(none);
        if (App.Store.Projects.Count > 0)
            flyout.Items.Add(new MenuFlyoutSeparator());
        foreach (var project in App.Store.Projects)
        {
            var entry = new MenuFlyoutItem { Text = project.Name, Icon = new FontIcon { Glyph = "" } };
            entry.Click += (_, _) => item.ProjectId = project.Id;
            flyout.Items.Add(entry);
        }
    }

    private void QuickEntry_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            ViewModel.CommitQuickEntry();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            ViewModel.CloseQuickEntry();
            e.Handled = true;
        }
    }

    private void QuickEntry_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ViewModel.QuickEntryText))
            ViewModel.CloseQuickEntry();
    }

    private void NewTask_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ViewModel.OpenQuickEntryCommand.Execute(null);
        args.Handled = true;
    }

    private void Escape_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ViewModel.CollapseAll();
        ViewModel.CloseQuickEntry();
    }

    private async void NewProject_Click(object sender, RoutedEventArgs e)
    {
        if (await PromptAsync("Nova lista", "") is { } name)
        {
            var project = App.Store.AddProject(name);
            Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => i.Tag == project);
        }
    }

    private void BuildProjectItems()
    {
        _rebuildingNav = true;
        try
        {
            RebuildProjectItems();
        }
        finally
        {
            _rebuildingNav = false;
        }
    }

    private void RebuildProjectItems()
    {
        var selected = (Nav.SelectedItem as NavigationViewItem)?.Tag as Project;
        foreach (var old in Nav.MenuItems.OfType<NavigationViewItem>().Where(i => i.Tag is Project).ToList())
            Nav.MenuItems.Remove(old);
        _projectLabels.Clear();

        var index = Nav.MenuItems.IndexOf(ProjectsHeader) + 1;
        foreach (var project in App.Store.Projects)
        {
            var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var progress = new TextBlock
            {
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
            };
            Grid.SetColumn(progress, 1);
            var content = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new() { Width = new GridLength(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } } };
            content.Children.Add(name);
            content.Children.Add(progress);

            var item = new NavigationViewItem
            {
                Tag = project,
                Content = content,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Icon = new FontIcon { Glyph = "", Foreground = new SolidColorBrush(MainViewModel.Accent) },
                ContextFlyout = ProjectMenu(project),
            };
            Nav.MenuItems.Insert(index++, item);
            _projectLabels[project] = (name, progress);
            if (project == selected)
                Nav.SelectedItem = item;
        }
        UpdateProjectLabels();
    }

    private void UpdateProjectLabels()
    {
        foreach (var (project, labels) in _projectLabels)
        {
            labels.Name.Text = project.Name;
            labels.Progress.Text = project.ProgressText;
        }
    }

    private MenuFlyout ProjectMenu(Project project)
    {
        var rename = new MenuFlyoutItem { Text = "Mudar o nome", Icon = new FontIcon { Glyph = "" } };
        rename.Click += async (_, _) =>
        {
            if (await PromptAsync("Mudar o nome", project.Name) is { } name)
                project.Name = name;
        };

        var delete = new MenuFlyoutItem { Text = "Eliminar lista", Icon = new FontIcon { Glyph = "" } };
        delete.Click += (_, _) =>
        {
            var wasOpen = ViewModel.Project == project;
            App.Store.DeleteProject(project);
            if (wasOpen)
                Nav.SelectedItem = TodayItem;
        };

        return new MenuFlyout { Items = { rename, delete } };
    }

    private async Task<string?> PromptAsync(string title, string initial)
    {
        var box = new TextBox { Text = initial, PlaceholderText = "Nome", SelectionStart = initial.Length };
        var dialog = new ContentDialog
        {
            Title = title,
            Content = box,
            PrimaryButtonText = "Guardar",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        };
        var result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text) ? box.Text.Trim() : null;
    }
}
