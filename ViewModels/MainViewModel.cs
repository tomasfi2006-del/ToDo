using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Teta.Collections;
using Teta.Models;
using Teta.Persistence;
using Teta.Services;
using Teta.Tasks;

namespace Teta.ViewModels;

/// <summary>What the button on the notice does.</summary>
public enum NoticeAction { None, Show, Undo }

/// <summary>
/// State behind the main page: the list on screen (or the search results), its rows and tags,
/// the user's lists in the menu, the composer and the details pane.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    // Changes to these can move a task between lists; anything else only touches its own row.
    private static readonly HashSet<string> PlacementProperties =
    [
        nameof(TodoItem.When), nameof(TodoItem.ScheduledDate), nameof(TodoItem.IsEvening),
        nameof(TodoItem.IsDone), nameof(TodoItem.CompletedAt), nameof(TodoItem.IsTrashed), nameof(TodoItem.TrashedAt), nameof(TodoItem.ParentId), nameof(TodoItem.Order),
        nameof(TodoItem.ProjectId), nameof(TodoItem.Deadline), nameof(TodoItem.HeadingId),
    ];

    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(150);

    private readonly Dictionary<string, GroupHeader> _headers = [];
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _dayTimer;
    private readonly DispatcherQueueTimer _searchTimer;
    private Dictionary<Guid, (int Done, int Total)> _progress = [];
    private DateOnly _today = PtDates.Today();
    private bool _refreshQueued;
    private readonly UndoStack _undo = new();
    // What the notice on screen undoes when its "Desfazer" is pressed.
    private UndoEntry? _noticeUndo;

    // The tag the list is filtered by, without the '#'.
    private string? _activeTag;

    public MainViewModel(TodoStore store)
    {
        Store = store;
        Composer = new ComposerViewModel(Store.FindProject);
        _dispatcher = DispatcherQueue.GetForCurrentThread();

        // Searching waits for a pause in typing, so each key doesn't rebuild the list.
        _searchTimer = _dispatcher.CreateTimer();
        _searchTimer.Interval = SearchDelay;
        _searchTimer.IsRepeating = false;
        _searchTimer.Tick += (_, _) => RunSearch();

        Title = Glyph = Subtitle = EmptyTitle = EmptyHint = Notice = NoticeActionLabel = Status = SearchText = "";
        Store.ItemAdded += (_, _) => Refresh(reset: false);
        Store.ItemChanged += OnItemChanged;
        Editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EditorViewModel.Item))
                ShowEditorSubtasks();
        };
        Store.ItemsRemoved += (_, _) => Refresh(reset: false);
        Store.Repeated += (_, next) => ShowRepeatedNotice(next);
        // A heading made, renamed or deleted changes the sections of its list.
        Store.Headings.CollectionChanged += (_, _) => { Refresh(reset: true); Editor.RefreshHeadings(); };
        Store.HeadingsChanged += (_, _) => { Refresh(reset: true); Editor.RefreshHeadings(); };
        Editor.Headings = Store.Headings;
        Store.SaveStateChanged += (_, _) => DescribeStatus();
        Store.Projects.CollectionChanged += OnProjectsChanged;
        // Chips are drawn with the tags' colours and names: draw the rows again.
        Store.TagsChanged += (_, _) => Refresh(reset: true);
        SyncLists();

        // Checked every minute rather than timed for midnight, so waking from sleep is caught too.
        _dayTimer = _dispatcher.CreateTimer();
        _dayTimer.Interval = TimeSpan.FromMinutes(1);
        _dayTimer.Tick += (_, _) =>
        {
            if (PtDates.Today() != _today)
                Refresh(reset: false);
        };
        _dayTimer.Start();

        View = ViewKind.Today;
        Composer.Draft.Clear(TaskDraft.DefaultFor(View));
        Describe(_today, 0);
        _ = InitializeAsync();
    }

    public TodoStore Store { get; }

    public ComposerViewModel Composer { get; }

    /// <summary>The details pane; its <see cref="EditorViewModel.Item"/> is the selected task.</summary>
    public EditorViewModel Editor { get; } = new();

    /// <summary>Flat list of <see cref="GroupHeader"/> and <see cref="TodoItem"/> rows.</summary>
    public RowCollection<object> Rows { get; } = [];

    /// <summary>The user's own lists, for the side menu.</summary>
    public ObservableCollection<ListEntry> Lists { get; } = [];

    /// <summary>The tags in the list on screen, for the bar above it.</summary>
    public ObservableCollection<TagChip> Tags { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTrashView), nameof(IsProjectView), nameof(IsLogbookView), nameof(CanAddTasks), nameof(CanReorder))]
    public partial ViewKind View { get; set; }

    /// <summary>The list on screen when <see cref="View"/> is <see cref="ViewKind.Project"/>.</summary>
    [ObservableProperty]
    public partial Project? CurrentProject { get; set; }

    /// <summary>What's in the search box. Results come a moment after typing stops.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; }

    /// <summary>Search results are on screen instead of <see cref="View"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTrashView), nameof(IsProjectView), nameof(IsLogbookView), nameof(CanAddTasks), nameof(CanReorder))]
    public partial bool IsSearching { get; set; }

    /// <summary>The Trash is on screen.</summary>
    public bool IsTrashView => View == ViewKind.Trash && !IsSearching;

    /// <summary>One of the user's own lists is on screen.</summary>
    public bool IsProjectView => View == ViewKind.Project && !IsSearching;

    /// <summary>The Logbook is on screen.</summary>
    public bool IsLogbookView => View == ViewKind.Logbook && !IsSearching;

    /// <summary>The day filter for the Logbook.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLogbookDateFilter), nameof(LogbookFilterMode))]
    public partial DateTimeOffset? LogbookDate { get; set; }

    public DateOnly? LogbookDayFilter => DateConvert.ToDay(LogbookDate);

    public bool HasLogbookDateFilter => LogbookDayFilter is not null;

    public int LogbookFilterMode => LogbookDayFilter switch
    {
        null => 0,
        var d when d == _today => 1,
        var d when d == _today.AddDays(-1) => 2,
        _ => 3,
    };

    partial void OnLogbookDateChanged(DateTimeOffset? value) => Refresh(reset: false);

    public void SetLogbookFilterAll() => LogbookDate = null;
    public void SetLogbookFilterToday() => LogbookDate = DateConvert.ToOffset(_today);
    public void SetLogbookFilterYesterday() => LogbookDate = DateConvert.ToOffset(_today.AddDays(-1));

    /// <summary>"Nova tarefa" fits what's on screen: not the Trash, not search results.</summary>
    public bool CanAddTasks => View != ViewKind.Trash && !IsSearching;

    /// <summary>The list on screen has tags to filter by.</summary>
    [ObservableProperty]
    public partial bool HasTags { get; set; }

    /// <summary>How many tasks are in the trash, for "Esvaziar lixo".</summary>
    [ObservableProperty]
    public partial int TrashCount { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string Glyph { get; set; }

    [ObservableProperty]
    public partial string Subtitle { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial string EmptyTitle { get; set; }

    [ObservableProperty]
    public partial string EmptyHint { get; set; }

    [ObservableProperty]
    public partial int FavoritesCount { get; set; }

    [ObservableProperty]
    public partial int InboxCount { get; set; }

    [ObservableProperty]
    public partial int TodayCount { get; set; }

    /// <summary>Where a new task went, when that isn't the list on screen.</summary>
    [ObservableProperty]
    public partial string Notice { get; set; }

    [ObservableProperty]
    public partial bool IsNoticeOpen { get; set; }

    /// <summary>The list <see cref="Notice"/> refers to.</summary>
    public ViewKind NoticeView { get; private set; }

    /// <summary>The user's list <see cref="Notice"/> refers to, when <see cref="NoticeView"/> is <see cref="ViewKind.Project"/>.</summary>
    public Project? NoticeProject { get; private set; }

    public NoticeAction NoticeAction { get; private set; }

    /// <summary>The notice's button, or empty for none.</summary>
    [ObservableProperty]
    public partial string NoticeActionLabel { get; set; }

    /// <summary>A problem with the data file, if any.</summary>
    [ObservableProperty]
    public partial string Status { get; set; }

    [ObservableProperty]
    public partial bool IsStatusOpen { get; set; }

    [ObservableProperty]
    public partial InfoBarSeverity StatusSeverity { get; set; }

    /// <summary>Shows a list; for <see cref="ViewKind.Project"/>, the user's list <paramref name="project"/>.</summary>
    public void Navigate(ViewKind view, Project? project = null)
    {
        if (view == ViewKind.Project && (project is null || !Store.Projects.Contains(project)))
            view = ViewKind.Today;
        // The draft is kept: opening the composer again brings it back.
        Composer.IsOpen = false;
        Editor.Close();
        _activeTag = null;
        ClearSearch();
        // The view first: the menu follows each change, and the old view with the new list
        // would briefly select the old item.
        View = view;
        CurrentProject = view == ViewKind.Project ? project : null;
        if (view != ViewKind.Logbook)
            LogbookDate = null;
        Refresh(reset: true);
    }

    /// <summary>Shows the list a task is in and opens it in the details pane (a reminder was clicked).</summary>
    public void OpenTask(TodoItem item)
    {
        var today = PtDates.Today();
        Navigate(item.IsTrashed ? ViewKind.Trash
            : TaskViews.IsInLogbook(item, today) ? ViewKind.Logbook
            : TaskViews.ViewOf(item, today));
        Select(item);
    }

    /// <summary>The reminders given and not yet looked at, the latest last.</summary>
    private readonly List<TodoItem> _reminded = [];

    /// <summary>The bar above the list that says which reminders came due. It stays until closed.</summary>
    [ObservableProperty]
    public partial bool IsReminderOpen { get; set; }

    [ObservableProperty]
    public partial string ReminderText { get; set; } = "";

    /// <summary>A reminder came due.</summary>
    public void ShowReminder(TodoItem item)
    {
        _reminded.Remove(item);
        _reminded.Add(item);
        ReminderText = string.Join(" · ", _reminded.Select(i => i.DisplayTitle));
        IsReminderOpen = true;
    }

    /// <summary>"Abrir" on the reminder bar: opens the latest one.</summary>
    public void OpenReminder()
    {
        var item = _reminded.LastOrDefault();
        IsReminderOpen = false;
        if (item is not null && Store.Items.Contains(item))
            OpenTask(item);
    }

    partial void OnIsReminderOpenChanged(bool value)
    {
        if (!value)
            _reminded.Clear();
    }

    /// <summary>Opens a task in the details pane.</summary>
    public void Select(TodoItem item)
    {
        Composer.IsOpen = false;
        Editor.Item = item;
    }

    public void CloseEditor() => Editor.Close();

    /// <summary>The tasks picked together (Ctrl+click, Shift+click). With two or more, the pane acts on all of them.</summary>
    public IReadOnlyList<TodoItem> SelectedItems { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMultiSelect))]
    public partial int SelectionCount { get; set; }

    public bool IsMultiSelect => SelectionCount >= 2;

    /// <summary>"3 tarefas".</summary>
    [ObservableProperty]
    public partial string SelectionTitle { get; set; } = "";

    /// <summary>"Concluir as tarefas", or "Reabrir as tarefas" when all are done.</summary>
    [ObservableProperty]
    public partial string BulkDoneLabel { get; set; } = "";

    /// <summary>"Marcar como favorito", or "Tirar dos favoritos" when all are favorited.</summary>
    [ObservableProperty]
    public partial string BulkFavoriteLabel { get; set; } = "";

    /// <summary>The "Quando" the selected tasks share, if they share one.</summary>
    [ObservableProperty]
    public partial WhenChoice? SelectionWhen { get; set; }

    /// <summary>The list the selected tasks share ("Sem lista", a name, or "Várias listas").</summary>
    [ObservableProperty]
    public partial string SelectionProjectLabel { get; set; } = "";

    /// <summary>Every tag any selected task has.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<TagLabel> SelectionTags { get; set; } = [];

    /// <summary>The page reports the tasks selected in the list.</summary>
    public void SetSelection(IReadOnlyList<TodoItem> items)
    {
        SelectedItems = items;
        SelectionCount = items.Count;
        if (IsMultiSelect)
        {
            // The pane switches to acting on all of them.
            Composer.IsOpen = false;
            Editor.Close();
        }
        DescribeSelection();
    }

    public void ClearSelection() => SetSelection([]);

    public void BulkToggleDone()
    {
        var done = !BulkOps.AllDone(SelectedItems);
        _undo.Remember(done ? "Tarefas concluídas." : "Tarefas reabertas.", Family(SelectedItems));
        BulkOps.SetDone(Store.Items, SelectedItems, done, DateTimeOffset.Now);
        DescribeSelection();
    }

    public void BulkToggleFavorite()
    {
        BulkOps.SetFavorite(SelectedItems, !BulkOps.AllFavorite(SelectedItems));
        DescribeSelection();
    }

    public void BulkChoose(WhenChoice choice)
    {
        _undo.Remember("Dia das tarefas mudado.", SelectedItems);
        BulkOps.Choose(SelectedItems, choice, null, PtDates.Today());
        DescribeSelection();
    }

    public void BulkProject(Project? project)
    {
        _undo.Remember("Lista das tarefas mudada.", Family(SelectedItems));
        BulkOps.AssignProject(Store.Items, SelectedItems, project?.Id);
        DescribeSelection();
    }

    public void BulkAddTag(string tag)
    {
        BulkOps.AddTag(SelectedItems, tag);
        TagsEdited();
        DescribeSelection();
    }

    public void BulkRemoveTag(string tag)
    {
        BulkOps.RemoveTag(SelectedItems, tag);
        TagsEdited();
        DescribeSelection();
    }

    /// <summary>Sends every selected task to the trash, with one "Desfazer" for all.</summary>
    public void BulkTrash()
    {
        TrashWithUndo(SelectedItems);
        ClearSelection();
    }

    private void DescribeSelection()
    {
        var items = SelectedItems;
        SelectionTitle = items.Count == 1 ? "1 tarefa" : $"{items.Count} tarefas";
        BulkDoneLabel = BulkOps.AllDone(items) ? "Reabrir as tarefas" : "Concluir as tarefas";
        BulkFavoriteLabel = BulkOps.AllFavorite(items) ? "Tirar dos favoritos" : "Marcar como favorito";
        SelectionWhen = items.Count == 0 ? null : BulkOps.CommonChoice(items, PtDates.Today());
        SelectionProjectLabel = items.Select(i => i.ProjectId).Distinct().Count() > 1
            ? "Várias listas"
            : Store.FindProject(BulkOps.CommonProject(items))?.Name ?? "Sem lista";
        SelectionTags = BulkOps.TagsOf(items).Select(t => new TagLabel(t)).ToList();
    }

    /// <summary>Tasks can be dragged into another order in what's on screen.</summary>
    public bool CanReorder => TaskOrder.CanReorder(View) && !IsSearching;

    /// <summary>Puts dragged tasks between two rows (either may be null at the ends), keeping their own order.</summary>
    public void MoveTasks(IReadOnlyList<TodoItem> items, TodoItem? after, TodoItem? before)
    {
        _undo.Remember("Ordem mudada.", items);
        foreach (var item in TaskOrder.Sort(items))
        {
            TaskOrder.Place(Store.Items, item, after, before);
            after = item;
        }
    }

    /// <summary>Drops tasks on a list in the side menu: a "Quando", one of the user's lists, or the Trash.</summary>
    public void DropOn(IReadOnlyList<TodoItem> items, ViewKind view, Project? project)
    {
        if (items.Count == 0 || !TaskOrder.Accepts(view))
            return;
        if (Editor.Item is { } open && items.Contains(open) && view == ViewKind.Trash)
            Editor.Close();
        if (view == ViewKind.Trash)
        {
            TrashWithUndo(items);
            return;
        }
        _undo.Remember(items.Count == 1 ? "Tarefa movida." : "Tarefas movidas.", Family(items));
        TaskOrder.Drop(Store.Items, items, view, project?.Id, PtDates.Today());
        var where = view == ViewKind.Project ? project?.Name ?? "" : TaskViews.Title(view);
        ShowNotice(items.Count == 1 ? $"Tarefa movida para «{where}»." : $"{items.Count} tarefas movidas para «{where}».", NoticeAction.Show, view, project);
    }

    /// <summary>Drops tasks on another task: they become its subtasks where allowed. Returns how many did.</summary>
    public int NestUnder(IReadOnlyList<TodoItem> items, TodoItem parent)
    {
        _undo.Remember("Subtarefa criada.", Family(items).Append(parent));
        var nested = TaskOrder.DropOnTask(Store.Items, items, parent);
        if (nested.Count < items.Count)
            ShowNotice("Uma subtarefa não pode ter subtarefas, nem uma tarefa com subtarefas pode passar a ser uma.", NoticeAction.None, View, CurrentProject);
        return nested.Count;
    }

    /// <summary>The subtasks of the task in the details pane.</summary>
    public RowCollection<TodoItem> EditorSubtasks { get; } = [];

    /// <summary>"Reagendar para hoje": the late tasks go to Today and their deadline becomes today. Returns how many moved.</summary>
    public int RescheduleOverdue()
    {
        var today = PtDates.Today();
        var late = Store.Items.Where(i => TaskViews.IsOverdue(i, today)).ToList();
        if (late.Count == 0)
            return 0;
        var entry = _undo.Remember("Tarefas reagendadas.", late);
        BulkOps.Reschedule(late, today);
        ShowUndoNotice(late.Count == 1 ? "Tarefa reagendada para hoje." : $"{late.Count} tarefas reagendadas para hoje.", entry);
        return late.Count;
    }

    /// <summary>Completes a task (and its open subtasks) or opens it again.</summary>
    public void ToggleDone(TodoItem item)
    {
        _undo.Remember(item.IsDone ? "Tarefa reaberta." : "Tarefa concluída.", Family([item]));
        Subtasks.SetDone(Store.Items, item, !item.IsDone, DateTimeOffset.Now);
    }

    /// <summary>Favorites or unfavorites a task.</summary>
    public void ToggleFavorite(TodoItem item) => item.IsFavorite = !item.IsFavorite;

    /// <summary>Moves a task (with its subtasks) to the trash, with a notice that can undo it.</summary>
    public void Trash(TodoItem item)
    {
        if (Editor.Item == item)
            Editor.Close();
        var entry = _undo.Remember("Tarefa apagada.", Family([item]));
        var subtasks = Subtasks.Trash(Store.Items, item, DateTimeOffset.Now).Count - 1;
        ShowUndoNotice(
            subtasks switch { <= 0 => "Tarefa apagada.", 1 => "Tarefa e a subtarefa dela apagadas.", _ => $"Tarefa e as {subtasks} subtarefas dela apagadas." },
            entry);
    }

    // Trashes the tasks and their subtasks, with a notice that undoes it.
    private void TrashWithUndo(IReadOnlyCollection<TodoItem> items)
    {
        var entry = _undo.Remember("Tarefas apagadas.", Family(items));
        var count = BulkOps.Trash(Store.Items, items, DateTimeOffset.Now).Count;
        ShowUndoNotice(count == 1 ? "Tarefa apagada." : $"{count} tarefas apagadas.", entry);
    }

    // The tasks and their subtasks, each once: what a change to them can touch.
    private IReadOnlyList<TodoItem> Family(IEnumerable<TodoItem> items) =>
        items.SelectMany(i => Subtasks.WithChildren(Store.Items, i)).Distinct().ToList();

    /// <summary>Puts tasks under a heading of their list (null: under none), with an undo.</summary>
    public void AssignHeading(IReadOnlyList<TodoItem> tasks, Heading? heading)
    {
        var entry = _undo.Remember("Cabeçalho mudado.", tasks);
        var moved = HeadingOps.Assign(tasks, heading);
        if (moved.Count == 0)
            _undo.Undo(entry);
    }

    /// <summary>"Duplicar": the task again (with its subtasks), right after it.</summary>
    public void Duplicate(TodoItem item)
    {
        if (!Store.IsReady)
            return;
        var copies = TaskCopy.Duplicate(Store.Items, item, DateTimeOffset.Now);
        foreach (var copy in copies)
            Store.Add(copy);
        ShowNotice(copies.Count == 1 ? "Tarefa duplicada." : "Tarefa duplicada, com as subtarefas.", NoticeAction.None, View, CurrentProject);
    }

    /// <summary>"Transformar em lista": the task becomes the list <paramref name="project"/>, with its subtasks as tasks.</summary>
    public void ConvertToList(TodoItem task, Project project)
    {
        if (Editor.Item == task)
            Editor.Close();
        _undo.Remember("Tarefa transformada em lista.", Family([task]));
        var moved = ProjectOps.FromTask(Store.Items, task, project, DateTimeOffset.Now);
        ShowNotice(
            moved.Count == 0 ? $"Criada a lista «{project.Name}»." : $"Criada a lista «{project.Name}», com {moved.Count} tarefas.",
            NoticeAction.Show, ViewKind.Project, project);
    }

    /// <summary>"Concluir todas": every open task of the list is completed, with one "Desfazer".</summary>
    public void CompleteList(Project project)
    {
        var entry = _undo.Remember("Lista concluída.", Store.Items.Where(i => i.ProjectId == project.Id && TaskViews.IsOpen(i)));
        var done = ProjectOps.CompleteAll(Store.Items, project, DateTimeOffset.Now);
        if (done.Count == 0)
        {
            _undo.Undo(entry);
            ShowNotice("A lista não tem tarefas abertas.", NoticeAction.None, View, CurrentProject);
            return;
        }
        ShowUndoNotice(done.Count == 1 ? "Tarefa concluída." : $"{done.Count} tarefas concluídas.", entry);
    }

    private void ShowUndoNotice(string text, UndoEntry entry)
    {
        _noticeUndo = entry;
        ShowNotice(text, NoticeAction.Undo, View, CurrentProject);
    }

    /// <summary>Ctrl+Z: puts back what the latest change did. False if there is nothing to undo.</summary>
    public bool Undo()
    {
        if (_undo.UndoLatest() is not { } entry)
            return false;
        _noticeUndo = null;
        ShowNotice($"Desfeito: {entry.Label.TrimEnd('.').ToLowerInvariant()}.", NoticeAction.None, View, CurrentProject);
        return true;
    }

    /// <summary>Adds a subtask to <paramref name="parent"/>, where the parent is.</summary>
    public void AddSubtask(TodoItem parent, string title)
    {
        if (!Store.IsReady || string.IsNullOrWhiteSpace(title) || parent.IsSubtask)
            return;
        Store.Add(Subtasks.Create(parent, title, DateTimeOffset.Now));
    }

    /// <summary>Opens the parent of the subtask in the pane.</summary>
    public void SelectParent()
    {
        if (Editor.Item is { } item && Subtasks.ParentOf(Store.Items, item) is { } parent)
            Select(parent);
    }

    public void Restore(TodoItem item)
    {
        if (Editor.Item == item)
            Editor.Close();
        Subtasks.Restore(Store.Items, item);
        var target = TaskViews.IsInLogbook(item, _today) ? ViewKind.Logbook : TaskViews.ViewOf(item, _today);
        ShowNotice($"Tarefa restaurada em «{TaskViews.Title(target)}».", NoticeAction.Show, target);
    }

    public void DeletePermanently(TodoItem item)
    {
        if (Editor.Item == item)
            Editor.Close();
        Store.Remove(Subtasks.WithChildren(Store.Items, item));
    }

    public void EmptyTrash()
    {
        if (Editor.Item?.IsTrashed == true)
            Editor.Close();
        Store.Remove(Store.Items.Where(i => i.IsTrashed).ToList());
    }

    /// <summary>Runs the notice's button. Returns the list to show, if the button was "Ver".</summary>
    public (ViewKind View, Project? Project)? RunNoticeAction()
    {
        IsNoticeOpen = false;
        if (NoticeAction == NoticeAction.Show)
            return (NoticeView, NoticeProject);
        if (NoticeAction == NoticeAction.Undo && _noticeUndo is { } entry)
            _undo.Undo(entry);
        _noticeUndo = null;
        return null;
    }

    /// <summary>Makes a list. Check the name with <see cref="ListNames.Check"/> first.</summary>
    public Project? AddProject(string name) => Store.IsReady ? Store.AddProject(name) : null;

    /// <summary>Renames a list. Check the name with <see cref="ListNames.Check"/> first.</summary>
    public void RenameProject(Project project, string name)
    {
        Store.RenameProject(project, name);
        Composer.RefreshProject();
        if (project == CurrentProject)
            Refresh(reset: false);
    }

    /// <summary>Deletes a list. Its tasks go to the trash, without the list.</summary>
    public void DeleteProject(Project project)
    {
        if (Editor.Item?.ProjectId == project.Id)
            Editor.Close();
        if (Composer.Draft.ProjectId == project.Id)
            Composer.Draft.ProjectId = null;
        if (project == CurrentProject)
            Navigate(ViewKind.Today);

        var name = project.Name;
        var trashed = Store.DeleteProject(project);
        if (trashed == 0)
            ShowNotice($"Lista «{name}» eliminada.", NoticeAction.None, ViewKind.Trash);
        else
            ShowNotice(
                trashed == 1 ? $"Lista «{name}» eliminada. A tarefa dela foi para o Lixo." : $"Lista «{name}» eliminada. As {trashed} tarefas dela foram para o Lixo.",
                NoticeAction.Show,
                ViewKind.Trash);
    }

    /// <summary>Filters the list by a tag; picking the same one again shows everything.</summary>
    public void SelectTag(TagChip chip)
    {
        _activeTag = _activeTag is { } active && SameTag(active, chip.Name) ? null : chip.Name;
        Refresh(reset: false);
    }

    /// <summary>The tags of a task were edited: the bar and the filter follow.</summary>
    public void TagsEdited() => QueueRefresh();

    /// <summary>Every tag in use, most used first, for suggestions.</summary>
    public IReadOnlyList<string> AllTags() => TaskViews.TagsIn(Store.Items);

    /// <summary>Every tag in use with how many tasks have it, for "Gerir etiquetas".</summary>
    public IReadOnlyList<(string Name, int Count)> TagUsage() => TagOps.Usage(Store.Items);

    public void RenameTag(string tag, string name)
    {
        // The filter follows its tag to the new name.
        if (_activeTag is { } active && SameTag(active, tag))
            _activeTag = name.Trim().TrimStart('#');
        Store.RenameTag(tag, name);
    }

    public void SetTagColor(string tag, int color) => Store.SetTagColor(tag, color);

    public void DeleteTag(string tag) => Store.DeleteTag(tag);

    /// <summary>Searches straight away, without waiting for typing to stop (Enter in the box).</summary>
    public void SearchNow()
    {
        _searchTimer.Stop();
        RunSearch();
    }

    public void OpenComposer()
    {
        // The composer belongs to a list, so leave the search results first.
        if (IsSearching)
        {
            ClearSearch();
            Refresh(reset: true);
        }
        // One thing at a time: in a narrow window the pane would hide the composer.
        Editor.Close();
        // An untouched draft follows the list on screen; a started one keeps its choices.
        if (!Composer.Draft.IsDirty)
        {
            Composer.Draft.ProjectId = DefaultProjectId;
            Composer.Draft.When = TaskDraft.DefaultFor(View);
        }
        Composer.Revalidate();
        Composer.IsOpen = true;
    }

    /// <summary>Opens the composer with something dragged onto the window: its title and notes. A draft already started keeps what it has and gets this as notes.</summary>
    public void OpenComposerWith(DroppedTask dropped)
    {
        OpenComposer();
        var draft = Composer.Draft;
        if (string.IsNullOrWhiteSpace(draft.Title))
        {
            draft.Title = dropped.Title;
            draft.Notes = string.IsNullOrWhiteSpace(draft.Notes) ? dropped.Notes : draft.Notes + "\n" + dropped.Notes;
        }
        else
        {
            var extra = string.Join("\n", new[] { dropped.Title, dropped.Notes }.Where(s => s.Length > 0));
            draft.Notes = string.IsNullOrWhiteSpace(draft.Notes) ? extra : draft.Notes + "\n" + extra;
        }
        Composer.Revalidate();
    }

    /// <summary>Makes a task of each thing dragged onto the window (files, say), where the list on screen puts new tasks.</summary>
    public void CreateFromDrop(IReadOnlyList<DroppedTask> dropped)
    {
        if (!Store.IsReady)
            return;
        var today = PtDates.Today();
        var now = DateTimeOffset.Now;
        foreach (var d in dropped)
        {
            var item = new TodoItem { CreatedAt = now, Title = d.Title, Notes = d.Notes };
            TaskSchedule.Apply(item, TaskDraft.DefaultFor(View), null, today);
            TaskSchedule.AssignProject(item, DefaultProjectId);
            if (View == ViewKind.Favorites)
                item.IsFavorite = true;
            Store.Add(item);
        }
        ShowNotice(dropped.Count == 1 ? "Tarefa criada." : $"{dropped.Count} tarefas criadas.", NoticeAction.None, View, CurrentProject);
    }

    public void CloseComposer() => Composer.IsOpen = false;

    public void DiscardComposer()
    {
        Composer.Draft.Clear(TaskDraft.DefaultFor(View), DefaultProjectId);
        Composer.IsOpen = false;
    }

    /// <summary>
    /// Adds the task in the composer. With <paramref name="keepOpen"/> the composer stays,
    /// empty but on the same "Quando" and list, ready for the next task.
    /// </summary>
    public bool Create(bool keepOpen)
    {
        if (!Store.IsReady)
            return false;

        var today = PtDates.Today();
        var now = DateTimeOffset.Now;
        var draft = Composer.Draft;
        var subtasks = draft.CollectSubtasks();
        var item = draft.TryCreate(today, now, out var problem);
        if (item is null)
        {
            if (problem != DraftProblem.MissingTitle)
                Composer.Error = TaskDraft.Describe(problem);
            return false;
        }
        // The list picked may have been deleted since: then the task goes without one.
        if (item.ProjectId is not null && Store.FindProject(item.ProjectId) is null)
            TaskSchedule.AssignProject(item, null);

        var (when, date, project) = (draft.When, draft.Date, draft.ProjectId);
        draft.Clear(keepOpen ? when : TaskDraft.DefaultFor(View), keepOpen ? project : DefaultProjectId);
        if (keepOpen)
            draft.Date = date;
        Composer.IsOpen = keepOpen;

        // A new task never hides behind the tag filter.
        if (_activeTag is { } tag && !TagText.Has(item.Tags, tag))
            _activeTag = null;
        if (View == ViewKind.Favorites)
            item.IsFavorite = true;
        Store.Add(item);

        foreach (var subtaskTitle in subtasks)
        {
            var child = Subtasks.Create(item, subtaskTitle, now);
            Store.Add(child);
        }

        if (!TaskViews.Shows(View, item, today, CurrentProject?.Id))
            ShowCreatedNotice(item, today);
        return true;
    }

    // A task made in one of the user's lists goes in that list.
    private Guid? DefaultProjectId => View == ViewKind.Project ? CurrentProject?.Id : null;

    private async Task InitializeAsync()
    {
        await Store.Ready;
        Composer.IsReady = true;
        DescribeStatus();
        Refresh(reset: true);
    }

    private void ShowCreatedNotice(TodoItem item, DateOnly today)
    {
        if (Store.FindProject(item.ProjectId) is { } project)
            ShowNotice($"Tarefa guardada em «{project.Name}».", NoticeAction.Show, ViewKind.Project, project);
        else if (item.ScheduledDate is { } day)
            ShowNotice($"Tarefa agendada para {(day == today.AddDays(1) ? "amanhã" : PtDates.Long(day, today))}.", NoticeAction.Show, ViewKind.Upcoming);
        else
        {
            var target = TaskViews.ViewOf(item, today);
            ShowNotice($"Tarefa guardada em «{TaskViews.Title(target)}».", NoticeAction.Show, target);
        }
    }

    private void ShowRepeatedNotice(TodoItem next)
    {
        var today = PtDates.Today();
        if (next.ScheduledDate is { } day)
            ShowNotice($"Repete-se: a próxima fica para {(day == today.AddDays(1) ? "amanhã" : PtDates.Long(day, today))}.", NoticeAction.Show, ViewKind.Upcoming);
    }

    private void ShowNotice(string text, NoticeAction action, ViewKind view, Project? project = null)
    {
        Notice = text;
        NoticeAction = action;
        NoticeActionLabel = action switch { NoticeAction.Undo => "Desfazer", NoticeAction.Show => "Ver", _ => "" };
        NoticeView = view;
        NoticeProject = project;
        // Reopening restarts the page's timer that hides it.
        IsNoticeOpen = false;
        IsNoticeOpen = true;
    }

    partial void OnSearchTextChanged(string value)
    {
        _searchTimer.Stop();
        // Clearing the box shows the list again at once; typing waits for a pause.
        if (TaskSearch.IsEmpty(value))
            RunSearch();
        else
            _searchTimer.Start();
    }

    private void RunSearch()
    {
        var searching = !TaskSearch.IsEmpty(SearchText);
        if (!searching && !IsSearching)
            return;
        // The composer belongs to a list, not to search results.
        if (searching)
            Composer.IsOpen = false;
        IsSearching = searching;
        Refresh(reset: true);
    }

    // The caller refreshes the rows.
    private void ClearSearch()
    {
        IsSearching = false;
        SearchText = "";
        _searchTimer.Stop();
    }

    private void OnProjectsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SyncLists();
        Composer.RefreshProject();
    }

    // The menu entries follow the store's lists, keeping the entries that are still there.
    private void SyncLists()
    {
        for (var i = Lists.Count - 1; i >= 0; i--)
        {
            if (Store.Projects.Contains(Lists[i].Project))
                continue;
            Lists[i].Detach();
            Lists.RemoveAt(i);
        }
        for (var i = 0; i < Store.Projects.Count; i++)
        {
            var project = Store.Projects[i];
            if (i < Lists.Count && Lists[i].Project == project)
                continue;
            var existing = Lists.FirstOrDefault(l => l.Project == project);
            if (existing is null)
                Lists.Insert(i, new ListEntry(project));
            else
                Lists.Move(Lists.IndexOf(existing), i);
        }
        ShowProgress();
    }

    private void ShowProgress()
    {
        foreach (var entry in Lists)
        {
            var (done, total) = _progress.GetValueOrDefault(entry.Project.Id);
            entry.SetProgress(done, total);
        }
    }

    private void OnItemChanged(object? sender, ItemChangedEventArgs e)
    {
        // Typing in the pane changes the title or notes on every key: the row updates itself,
        // and the list doesn't need rebuilding.
        if (PlacementProperties.Contains(e.Property))
            QueueRefresh();
        // A parent's new title reaches the "↳ parent" of its subtasks straight away.
        else if (e.Property == nameof(TodoItem.Title))
            foreach (var child in Subtasks.ChildrenOf(Store.Items, e.Item))
                child.ParentName = e.Item.DisplayTitle;
    }

    // The day turned (at midnight, or while the computer slept): labels, sections and pickers move on.
    private void OnDayChanged()
    {
        foreach (var item in Store.Items)
            item.RefreshDates();
        Composer.RefreshDates();
        Editor.RefreshDates();
    }

    /// <summary>
    /// Rebuilds the rows on screen. <paramref name="reset"/> swaps them all at once (changing
    /// lists); otherwise only the difference is applied, so untouched rows keep their place,
    /// focus and scroll position.
    /// </summary>
    /// <summary>"Hoje 3 · 7 dias 12 · sequência de 5 dias", above the Logbook.</summary>
    [ObservableProperty]
    public partial string LogbookSummary { get; set; } = "";

    /// <summary>The bars for the last days, the oldest first.</summary>
    public ObservableCollection<DayBar> LogbookBars { get; } = [];

    private void ShowLogbookStats(DateOnly today)
    {
        var stats = LogbookStatistics.Compute(Store.Items, today);
        var streak = stats.Streak switch { 0 => "sem sequência", 1 => "1 dia seguido", _ => $"{stats.Streak} dias seguidos" };
        LogbookSummary = $"Hoje {stats.Today} · 7 dias {stats.Week} · {streak} · melhor dia {stats.BestDay} · total {stats.Total}";
        var most = Math.Max(1, stats.Days.Max(d => d.Count));
        LogbookBars.Clear();
        foreach (var (day, count) in stats.Days)
            LogbookBars.Add(new DayBar(
                Height: count == 0 ? 2 : 4 + 36.0 * count / most,
                Tip: $"{PtDates.Capitalize(PtDates.Relative(day, today))}: {(count == 1 ? "1 tarefa" : $"{count} tarefas")}",
                IsToday: day == today));
    }

    /// <summary>Draws the rows again from scratch (the density changed).</summary>
    public void RebuildRows() => Refresh(reset: true);

    private void Refresh(bool reset)
    {
        var today = PtDates.Today();
        if (today != _today)
        {
            _today = today;
            OnDayChanged();
        }
        if (!Store.IsReady)
        {
            // Nothing to show yet, but no "empty list" either: the data is on its way.
            Describe(today, 0);
            return;
        }

        (InboxCount, TodayCount, FavoritesCount) = TaskViews.Counts(Store.Items, today);
        TrashCount = Store.Items.Count(i => i.IsTrashed);
        _progress = TaskViews.ListProgress(Store.Items);
        ShowProgress();
        Subtasks.Describe(Store.Items);
        ShowEditorSubtasks();
        if (View == ViewKind.Logbook && !IsSearching)
            ShowLogbookStats(today);
        if (reset)
            _headers.Clear();

        IReadOnlyList<TaskSection> sections;
        HashSet<TodoItem> nested = [];
        if (IsSearching)
        {
            ShowTags([]);
            sections = TaskSearch.Find(Store.Items, SearchText, today);
        }
        else
        {
            var shown = Subtasks.Gather(
                TaskViews.InView(Store.Items, View, today, CurrentProject?.Id, View == ViewKind.Logbook ? LogbookDayFilter : null),
                Store.Items, View, today);
            // The bar offers every tag in the list, also while one of them filters it, each with
            // how many rows picking it leaves.
            ShowTags(View == ViewKind.Trash ? [] : TaskViews.TagCounts(shown));
            Func<TodoItem, bool>? keep = _activeTag is { } tag ? i => TagText.Has(i.Tags, tag) : null;
            (sections, nested) = Subtasks.Arrange(shown, View, today, keep, View == ViewKind.Project ? HeadingOps.Of(Store.Headings, CurrentProject?.Id) : null);
        }
        foreach (var item in Store.Items)
            item.IsNested = nested.Contains(item);

        var rows = new List<object>();
        var count = 0;
        foreach (var section in sections)
        {
            if (section.Title is { } title)
            {
                var header = Header(section.Key, title, section.IsEvening, TaskViews.HeadingOf(section));
                header.Count = section.Items.Count.ToString(CultureInfo.CurrentCulture);
                rows.Add(header);
            }
            rows.AddRange(section.Items);
            count += section.Items.Count;
        }

        if (reset)
            Rows.ReplaceAll(rows);
        else
            Rows.Sync(rows);
        // A list with only headings still shows them, so tasks can be dropped on them.
        IsEmpty = count == 0 && !rows.Any(r => r is GroupHeader { HeadingId: not null });
        Describe(today, count);
    }

    private void ShowEditorSubtasks() =>
        EditorSubtasks.Sync(Editor.Item is { IsSubtask: false } item ? Subtasks.ChildrenOf(Store.Items, item).Where(c => !c.IsTrashed).ToList() : []);

    // Several changes in one tick refresh once.
    private void QueueRefresh()
    {
        if (_refreshQueued)
            return;
        _refreshQueued = true;
        _dispatcher.TryEnqueue(() =>
        {
            _refreshQueued = false;
            Refresh(reset: false);
        });
    }

    private void ShowTags(IReadOnlyList<(string Name, int Count)> tags)
    {
        // The filter goes once no task in the list has its tag.
        if (_activeTag is { } active && !tags.Any(t => SameTag(t.Name, active)))
            _activeTag = null;
        if (!Tags.Select(t => t.Name).SequenceEqual(tags.Select(t => t.Name)))
        {
            Tags.Clear();
            foreach (var (name, _) in tags)
                Tags.Add(new TagChip(name));
        }
        for (var i = 0; i < Tags.Count; i++)
        {
            Tags[i].Count = tags[i].Count;
            Tags[i].IsActive = _activeTag is { } tag && SameTag(Tags[i].Name, tag);
        }
        HasTags = Tags.Count > 0;
    }

    private static bool SameTag(string a, string b) => TextFold.Fold(a) == TextFold.Fold(b);

    private GroupHeader Header(string key, string title, bool isEvening, Guid? headingId = null)
    {
        if (!_headers.TryGetValue(key, out var header) || header.Title != title)
            _headers[key] = header = new GroupHeader(title, isEvening, isOverdue: key == "overdue", headingId);
        return header;
    }

    // " · 2 em atraso" when tasks are late, so Today says it even when the section is scrolled away.
    private string OverdueNote(DateOnly today)
    {
        var late = Store.Items.Count(i => TaskViews.IsOverdue(i, today));
        return late > 0 ? $" · {late} em atraso" : "";
    }

    private void Describe(DateOnly today, int count)
    {
        if (IsSearching)
        {
            var query = SearchText.Trim();
            Title = "Pesquisa";
            Glyph = "\uE721";
            Subtitle = count switch
            {
                0 => $"Nada encontrado para «{query}»",
                1 => $"1 resultado para «{query}»",
                _ => $"{count} resultados para «{query}»",
            };
            (EmptyTitle, EmptyHint) = ("Nada encontrado", "A pesquisa olha para o título, as notas, a checklist, as etiquetas e o nome da lista. Para uma etiqueta exata, escreve # e o nome, como #casa.");
            return;
        }

        Title = View == ViewKind.Project ? CurrentProject?.Name ?? "" : TaskViews.Title(View);
        // The colour comes from the page's visual state for the list (theme-aware).
        Glyph = View switch
        {
            ViewKind.Favorites => "\uE735",
            ViewKind.Inbox => "\uE715",
            ViewKind.Today => "\uE735",
            ViewKind.Upcoming => "\uE787",
            ViewKind.Anytime => "\uE81E",
            ViewKind.Someday => "\uE7B8",
            ViewKind.Logbook => "\uE82D",
            ViewKind.Project => CurrentProject?.Icon ?? ProjectIcons.Default,
            _ => "\uE74D",
        };

        // Never empty: the header keeps the same height, so every list's title sits in the same place.
        var tally = count switch { 0 => "Sem tarefas", 1 => "1 tarefa", _ => $"{count} tarefas" };
        Subtitle = View switch
        {
            ViewKind.Today => PtDates.Capitalize(PtDates.Long(today, today)) + (count > 0 ? " · " + tally : "") + OverdueNote(today),
            ViewKind.Logbook when LogbookDayFilter is { } day => PtDates.Capitalize(PtDates.Relative(day, today, longForm: true)) + (count > 0 ? " · " + tally : ""),
            ViewKind.Project when CurrentProject is { } project && _progress.TryGetValue(project.Id, out var p) => ListEntry.Describe(p.Done, p.Total),
            ViewKind.Trash when count > 0 => $"{tally} · saem sozinhas ao fim de {TaskCleanup.TrashDays} dias",
            _ => tally,
        };

        (EmptyTitle, EmptyHint) = View switch
        {
            ViewKind.Favorites => ("Sem tarefas favoritas", "Marca tarefas com a estrela para as teres sempre à mão."),
            ViewKind.Inbox => ("A entrada está vazia", "As tarefas sem dia nem lista ficam aqui. Carrega em Ctrl+N para criar uma."),
            ViewKind.Today => ("Nada para hoje", "Carrega em Ctrl+N para juntar uma tarefa ao dia."),
            ViewKind.Upcoming => ("Nada agendado", "As tarefas com dia marcado aparecem aqui, agrupadas por dia."),
            ViewKind.Anytime => ("Nada a qualquer altura", "Tarefas sem data, para fazer quando der jeito."),
            ViewKind.Someday => ("Nada para algum dia", "Ideias e planos para mais tarde ficam aqui."),
            ViewKind.Logbook when LogbookDayFilter is not null => ("Nenhuma tarefa neste dia", "Não foram concluídas tarefas no dia selecionado."),
            ViewKind.Logbook => ("O registo está vazio", "As tarefas concluídas passam para aqui no dia seguinte, agrupadas pelo dia em que as acabaste. Ficam cá para sempre."),
            ViewKind.Project => ("A lista está vazia", "Carrega em Ctrl+N para juntar uma tarefa a esta lista."),
            _ => ("O lixo está vazio", $"As tarefas apagadas ficam aqui {TaskCleanup.TrashDays} dias, até as restaurares ou esvaziares o lixo. Depois saem sozinhas."),
        };
    }

    private void DescribeStatus()
    {
        var (status, severity) = Store.SaveFailed
            ? ("Não foi possível guardar as alterações. Vamos tentar de novo dentro de momentos.", InfoBarSeverity.Warning)
            : Store.LoadStatus switch
            {
                LoadStatus.Recovered => ($"O ficheiro de dados estava danificado. Guardámos uma cópia em {Store.BackupPath} e começámos uma lista nova.", InfoBarSeverity.Warning),
                LoadStatus.Unreadable => ("Não foi possível ler os dados guardados. Para não os perder, as alterações desta sessão não vão ser guardadas.", InfoBarSeverity.Error),
                LoadStatus.NewerVersion => ("Os dados foram guardados por uma versão mais recente da Teta. Para não perder nada, as alterações desta sessão não vão ser guardadas.", InfoBarSeverity.Warning),
                _ => ("", InfoBarSeverity.Informational),
            };

        // Only reopen when the message changes, so a dismissed one stays dismissed.
        if (status == Status)
            return;
        Status = status;
        StatusSeverity = severity;
        IsStatusOpen = status.Length > 0;
    }
}
