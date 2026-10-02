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
public enum NoticeAction { Show, Undo }

/// <summary>State behind the main page: the current list, its rows, the composer and the details pane.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    // Changes to these can move a task between lists; anything else only touches its own row.
    private static readonly HashSet<string> PlacementProperties =
    [
        nameof(TodoItem.When), nameof(TodoItem.ScheduledDate), nameof(TodoItem.IsEvening),
        nameof(TodoItem.IsDone), nameof(TodoItem.CompletedAt), nameof(TodoItem.IsTrashed), nameof(TodoItem.TrashedAt),
    ];

    private readonly Dictionary<string, GroupHeader> _headers = [];
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _dayTimer;
    private DateOnly _today = PtDates.Today();
    private bool _refreshQueued;
    private TodoItem? _undoItem;

    public MainViewModel(TodoStore store)
    {
        Store = store;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        Title = Glyph = Subtitle = EmptyTitle = EmptyHint = Notice = NoticeActionLabel = Status = "";
        Store.ItemAdded += (_, _) => Refresh(reset: false);
        Store.ItemChanged += OnItemChanged;
        Store.ItemsRemoved += (_, _) => Refresh(reset: false);
        Store.SaveStateChanged += (_, _) => DescribeStatus();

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

    public ComposerViewModel Composer { get; } = new();

    /// <summary>The details pane; its <see cref="EditorViewModel.Item"/> is the selected task.</summary>
    public EditorViewModel Editor { get; } = new();

    /// <summary>Flat list of <see cref="GroupHeader"/> and <see cref="TodoItem"/> rows.</summary>
    public RowCollection<object> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTrashView))]
    public partial ViewKind View { get; set; }

    public bool IsTrashView => View == ViewKind.Trash;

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

    public NoticeAction NoticeAction { get; private set; }

    [ObservableProperty]
    public partial string NoticeActionLabel { get; set; }

    /// <summary>A problem with the data file, if any.</summary>
    [ObservableProperty]
    public partial string Status { get; set; }

    [ObservableProperty]
    public partial bool IsStatusOpen { get; set; }

    [ObservableProperty]
    public partial InfoBarSeverity StatusSeverity { get; set; }

    public void Navigate(ViewKind view)
    {
        // The draft is kept: opening the composer again brings it back.
        Composer.IsOpen = false;
        Editor.Close();
        View = view;
        Refresh(reset: true);
    }

    /// <summary>Opens a task in the details pane.</summary>
    public void Select(TodoItem item)
    {
        Composer.IsOpen = false;
        Editor.Item = item;
    }

    public void CloseEditor() => Editor.Close();

    public void ToggleDone(TodoItem item) => item.SetDone(!item.IsDone, DateTimeOffset.Now);

    /// <summary>Moves a task to the trash, with a notice that can undo it.</summary>
    public void Trash(TodoItem item)
    {
        if (Editor.Item == item)
            Editor.Close();
        item.MoveToTrash(DateTimeOffset.Now);
        _undoItem = item;
        ShowNotice("Tarefa apagada.", NoticeAction.Undo, View);
    }

    public void Restore(TodoItem item)
    {
        if (Editor.Item == item)
            Editor.Close();
        item.Restore();
        var target = TaskViews.IsInLogbook(item, _today) ? ViewKind.Logbook : TaskViews.ViewOf(item, _today);
        ShowNotice($"Tarefa restaurada em «{ViewTitle(target)}».", NoticeAction.Show, target);
    }

    public void DeletePermanently(TodoItem item)
    {
        if (Editor.Item == item)
            Editor.Close();
        Store.Remove([item]);
    }

    public void EmptyTrash()
    {
        if (Editor.Item?.IsTrashed == true)
            Editor.Close();
        Store.Remove(Store.Items.Where(i => i.IsTrashed).ToList());
    }

    /// <summary>Runs the notice's button. Returns the list to show, if the button was "Ver".</summary>
    public ViewKind? RunNoticeAction()
    {
        IsNoticeOpen = false;
        if (NoticeAction == NoticeAction.Show)
            return NoticeView;
        if (_undoItem is { IsTrashed: true } item)
            item.Restore();
        _undoItem = null;
        return null;
    }

    public void OpenComposer()
    {
        // One thing at a time: in a narrow window the pane would hide the composer.
        Editor.Close();
        // An untouched draft follows the list on screen; a started one keeps its choice.
        if (!Composer.Draft.IsDirty)
            Composer.Draft.When = TaskDraft.DefaultFor(View);
        Composer.Revalidate();
        Composer.IsOpen = true;
    }

    public void CloseComposer() => Composer.IsOpen = false;

    public void DiscardComposer()
    {
        Composer.Draft.Clear(TaskDraft.DefaultFor(View));
        Composer.IsOpen = false;
    }

    /// <summary>
    /// Adds the task in the composer. With <paramref name="keepOpen"/> the composer stays,
    /// empty but on the same "Quando", ready for the next task.
    /// </summary>
    public bool Create(bool keepOpen)
    {
        if (!Store.IsReady)
            return false;

        var today = PtDates.Today();
        var draft = Composer.Draft;
        var item = draft.TryCreate(today, DateTimeOffset.Now, out var problem);
        if (item is null)
        {
            if (problem != DraftProblem.MissingTitle)
                Composer.Error = TaskDraft.Describe(problem);
            return false;
        }

        var (when, date) = (draft.When, draft.Date);
        draft.Clear(keepOpen ? when : TaskDraft.DefaultFor(View));
        if (keepOpen)
            draft.Date = date;
        Composer.IsOpen = keepOpen;

        Store.Add(item);

        var target = TaskViews.ViewOf(item, today);
        if (target != View)
            ShowNotice(item, target, today);
        return true;
    }

    public static string ViewTitle(ViewKind view) => view switch
    {
        ViewKind.Inbox => "Entrada",
        ViewKind.Today => "Hoje",
        ViewKind.Upcoming => "Próximos",
        ViewKind.Anytime => "A qualquer altura",
        ViewKind.Someday => "Algum dia",
        ViewKind.Logbook => "Registo",
        _ => "Lixo",
    };

    private async Task InitializeAsync()
    {
        await Store.Ready;
        Composer.IsReady = true;
        DescribeStatus();
        Refresh(reset: true);
    }

    private void ShowNotice(TodoItem item, ViewKind target, DateOnly today) =>
        ShowNotice(
            item.ScheduledDate is { } day
                ? $"Tarefa agendada para {(day == today.AddDays(1) ? "amanhã" : PtDates.Long(day, today))}."
                : $"Tarefa guardada em «{ViewTitle(target)}».",
            NoticeAction.Show,
            target);

    private void ShowNotice(string text, NoticeAction action, ViewKind view)
    {
        Notice = text;
        NoticeAction = action;
        NoticeActionLabel = action == NoticeAction.Undo ? "Desfazer" : "Ver";
        NoticeView = view;
        // Reopening restarts the page's timer that hides it.
        IsNoticeOpen = false;
        IsNoticeOpen = true;
    }

    private void OnItemChanged(object? sender, ItemChangedEventArgs e)
    {
        // Typing in the pane changes the title or notes on every key: the row updates itself,
        // and the list doesn't need rebuilding.
        if (PlacementProperties.Contains(e.Property))
            QueueRefresh();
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
    /// Rebuilds the rows of the current list. <paramref name="reset"/> swaps them all at once
    /// (changing lists); otherwise only the difference is applied, so untouched rows keep
    /// their place, focus and scroll position.
    /// </summary>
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

        (InboxCount, TodayCount) = TaskViews.Counts(Store.Items, today);
        TrashCount = Store.Items.Count(i => i.IsTrashed);
        if (reset)
            _headers.Clear();

        var rows = new List<object>();
        var count = 0;
        foreach (var section in TaskViews.Sections(Store.Items, View, today))
        {
            if (section.Title is { } title)
            {
                var header = Header(section.Key, title, section.IsEvening);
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
        IsEmpty = count == 0;
        Describe(today, count);
    }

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

    private GroupHeader Header(string key, string title, bool isEvening)
    {
        if (!_headers.TryGetValue(key, out var header) || header.Title != title)
            _headers[key] = header = new GroupHeader(title, isEvening);
        return header;
    }

    private void Describe(DateOnly today, int count)
    {
        Title = ViewTitle(View);
        // The colour comes from the page's visual state for the list (theme-aware).
        Glyph = View switch
        {
            ViewKind.Inbox => "\uE715",
            ViewKind.Today => "\uE735",
            ViewKind.Upcoming => "\uE787",
            ViewKind.Anytime => "\uE81E",
            ViewKind.Someday => "\uE7B8",
            ViewKind.Logbook => "\uE82D",
            _ => "\uE74D",
        };

        var tally = count switch { 0 => "", 1 => "1 tarefa", _ => $"{count} tarefas" };
        Subtitle = View == ViewKind.Today
            ? PtDates.Capitalize(PtDates.Long(today, today)) + (tally.Length > 0 ? " · " + tally : "")
            : tally;

        (EmptyTitle, EmptyHint) = View switch
        {
            ViewKind.Inbox => ("A entrada está vazia", "As tarefas sem dia nem lista ficam aqui. Carrega em Ctrl+N para criar uma."),
            ViewKind.Today => ("Nada para hoje", "Carrega em Ctrl+N para juntar uma tarefa ao dia."),
            ViewKind.Upcoming => ("Nada agendado", "As tarefas com dia marcado aparecem aqui, agrupadas por dia."),
            ViewKind.Anytime => ("Nada a qualquer altura", "Tarefas sem data, para fazer quando der jeito."),
            ViewKind.Someday => ("Nada para algum dia", "Ideias e planos para mais tarde ficam aqui."),
            ViewKind.Logbook => ("O registo está vazio", "As tarefas concluídas passam para aqui no dia seguinte, agrupadas pelo dia em que as acabaste."),
            _ => ("O lixo está vazio", "As tarefas apagadas ficam aqui até as restaurares ou esvaziares o lixo."),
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
