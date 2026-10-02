using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Teta.Models;
using Teta.Tasks;

namespace Teta.ViewModels;

/// <summary>
/// The details pane: the selected task, edited live (fields bind straight to it and the store
/// saves with its usual debounce), plus the "Quando" chips and the dates as the pickers want them.
/// </summary>
public sealed partial class EditorViewModel : ObservableObject
{
    private string _lastTitle = "";
    private bool _syncing;

    public EditorViewModel()
    {
        CreatedText = "";
    }

    /// <summary>The task in the pane, or null when the pane is closed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen), nameof(IsTrashed), nameof(IsFavorite), nameof(HasDeadline), nameof(DeadlineValue), nameof(DeadlineMinDate), nameof(DateValue), nameof(ReminderDate), nameof(ReminderTime), nameof(HasReminder), nameof(ReminderLabel), nameof(WhenLabel), nameof(DeadlineLabel), nameof(RepeatLabel), nameof(TagsLabel), nameof(HasTags), nameof(HasHeadings), nameof(HeadingLabel))]
    public partial TodoItem? Item { get; set; }

    public bool IsOpen => Item is not null;

    public bool IsTrashed => Item?.IsTrashed == true;

    public bool IsFavorite
    {
        get => Item?.IsFavorite == true;
        set
        {
            if (Item is not null && Item.IsFavorite != value)
                Item.IsFavorite = value;
        }
    }

    /// <summary>The "Quando" chip that's picked. Picking "Escolher dia" waits for the day.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDateChoice), nameof(WhenLabel), nameof(WhenGlyph))]
    public partial WhenChoice When { get; set; }

    /// <summary>The headings there are, to tell which ones the task could be under. Set by the page's view model.</summary>
    public IReadOnlyList<Heading> Headings { get; set; } = [];

    /// <summary>The task is in a list that has headings, so it can be put under one.</summary>
    public bool HasHeadings => Item is { IsSubtask: false, ProjectId: { } project } && Headings.Any(h => h.ProjectId == project);

    /// <summary>The "Cabeçalho" button: the heading the task is under, or "Cabeçalho".</summary>
    public string HeadingLabel => Item?.HeadingId is { } id && Headings.FirstOrDefault(h => h.Id == id) is { } heading ? heading.Title : "Cabeçalho";

    public void RefreshHeadings()
    {
        OnPropertyChanged(nameof(HasHeadings));
        OnPropertyChanged(nameof(HeadingLabel));
    }

    /// <summary>The "Quando" button: "Hoje", "Amanhã", the day picked…</summary>
    public string WhenLabel => WhenDisplay.Label(When, DateConvert.ToDay(DateValue));

    public string WhenGlyph => WhenDisplay.Glyph(When);

    /// <summary>The "Prazo" button: "Prazo", or "Prazo: 12/10".</summary>
    public string DeadlineLabel => Item?.Deadline is { } d ? $"Prazo: {d.Day:00}/{d.Month:00}" : "Prazo";

    /// <summary>The "Repetir" button: "Repetir", or how often.</summary>
    public string RepeatLabel => Item is { IsRepeating: true } item ? TaskRepeat.Describe(item.Repeat) : "Repetir";

    /// <summary>The "Etiquetas" button, with how many the task has.</summary>
    public string TagsLabel => Item is { HasTags: true } item ? $"Etiquetas ({item.TagList.Count})" : "Etiquetas";

    /// <summary>Whether the task has tags, to show their row only then.</summary>
    public bool HasTags => Item?.HasTags == true;

    public bool IsDateChoice => When == WhenChoice.Date;

    [ObservableProperty]
    public partial string CreatedText { get; set; }

    // CalendarDatePicker works in DateTimeOffset; the task in plain days.
    public DateTimeOffset? DateValue
    {
        get => Item?.When == WhenKind.Upcoming ? DateConvert.ToOffset(Item.ScheduledDate) : null;
        set
        {
            if (Item is null || DateConvert.ToDay(value) is not { } day)
                return;
            TaskSchedule.Apply(Item, WhenChoice.Date, day, PtDates.Today());
        }
    }

    public DateTimeOffset? DeadlineValue
    {
        get => DateConvert.ToOffset(Item?.Deadline);
        set
        {
            if (Item is not null)
                Item.Deadline = DateConvert.ToDay(value);
        }
    }

    public bool HasDeadline => Item?.Deadline is not null;

    // The reminder's day and time, as the pickers want them. Either one alone is enough to set it.
    public DateTimeOffset? ReminderDate
    {
        get => Item?.Reminder is { } at ? DateConvert.ToOffset(DateOnly.FromDateTime(at.LocalDateTime)) : null;
        set
        {
            if (Item is not null)
                Item.Reminder = TaskReminders.WithDay(Item.Reminder, DateConvert.ToDay(value));
        }
    }

    public TimeSpan? ReminderTime
    {
        get => Item?.Reminder?.LocalDateTime.TimeOfDay;
        set
        {
            if (Item is not null)
                Item.Reminder = TaskReminders.WithTime(Item.Reminder, value is { } t ? TimeOnly.FromTimeSpan(t) : null, DateTimeOffset.Now);
        }
    }

    public bool HasReminder => Item?.Reminder is not null;

