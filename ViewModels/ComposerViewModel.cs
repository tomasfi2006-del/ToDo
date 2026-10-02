using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Teta.Models;
using Teta.Tasks;

namespace Teta.ViewModels;

/// <summary>
/// The task composer: the <see cref="TaskDraft"/> being written, plus what the page needs
/// to show it (validation message, enabled button, dates as the pickers want them).
/// </summary>
public sealed partial class ComposerViewModel : ObservableObject
{
    private readonly Func<Guid?, Project?> _findProject;

    /// <param name="findProject">Finds a list by id, to name the one picked.</param>
    public ComposerViewModel(Func<Guid?, Project?> findProject)
    {
        _findProject = findProject;
        Error = "";
        Draft.PropertyChanged += OnDraftChanged;
        Draft.Subtasks.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(SubtasksLabel));
            OnPropertyChanged(nameof(HasSubtasks));
        };
        Revalidate();
    }

    public TaskDraft Draft { get; } = new();

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>Tasks can only be added once the data file has been read.</summary>
    [ObservableProperty]
    public partial bool IsReady { get; set; }

    /// <summary>What stops the task being created, when worth saying (a missing title isn't: the button just stays off).</summary>
    [ObservableProperty]
    public partial string Error { get; set; }

    [ObservableProperty]
    public partial bool CanCreate { get; set; }

    public bool IsDateChoice => Draft.When == WhenChoice.Date;

    public bool HasDeadline => Draft.Deadline is not null;

    /// <summary>The list picked for the task, for the "Lista" button.</summary>
    public string ProjectLabel => _findProject(Draft.ProjectId)?.Name ?? "Sem lista";

    public string WhenLabel => Draft.When switch
    {
        WhenChoice.Inbox => "Entrada",
        WhenChoice.Today => "Hoje",
        WhenChoice.Evening => "Esta noite",
        WhenChoice.Tomorrow => "Amanhã",
        WhenChoice.Date => Draft.Date is { } d ? $"{d.Day:00}/{d.Month:00}" : "Escolher dia",
        WhenChoice.Anytime => "A qualquer altura",
        WhenChoice.Someday => "Algum dia",
        _ => "Quando",
    };

    public string WhenGlyph => Draft.When switch
    {
        WhenChoice.Inbox => "\uE715",
        WhenChoice.Today => "\uE735",
        WhenChoice.Evening => "\uE708",
        WhenChoice.Tomorrow => "\uE787",
        WhenChoice.Date => "\uE8BF",
        WhenChoice.Anytime => "\uE81E",
        WhenChoice.Someday => "\uE7B8",
        _ => "\uE787",
    };

    public string DeadlineLabel => Draft.Deadline is { } d ? $"Prazo: {d.Day:00}/{d.Month:00}" : "Prazo";

    /// <summary>The "Lembrete" pill: the day and time, once picked.</summary>
    public string ReminderLabel => Draft.Reminder is { } at ? TaskReminders.Describe(at, PtDates.Today()) : "Lembrete";

    public bool HasReminder => Draft.Reminder is not null;

    // The reminder's day and time, as the pickers want them. Either one alone is enough to set it.
    public DateTimeOffset? ReminderDate
    {
        get => Draft.Reminder is { } at ? DateConvert.ToOffset(DateOnly.FromDateTime(at.LocalDateTime)) : null;
        set => Draft.Reminder = TaskReminders.WithDay(Draft.Reminder, DateConvert.ToDay(value));
    }

    public TimeSpan? ReminderTime
    {
        get => Draft.Reminder?.LocalDateTime.TimeOfDay;
        set => Draft.Reminder = TaskReminders.WithTime(Draft.Reminder, value is { } t ? TimeOnly.FromTimeSpan(t) : null, DateTimeOffset.Now);
    }

    /// <summary>The "Repetir" pill: how often, once picked.</summary>
    public string RepeatLabel => Draft.Repeat == RepeatKind.None ? "Repetir" : TaskRepeat.Describe(Draft.Repeat);

    public string TagsLabel => Draft.TagList.Count > 0 ? $"Etiquetas ({Draft.TagList.Count})" : "Etiquetas";

    public bool HasTags => Draft.TagList.Count > 0;

    public string SubtasksLabel => Draft.Subtasks.Count > 0 ? $"Subtarefas ({Draft.Subtasks.Count})" : "+ Subtarefa";

    public bool HasSubtasks => Draft.HasSubtasksSection || Draft.Subtasks.Count > 0;

    public void SetWhen(WhenChoice choice)
    {
        Draft.When = choice;
        OnPropertyChanged(nameof(WhenLabel));
        OnPropertyChanged(nameof(WhenGlyph));
        Revalidate();
    }

    // CalendarDatePicker works in DateTimeOffset; the draft in plain days.
    public DateTimeOffset? DateValue
    {
        get => DateConvert.ToOffset(Draft.Date);
        set => Draft.Date = DateConvert.ToDay(value);
    }

    public DateTimeOffset? DeadlineValue
    {
        get => DateConvert.ToOffset(Draft.Deadline);
        set => Draft.Deadline = DateConvert.ToDay(value);
    }

    /// <summary>Earliest day the pickers offer.</summary>
    public DateTimeOffset MinDate => DateConvert.ToOffset(PtDates.Today())!.Value;

    public void Revalidate()
    {
        var problem = Draft.Check(PtDates.Today());
        Error = problem is DraftProblem.None or DraftProblem.MissingTitle ? "" : TaskDraft.Describe(problem);
        CanCreate = IsReady && problem == DraftProblem.None;
    }

    /// <summary>A list was renamed or deleted.</summary>
    public void RefreshProject() => OnPropertyChanged(nameof(ProjectLabel));

    /// <summary>The day changed: the pickers start a day later and "past" moves on.</summary>
    public void RefreshDates()
    {
        OnPropertyChanged(nameof(MinDate));
        OnPropertyChanged(nameof(ReminderLabel));
        Revalidate();
    }

    partial void OnIsReadyChanged(bool value) => Revalidate();

    private void OnDraftChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TaskDraft.When):
                OnPropertyChanged(nameof(IsDateChoice));
                OnPropertyChanged(nameof(WhenLabel));
                OnPropertyChanged(nameof(WhenGlyph));
                break;
            case nameof(TaskDraft.Date):
                OnPropertyChanged(nameof(DateValue));
                OnPropertyChanged(nameof(WhenLabel));
                break;
            case nameof(TaskDraft.Deadline):
                OnPropertyChanged(nameof(DeadlineValue));
                OnPropertyChanged(nameof(HasDeadline));
                OnPropertyChanged(nameof(DeadlineLabel));
                break;
            case nameof(TaskDraft.ProjectId):
                OnPropertyChanged(nameof(ProjectLabel));
                return;
            case nameof(TaskDraft.Repeat):
                OnPropertyChanged(nameof(RepeatLabel));
                return;
            case nameof(TaskDraft.Reminder):
                OnPropertyChanged(nameof(ReminderLabel));
                OnPropertyChanged(nameof(HasReminder));
                OnPropertyChanged(nameof(ReminderDate));
                OnPropertyChanged(nameof(ReminderTime));
                return;
            case nameof(TaskDraft.Tags) or nameof(TaskDraft.PendingTag):
                OnPropertyChanged(nameof(TagsLabel));
                OnPropertyChanged(nameof(HasTags));
                break;
            case nameof(TaskDraft.HasSubtasksSection):
                OnPropertyChanged(nameof(SubtasksLabel));
                OnPropertyChanged(nameof(HasSubtasks));
                break;
            case nameof(TaskDraft.Title) or nameof(TaskDraft.Notes):
                break;
            default:
                return;
        }
        Revalidate();
    }
}
