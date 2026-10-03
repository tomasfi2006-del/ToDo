using System.Numerics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Teta.Models;
using Teta.Tasks;
using Teta.ViewModels;
using Windows.UI.Core;
using VirtualKey = Windows.System.VirtualKey;

namespace Teta;

public sealed partial class MainPage : Page
{
    // Below this content width the details pane takes the list's place instead of sitting beside it.
    private const double SideBySideWidth = 860;
    private const double PaneWidth = 380;

    private readonly DispatcherQueueTimer _noticeTimer;
    private readonly DispatcherQueueTimer _warmUpTimer;
    private TaskDetailsPane? _details;
    private BulkPane? _bulk;
    private AssistantPane? _assistant;

    public MainViewModel ViewModel { get; } = new(App.Store);

    public MainPage()
    {
        InitializeComponent();

        _noticeTimer = DispatcherQueue.CreateTimer();
        _noticeTimer.Interval = TimeSpan.FromSeconds(5);
        _noticeTimer.IsRepeating = false;
        _noticeTimer.Tick += (_, _) => ViewModel.IsNoticeOpen = false;

        // Build the composer just after the first frame, so the first Ctrl+N opens it instantly
        // without slowing the start.
        _warmUpTimer = DispatcherQueue.CreateTimer();
        _warmUpTimer.Interval = TimeSpan.FromMilliseconds(250);
        _warmUpTimer.IsRepeating = false;
        _warmUpTimer.Tick += (_, _) =>
        {
            LoadComposer();
            EnsureDetails();
        };
        Loaded += (_, _) =>
        {
            ApplyViewState();
            _warmUpTimer.Start();
        };

        ViewModel.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(MainViewModel.View) or nameof(MainViewModel.IsSearching):
                    ApplyViewState();
                    SyncNavSelection();
                    break;
                case nameof(MainViewModel.CurrentProject):
                    SyncNavSelection();
                    UpdateHeaderIcon();
                    break;
                // The selection was dropped from the pane (✕, Apagar): the list follows.
                case nameof(MainViewModel.SelectionCount):
                    if (ViewModel.SelectionCount == 0 && TaskList.SelectedItems.Count > 1)
                        TaskList.SelectedItem = null;
                    // Two or more tasks selected: the pane for them takes the place.
                    if (ViewModel.IsMultiSelect)
                        ViewModel.IsAssistantOpen = false;
                    ArrangePanes();
                    break;
                case nameof(MainViewModel.IsNoticeOpen) when ViewModel.IsNoticeOpen:
                    _noticeTimer.Stop();
                    _noticeTimer.Start();
                    break;
            }
        };
        // A reminder that comes due shows above the list; a clicked notification opens its task.
        App.Reminders.Due += (_, item) => ViewModel.ShowReminder(item);
        App.Reminders.Opened += (_, item) =>
        {
            EnsureDetails();
            ViewModel.OpenTask(item);
            (App.Window as MainWindow)?.BringToFront();
        };

        ViewModel.Composer.Draft.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TaskDraft.When))
                SyncWhenChips();
        };
        ViewModel.Editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EditorViewModel.IsOpen))
                OnEditorOpenChanged();
        };
        ContentRoot.SizeChanged += (_, _) => ArrangePanes();

        InitializeLists();
        Nav.SelectedItem = TodayItem;
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem item && !IsOnScreen(item))
            Show(item);
    }

    private void Nav_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (ReferenceEquals(args.InvokedItemContainer, NewListItem))
            _ = NewListAsync(open: true);
        else if (ReferenceEquals(args.InvokedItemContainer, AssistantItem))
            ToggleAssistant();
        else if (ReferenceEquals(args.InvokedItemContainer, AppearanceItem))
            _ = ShowAppearanceAsync();
        else if (ReferenceEquals(args.InvokedItemContainer, TagsItem))
            _ = Dialogs.ShowAsync(new TagsDialog(ViewModel) { XamlRoot = XamlRoot });
        // Picking the list that's still selected under the search results goes back to it.
        else if (ViewModel.IsSearching && args.InvokedItemContainer is NavigationViewItem item && ReferenceEquals(item, Nav.SelectedItem))
            Show(item);
    }

    private void Show(NavigationViewItem item)
    {
        switch (item.Tag)
        {
            case string tag when Enum.TryParse<ViewKind>(tag, out var view):
                ViewModel.Navigate(view);
                break;
            case ListEntry entry:
                ViewModel.Navigate(ViewKind.Project, entry.Project);
                break;
        }
    }

    // The item is the list on screen, not hidden by search results.
    private bool IsOnScreen(NavigationViewItem item) =>
        !ViewModel.IsSearching && ReferenceEquals(item, NavItemFor(ViewModel.View, ViewModel.CurrentProject));

    private NavigationViewItem? NavItemFor(ViewKind view, Project? project)
    {
        if (view == ViewKind.Project)
            return _listItems.FirstOrDefault(p => p.Key.Project == project).Value;
        var tag = view.ToString();
        return Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => i.Tag as string == tag);
    }

    // The menu follows the list on screen when code changes it (the notice's "Ver", a deleted list).
    private void SyncNavSelection()
    {
        if (NavItemFor(ViewModel.View, ViewModel.CurrentProject) is { } item && !ReferenceEquals(Nav.SelectedItem, item))
            Nav.SelectedItem = item;
    }

    // One visual state per list (see ViewStates in the XAML) colours the header icon. Rows in one
    // of the user's lists say when, instead of which list; the selector must know before they change.
    private void ApplyViewState()
    {
        ((RowTemplateSelector)Resources["RowSelector"]).InList = ViewModel.IsProjectView;
        VisualStateManager.GoToState(Nav, ViewModel.IsSearching ? "Search" : ViewModel.View.ToString(), false);
        VisualStateManager.GoToState(this, ViewModel.IsSearching ? "Search" : ViewModel.View.ToString(), false);
        UpdateHeaderIcon();
    }

    // The header icon of one of the user's lists has the list's colour, or the accent colour without one,
    // and the list itself is washed with that colour, faintly.
    private void UpdateHeaderIcon()
    {
        if (!ViewModel.IsProjectView)
        {
            HeaderIcon.ClearValue(IconElement.ForegroundProperty);
            ContentRoot.Background = null;
            return;
        }
        var project = ViewModel.CurrentProject;
        HeaderIcon.Foreground = project is not null && ListStyleMenu.BrushOf(project) is { } brush
            ? brush
            : Ui.Res("AccentTextFillColorPrimaryBrush");
        ContentRoot.Background = project is null ? null : Ui.Tint(project.Color, 7);
    }

    // Headers don't hover or take focus like task rows; every row gets a name for screen readers.
    private void TaskList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue)
            return;
        var container = args.ItemContainer;
        var isTask = args.Item is TodoItem;
        // A heading takes the mouse (its right-click menu, tasks dropped on it), and so does the
        // "Em atraso" heading with its button.
        container.IsHitTestVisible = isTask || args.Item is GroupHeader { IsOverdue: true } or GroupHeader { HeadingId: not null };
        container.IsTabStop = isTask;
        AutomationProperties.SetName(container, args.Item switch
        {
            TodoItem item => Ui.Describe(item),
            GroupHeader header => header.Title,
            _ => "",
        });
    }

    // One task opens in the details pane; two or more (Ctrl+click, Shift+click) switch it to
    // acting on all of them. A row that leaves the list (moved elsewhere) loses its selection,
    // but the details pane stays on it.
    private void TaskList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        foreach (var header in TaskList.SelectedItems.OfType<GroupHeader>().ToList())
            TaskList.SelectedItems.Remove(header);
        var tasks = TaskList.SelectedItems.OfType<TodoItem>().ToList();
        if (tasks.Count >= 2)
        {
            EnsureBulk();
            ViewModel.SetSelection(tasks);
        }
        else
        {
            ViewModel.SetSelection(tasks);
            // Ctrl or Shift is building a selection: don't open the task (in a narrow window the
            // pane would hide the list being picked from).
            if (tasks is [var item] && e.AddedItems.Contains(item) && !IsDown(VirtualKey.Control) && !IsDown(VirtualKey.Shift))
            {
                EnsureDetails();
                ViewModel.Select(item);
            }
        }
        ArrangePanes();
    }

    private BulkPane EnsureBulk()
    {
        if (_bulk is null)
        {
            _bulk = new BulkPane(ViewModel)
            {
                Visibility = Visibility.Collapsed,
                CreateList = () => NewListAsync(open: false),
            };
            ContentRoot.Children.Add(_bulk);
        }
        return _bulk;
    }

    // The menu's "Assistente" opens the pane, or closes it if it's open. It takes the details
    // pane's place, so the task open there is closed first.
    private void ToggleAssistant()
    {
        if (ViewModel.IsAssistantOpen)
        {
            CloseAssistant();
            return;
        }
        ViewModel.Editor.Close();
        ViewModel.ClearSelection();
        EnsureAssistant();
        ViewModel.IsAssistantOpen = true;
        ArrangePanes();
        // After the pane is on screen, so the box can take the focus.
        DispatcherQueue.TryEnqueue(() => _assistant?.FocusInput());
    }

    private void CloseAssistant()
    {
        ViewModel.IsAssistantOpen = false;
        ArrangePanes();
        NewTaskButton.Focus(FocusState.Programmatic);
    }

    private AssistantPane EnsureAssistant()
    {
        if (_assistant is null)
        {
            _assistant = new AssistantPane(ViewModel)
            {
                Visibility = Visibility.Collapsed,
                Close = CloseAssistant,
            };
            ContentRoot.Children.Add(_assistant);
        }
        return _assistant;
    }

    private void OnEditorOpenChanged()
    {
        var hadFocus = _details is not null && Contains(_details, FocusManager.GetFocusedElement(XamlRoot) as DependencyObject);
        // A task opened in the pane takes the assistant's place.
        if (ViewModel.Editor.IsOpen)
            ViewModel.IsAssistantOpen = false;
        ArrangePanes();
        // Closing for a selection of several tasks keeps that selection.
        if (ViewModel.Editor.IsOpen || ViewModel.IsMultiSelect)
            return;
        TaskList.SelectedItem = null;
        // Closing the pane from inside it (Esc, ✕, Apagar) shouldn't leave the focus nowhere.
        if (hadFocus)
            NewTaskButton.Focus(FocusState.Programmatic);
    }

    private static bool Contains(DependencyObject container, DependencyObject? element)
    {
        for (; element is not null; element = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element))
            if (ReferenceEquals(element, container))
                return true;
        return false;
    }

    private TaskDetailsPane EnsureDetails()
    {
        if (_details is null)
        {
            _details = new TaskDetailsPane(ViewModel)
            {
                Visibility = Visibility.Collapsed,
                CreateList = () => NewListAsync(open: false),
                ConvertToList = task => ConvertToListAsync(task),
            };
            ContentRoot.Children.Add(_details);
            ArrangePanes();
        }
        return _details;
    }

    // Side by side when there's room; otherwise the pane takes the list's place, so they never overlap.
    private void ArrangePanes()
    {
        var bulk = ViewModel.IsMultiSelect && _bulk is not null;
        var details = !bulk && ViewModel.Editor.IsOpen && _details is not null;
        var assistant = ViewModel.IsAssistantOpen && _assistant is not null;
        var narrow = ContentRoot.ActualWidth < SideBySideWidth;
        Place(_details, details, narrow);
        Place(_bulk, bulk, narrow);
        Place(_assistant, assistant, narrow);
        ListArea.Visibility = Ui.Visible(!((details || bulk || assistant) && narrow));
    }

    private static void Place(FrameworkElement? pane, bool open, bool narrow)
    {
        if (pane is null)
            return;
        pane.Visibility = Ui.Visible(open);
        Grid.SetColumn(pane, narrow ? 0 : 1);
        Grid.SetColumnSpan(pane, narrow ? 2 : 1);
        pane.Width = narrow ? double.NaN : PaneWidth;
    }

    private void Check_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TodoItem item)
            ViewModel.ToggleDone(item);
    }

    private void Favorite_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TodoItem item)
            ViewModel.ToggleFavorite(item);
    }

    private void LogbookFilterAll_Click(object sender, RoutedEventArgs e) => ViewModel.SetLogbookFilterAll();
    private void LogbookFilterToday_Click(object sender, RoutedEventArgs e) => ViewModel.SetLogbookFilterToday();
    private void LogbookFilterYesterday_Click(object sender, RoutedEventArgs e) => ViewModel.SetLogbookFilterYesterday();

    // Checked and Unchecked, so a screen reader's toggle works like a click. When the chip only
    // follows the view model (another tag picked, the bar rebuilt), the two already agree.
    private void TagChip_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { DataContext: TagChip chip } button && (button.IsChecked == true) != chip.IsActive)
            ViewModel.SelectTag(chip);
    }

    private async void EmptyTrash_Click(object sender, RoutedEventArgs e)
    {
        var count = ViewModel.TrashCount;
        var what = count == 1 ? "A tarefa no lixo vai ser apagada" : $"As {count} tarefas no lixo vão ser apagadas";
        if (await Dialogs.ConfirmAsync(XamlRoot, "Esvaziar o lixo?", $"{what} e não podem ser recuperadas.", "Esvaziar"))
            ViewModel.EmptyTrash();
    }

    private void NewTask_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        OpenComposer();
        args.Handled = true;
    }

    private void NewTask_Click(object sender, RoutedEventArgs e) => OpenComposer();

    private void OpenComposer()
    {
        ViewModel.OpenComposer();
        LoadComposer();
        // Focus once it's laid out; focusing also scrolls it into view.
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => ComposerTitle?.Focus(FocusState.Programmatic));
    }

    private bool _composerAnimated;

    private void LoadComposer()
    {
        _warmUpTimer.Stop();
        if (!_composerAnimated && Composer is UIElement composer)
        {
            _composerAnimated = true;
            AnimateShowing(composer);
        }
        SyncWhenChips();
    }

    // A short fade and slide down each time the element appears. Only on showing: fading out
    // while the list below has already moved up would draw one over the other.
    private static void AnimateShowing(UIElement element)
    {
        var compositor = ElementCompositionPreview.GetElementVisual(element).Compositor;
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.Target = "Opacity";
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1);
        fade.Duration = TimeSpan.FromMilliseconds(160);
        var slide = compositor.CreateVector3KeyFrameAnimation();
        slide.Target = "Translation";
        slide.InsertKeyFrame(0, new Vector3(0, -8, 0));
        slide.InsertKeyFrame(1, Vector3.Zero);
        slide.Duration = TimeSpan.FromMilliseconds(160);
        var show = compositor.CreateAnimationGroup();
        show.Add(fade);
        show.Add(slide);
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        ElementCompositionPreview.SetImplicitShowAnimation(element, show);
    }

    private void CloseComposer(bool discard)
    {
        if (discard)
            ViewModel.DiscardComposer();
        else
            ViewModel.CloseComposer();
        NewTaskButton.Focus(FocusState.Programmatic);
    }

    private void CreateTask(bool keepOpen)
    {
        if (!ViewModel.Create(keepOpen))
            return;
        if (keepOpen)
            ComposerTitle?.Focus(FocusState.Programmatic);
        else
            NewTaskButton.Focus(FocusState.Programmatic);
    }

    // Ctrl+Enter creates from anywhere in the composer, before a text box can take the key.
    private void Composer_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && IsDown(VirtualKey.Control))
        {
            CreateTask(keepOpen: false);
            e.Handled = true;
        }
    }

    private void ComposerBackdrop_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, ComposerModal))
        {
            CloseComposer(discard: false);
            e.Handled = true;
        }
    }

    // Escape bubbles up here only if nothing inside (an open calendar, say) used it first.
    private void Composer_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            CloseComposer(discard: false);
            e.Handled = true;
        }
    }

    private void SingleLine_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            var keepOpen = IsDown(VirtualKey.Shift);
            CreateTask(keepOpen: keepOpen);
            e.Handled = true;
        }
    }

    private void Create_Click(object sender, RoutedEventArgs e) => CreateTask(keepOpen: false);

    private void Discard_Click(object sender, RoutedEventArgs e) => CloseComposer(discard: true);

    private void ComposerWhen_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag } || !Enum.TryParse<WhenChoice>(tag, out var when))
            return;
        ViewModel.Composer.SetWhen(when);
        if (when == WhenChoice.Date && ViewModel.Composer.Draft.Date is null)
        {
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                if (DatePicker is not null)
                    DatePicker.IsCalendarOpen = true;
            });
        }
    }

    private void ToggleComposerSubtasks_Click(object sender, RoutedEventArgs e)
    {
        var draft = ViewModel.Composer.Draft;
        if (!draft.HasSubtasksSection)
        {
            draft.HasSubtasksSection = true;
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => NewComposerSubtask?.Focus(FocusState.Programmatic));
        }
        else if (draft.Subtasks.Count == 0)
        {
            draft.HasSubtasksSection = false;
        }
        else
        {
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => NewComposerSubtask?.Focus(FocusState.Programmatic));
        }
    }

    private void NewComposerSubtask_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
            return;

        var draft = ViewModel.Composer.Draft;
        if (!string.IsNullOrWhiteSpace(draft.PendingSubtask))
        {
            draft.AddPendingSubtask();
            e.Handled = true;
        }
        else
        {
            CreateTask(keepOpen: false);
            e.Handled = true;
        }
    }

    private void RemoveComposerSubtask_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is DraftSubtaskItem subtask)
            ViewModel.Composer.Draft.Subtasks.Remove(subtask);
    }

    private void SyncWhenChips() { }

    private void ClearDeadline_Click(object sender, RoutedEventArgs e) => ViewModel.Composer.Draft.Deadline = null;

    // The suggestions follow what's typed: tags already in use, not the ones the task has.
    private void TagBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            sender.ItemsSource = TagOps.Suggest(ViewModel.AllTags(), sender.Text, ViewModel.Composer.Draft.Tags);
    }

    // Enter adds the tag typed (or picked); in an empty box it creates the task, as Enter does in the title.
    private void ComposerTag_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var draft = ViewModel.Composer.Draft;
        if (args.ChosenSuggestion is string chosen)
            draft.PendingTag = chosen;
        if (string.IsNullOrWhiteSpace(draft.PendingTag))
        {
            CreateTask(keepOpen: true);
            return;
        }
        draft.AddPendingTag();
        sender.ItemsSource = null;
    }

    private void RemoveTag_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TagLabel tag)
            ViewModel.Composer.Draft.Tags = TagText.Remove(ViewModel.Composer.Draft.Tags, tag.Name);
    }

    private void ClearComposerReminder_Click(object sender, RoutedEventArgs e) => ViewModel.Composer.Draft.Reminder = null;

    private void ComposerRepeatMenu_Opening(object sender, object e) =>
        RepeatMenu.Fill((MenuFlyout)sender, ViewModel.Composer.Draft.Repeat, repeat => ViewModel.Composer.Draft.Repeat = repeat);

    private void ComposerListMenu_Opening(object sender, object e) =>
        ListMenu.Fill(
            (MenuFlyout)sender,
            ViewModel.Store.Projects,
            ViewModel.Composer.Draft.ProjectId,
            project => ViewModel.Composer.Draft.ProjectId = project?.Id,
            () => NewListAsync(open: false));

    private void AddChecklist_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Composer.Draft.Checklists.Add(new DraftChecklist());
        // Straight to the new checklist's title, once it's laid out.
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (ComposerChecklists?.ContainerFromIndex(ComposerChecklists.Items.Count - 1) is DependencyObject block)
                Ui.FocusTagged(block, "Title");
        });
    }

    private void RemoveChecklist_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is DraftChecklist checklist)
            ViewModel.Composer.Draft.Checklists.Remove(checklist);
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
        if (e.Key != VirtualKey.Enter || (sender as FrameworkElement)?.DataContext is not DraftChecklist checklist)
            return;
        checklist.AddPending();
        e.Handled = true;
    }

    private void RemoveChecklistItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not DraftChecklistItem item)
            return;
        foreach (var checklist in ViewModel.Composer.Draft.Checklists)
            if (checklist.Items.Remove(item))
                return;
    }

    // Ctrl+Z puts back the latest change, unless a text box is there to undo its own typing first.
    private void Undo_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (FocusManager.GetFocusedElement(XamlRoot) is TextBox or AutoSuggestBox)
            return;
        args.Handled = ViewModel.Undo();
    }

    // Ctrl+1 to Ctrl+6: Entrada, Hoje, Próximos, A qualquer altura, Algum dia, Registo.
    private static readonly ViewKind[] NumberedViews =
        [ViewKind.Inbox, ViewKind.Today, ViewKind.Upcoming, ViewKind.Anytime, ViewKind.Someday, ViewKind.Logbook];

    private void GoTo_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        var index = (int)sender.Key - (int)VirtualKey.Number1;
        if (index < 0 || index >= NumberedViews.Length)
            return;
        ViewModel.Navigate(NumberedViews[index]);
        args.Handled = true;
    }

    // With a task or tasks picked in the list: Ctrl+K completes or reopens, Ctrl+D duplicates, Delete trashes, Alt+Up and
    // Alt+Down move it. Typing in a field of a row is left alone.
    private void TaskList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.OriginalSource is TextBox or AutoSuggestBox or PasswordBox)
            return;
        var tasks = TaskList.SelectedItems.OfType<TodoItem>().ToList();
        if (tasks.Count == 0)
            return;

        if (e.Key == VirtualKey.K && IsDown(VirtualKey.Control))
        {
            if (tasks.Count == 1)
                ViewModel.ToggleDone(tasks[0]);
            else
                ViewModel.BulkToggleDone();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.D && IsDown(VirtualKey.Control) && tasks.Count == 1 && !ViewModel.IsTrashView)
        {
            ViewModel.Duplicate(tasks[0]);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Delete && !ViewModel.IsTrashView)
        {
            if (tasks.Count == 1)
                ViewModel.Trash(tasks[0]);
            else
                ViewModel.BulkTrash();
            e.Handled = true;
        }
        else if (e.Key is VirtualKey.Up or VirtualKey.Down && IsDown(VirtualKey.Menu) && tasks.Count == 1)
        {
            MoveByKey(tasks[0], e.Key == VirtualKey.Up ? -1 : 1);
            e.Handled = true;
        }
    }

    // Puts the task one place up (-1) or down (1) among the tasks next to it in its section.
    private void MoveByKey(TodoItem item, int step)
    {
        if (!ViewModel.CanReorder)
            return;
        var passed = Neighbour(item, step, [item]);
        if (passed is null)
            return;
        var beyond = Neighbour(passed, step, [item]);
        if (step < 0)
            ViewModel.MoveTasks([item], beyond, passed);
        else
            ViewModel.MoveTasks([item], passed, beyond);
    }

    private void RescheduleOverdue_Click(object sender, RoutedEventArgs e) => ViewModel.RescheduleOverdue();

    private void OpenReminder_Click(object sender, RoutedEventArgs e)
    {
        EnsureDetails();
        ViewModel.OpenReminder();
    }

    private void NoticeAction_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.RunNoticeAction() is { } target)
            ViewModel.Navigate(target.View, target.Project);
    }

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
}