    /// <summary>The "Lembrete" button: the day and time, or "Lembrete".</summary>
    public string ReminderLabel => Item?.Reminder is { } at ? TaskReminders.Describe(at, PtDates.Today()) : "Lembrete";

    /// <summary>Earliest day for scheduling.</summary>
    public DateTimeOffset MinDate => DateConvert.ToOffset(PtDates.Today())!.Value;

    /// <summary>Earliest deadline: today, or the task's own if it has already passed.</summary>
    public DateTimeOffset DeadlineMinDate =>
        DateConvert.ToOffset(Item?.Deadline is { } d && d < PtDates.Today() ? d : PtDates.Today())!.Value;

    /// <summary>Picks a "Quando" chip. "Escolher dia" only moves the task once a day is picked.</summary>
    public void Choose(WhenChoice choice)
    {
        if (Item is null || _syncing)
            return;
        When = choice;
        if (choice != WhenChoice.Date)
            TaskSchedule.Apply(Item, choice, null, PtDates.Today());
    }

    /// <summary>Puts the task in a list, or takes it out with null. A task leaving the Inbox becomes "A qualquer altura".</summary>
    public void ChooseProject(Project? project)
    {
        if (Item is not null)
            TaskSchedule.AssignProject(Item, project?.Id);
    }

    public void Close() => Item = null;

    /// <summary>The day changed: "Amanhã" may now be "Hoje", and the pickers start a day later.</summary>
    public void RefreshDates()
    {
        SyncFromItem();
        OnPropertyChanged(nameof(MinDate));
        OnPropertyChanged(nameof(DeadlineMinDate));
        OnPropertyChanged(nameof(ReminderLabel));
        OnPropertyChanged(nameof(DeadlineLabel));
    }

    partial void OnItemChanged(TodoItem? oldValue, TodoItem? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnItemPropertyChanged;
            // A title can't be left empty: give back the last one it had.
            if (string.IsNullOrWhiteSpace(oldValue.Title) && _lastTitle.Length > 0)
                oldValue.Title = _lastTitle;
        }
        if (newValue is not null)
        {
            newValue.PropertyChanged += OnItemPropertyChanged;
            _lastTitle = newValue.Title;
            CreatedText = newValue.CreatedAt is { } created ? Created(DateOnly.FromDateTime(created.LocalDateTime), PtDates.Today()) : "";
        }
        SyncFromItem();
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TodoItem.Title):
                if (Item?.Title is { } title && !string.IsNullOrWhiteSpace(title))
                    _lastTitle = title;
                break;
            case nameof(TodoItem.When) or nameof(TodoItem.IsEvening) or nameof(TodoItem.ScheduledDate):
                SyncFromItem();
                break;
            case nameof(TodoItem.Repeat):
                OnPropertyChanged(nameof(RepeatLabel));
                break;
            case nameof(TodoItem.HeadingId) or nameof(TodoItem.ProjectId):
                RefreshHeadings();
                break;
            case nameof(TodoItem.Tags):
                OnPropertyChanged(nameof(TagsLabel));
                OnPropertyChanged(nameof(HasTags));
                break;
            case nameof(TodoItem.Deadline):
                OnPropertyChanged(nameof(DeadlineLabel));
                OnPropertyChanged(nameof(DeadlineValue));
                OnPropertyChanged(nameof(HasDeadline));
                OnPropertyChanged(nameof(DeadlineMinDate));
                break;
            case nameof(TodoItem.IsTrashed):
                OnPropertyChanged(nameof(IsTrashed));
                break;
            case nameof(TodoItem.Reminder):
                OnPropertyChanged(nameof(ReminderDate));
                OnPropertyChanged(nameof(ReminderTime));
                OnPropertyChanged(nameof(HasReminder));
                OnPropertyChanged(nameof(ReminderLabel));
                break;
            case nameof(TodoItem.IsFavorite):
                OnPropertyChanged(nameof(IsFavorite));
                break;
        }
    }

    // The chips follow the task (also when it changes elsewhere, or the day turns).
    private void SyncFromItem()
    {
        _syncing = true;
        try
        {
            When = Item is null ? WhenChoice.Inbox : TaskSchedule.ChoiceOf(Item, PtDates.Today()).Choice;
            OnPropertyChanged(nameof(DateValue));
            OnPropertyChanged(nameof(WhenLabel));
        }
        finally
        {
            _syncing = false;
        }
    }

    private static string Created(DateOnly day, DateOnly today) =>
        day == today ? "Criada hoje"
        : day == today.AddDays(-1) ? "Criada ontem"
        : $"Criada em {PtDates.Short(day, today)}";
}

/// <summary>Between the pickers' DateTimeOffset and the plain days the tasks use.</summary>
public static class DateConvert
{
    // Noon, so no time zone or daylight-saving shift can move the day.
    public static DateTimeOffset? ToOffset(DateOnly? day) =>
        day is { } d ? new DateTimeOffset(d.ToDateTime(new TimeOnly(12, 0))) : null;

    // The picker reports the chosen day in local time.
    public static DateOnly? ToDay(DateTimeOffset? value) =>
        value is { } v ? DateOnly.FromDateTime(v.LocalDateTime) : null;
}
