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

/// <summary>State behind the main page: the current list, its rows, and the task composer.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly Dictionary<string, GroupHeader> _headers = [];
    private readonly DispatcherQueue _dispatcher;
    private bool _refreshQueued;

    public MainViewModel(TodoStore store)
    {
        Store = store;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        Title = Glyph = Subtitle = EmptyTitle = EmptyHint = Notice = Status = "";
        Store.ItemAdded += (_, _) => Refresh(reset: false);
        Store.ItemChanged += (_, _) => QueueRefresh();
        Store.SaveStateChanged += (_, _) => DescribeStatus();

        View = ViewKind.Today;
        Composer.Draft.Clear(TaskDraft.DefaultFor(View));
        Describe(PtDates.Today(), 0);
        _ = InitializeAsync();
    }

    public TodoStore Store { get; }

    public ComposerViewModel Composer { get; } = new();

    /// <summary>Flat list of <see cref="GroupHeader"/> and <see cref="TodoItem"/> rows.</summary>
    public RowCollection<object> Rows { get; } = [];

    [ObservableProperty]
    public partial ViewKind View { get; set; }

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
        View = view;
        Refresh(reset: true);
    }

    public void OpenComposer()
    {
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

    private void ShowNotice(TodoItem item, ViewKind target, DateOnly today)
    {
        Notice = item.ScheduledDate is { } day
            ? $"Tarefa agendada para {(day == today.AddDays(1) ? "amanhã" : PtDates.Long(day, today))}."
            : $"Tarefa guardada em «{ViewTitle(target)}».";
        NoticeView = target;
        IsNoticeOpen = true;
    }

    /// <summary>
    /// Rebuilds the rows of the current list. <paramref name="reset"/> swaps them all at once
    /// (changing lists); otherwise only the difference is applied, so untouched rows keep
    /// their place, focus and scroll position.
    /// </summary>
    private void Refresh(bool reset)
    {
        var today = PtDates.Today();
        if (!Store.IsReady)
        {
            // Nothing to show yet, but no "empty list" either: the data is on its way.
            Describe(today, 0);
            return;
        }

        (InboxCount, TodayCount) = TaskViews.Counts(Store.Items, today);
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
            ViewKind.Logbook => ("O registo chega em breve", "As tarefas concluídas vão aparecer aqui."),
            _ => ("O lixo chega em breve", "As tarefas apagadas vão aparecer aqui."),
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
