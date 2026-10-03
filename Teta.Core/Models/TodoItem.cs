using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Teta.Models;

/// <summary>Where a task lives. An Upcoming task also has a <see cref="TodoItem.ScheduledDate"/>.</summary>
public enum WhenKind { Inbox, Today, Upcoming, Anytime, Someday }

/// <summary>How often a task comes back once it's completed (see <see cref="Tasks.TaskRepeat"/>).</summary>
public enum RepeatKind { None, Daily, Weekly, Monthly, Yearly }

/// <summary>
/// A single to-do. It is both the stored model and what a list row binds to.
/// </summary>
public partial class TodoItem : ObservableObject
{
    public TodoItem()
    {
        Title = Notes = Tags = ProjectName = ParentName = SubtaskSummary = "";
        Checklists.CollectionChanged += OnChecklistsChanged;
    }

    public Guid Id { get; init; } = Guid.NewGuid();

    public DateTimeOffset? CreatedAt { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    public partial string Title { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes), nameof(HasDetails))]
    public partial string Notes { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WhenText), nameof(HasWhenText))]
    public partial WhenKind When { get; set; }

    /// <summary>A Today task that belongs in the "Esta noite" section.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WhenText))]
    public partial bool IsEvening { get; set; }

    /// <summary>The day an Upcoming task comes due; from then on it shows in Today.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WhenText), nameof(HasWhenText))]
    public partial DateOnly? ScheduledDate { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDeadline), nameof(DeadlineText), nameof(IsDeadlineDue), nameof(IsOverdue))]
    public partial DateOnly? Deadline { get; set; }

    /// <summary>Space-separated and each starting with '#', e.g. "#casa #trabalho".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTags), nameof(HasDetails), nameof(TagList))]
    public partial string Tags { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverdue))]
    public partial bool IsDone { get; set; }

    [ObservableProperty]
    public partial bool IsFavorite { get; set; }

    /// <summary>How often it repeats: completing it makes the next one, which takes the rule over.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRepeating), nameof(RepeatText))]
    public partial RepeatKind Repeat { get; set; }

    /// <summary>The completed task whose repeat made this one, so reopening that one can take this back.</summary>
    public Guid? RepeatedFrom { get; init; }

    public bool IsRepeating => Repeat != RepeatKind.None;

    /// <summary>When to remind about it (see <see cref="Tasks.TaskReminders"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReminder), nameof(ReminderText))]
    public partial DateTimeOffset? Reminder { get; set; }

    /// <summary>When it was last reminded of; a reminder set for a later time is given again.</summary>
    [ObservableProperty]
    public partial DateTimeOffset? RemindedAt { get; set; }

    public bool HasReminder => Reminder is not null;

    /// <summary>"Hoje, 09:00", or empty without a reminder.</summary>
    public string ReminderText => Reminder is { } at ? Tasks.TaskReminders.Describe(at, PtDates.Today()) : "";

    /// <summary>"Todas as semanas", or empty when it doesn't repeat.</summary>
    public string RepeatText => IsRepeating ? Tasks.TaskRepeat.Describe(Repeat) : "";

    [ObservableProperty]
    public partial DateTimeOffset? CompletedAt { get; set; }

    [ObservableProperty]
    public partial bool IsTrashed { get; set; }

    /// <summary>When it went to the trash, so the trash can show the latest first.</summary>
    [ObservableProperty]
    public partial DateTimeOffset? TrashedAt { get; set; }

    /// <summary>The list it's in, if any. A task in a list is never in the Inbox (see <see cref="Tasks.TaskSchedule.AssignProject"/>).</summary>
    [ObservableProperty]
    public partial Guid? ProjectId { get; set; }

    /// <summary>
    /// The task this one is a subtask of. One level only: a subtask has no subtasks of its own.
    /// It keeps its own "Quando", and takes its parent's list.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSubtask))]
    public partial Guid? ParentId { get; set; }

    public bool IsSubtask => ParentId is not null;

    /// <summary>The heading of its list it sits under (see <see cref="Heading"/>), if any.</summary>
    [ObservableProperty]
    public partial Guid? HeadingId { get; set; }

    /// <summary>Its place in the lists, set by dragging: lower comes first. New tasks go last.</summary>
    [ObservableProperty]
    public partial double Order { get; set; }

    /// <summary>The parent's title, for "↳ parent" on the row. Kept up to date with the views; not saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasParent), nameof(ShowsParent))]
    public partial string ParentName { get; set; }

    /// <summary>Done subtasks out of all ("1/3"), or empty without subtasks. Not saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSubtasks))]
    public partial string SubtaskSummary { get; set; }

    /// <summary>The row sits indented under its parent's row in the list on screen. Not saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsParent))]
    public partial bool IsNested { get; set; }

    public bool HasParent => ParentName.Length > 0;

    public bool HasSubtasks => SubtaskSummary.Length > 0;

    /// <summary>"↳ parent" goes on the row when it isn't right under its parent already.</summary>
    public bool ShowsParent => HasParent && !IsNested;

    /// <summary>The name of its list, for the row. The store keeps it up to date; it isn't saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProject))]
    public partial string ProjectName { get; set; }

    /// <summary>The colour its row is tinted with (an index into <see cref="TagColors.Palette"/>): its list's, if that list tints its tasks; otherwise -1. The store keeps it up to date; it isn't saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProjectColor))]
    public partial int ProjectColor { get; set; } = Project.NoColor;

    public bool HasProjectColor => ProjectColor != Project.NoColor;

    /// <summary>Its checklists, each with a title and items, shown open on the row.</summary>
    public ObservableCollection<Checklist> Checklists { get; } = [];

    public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "Sem título" : Title;
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
    public bool HasTags => !string.IsNullOrWhiteSpace(Tags);

    /// <summary>Each tag without the '#', for the chips.</summary>
    public IReadOnlyList<TagLabel> TagList => TagLabel.Of(Tags);
    public bool HasChecklist => Checklists.Count > 0;

    /// <summary>Anything for the row's second line: notes or tags. Checklists have their own block.</summary>
    public bool HasDetails => HasNotes || HasTags;

    /// <summary>Done items out of all, across every checklist: "2/5".</summary>
    public string ChecklistSummary => $"{Checklists.Sum(c => c.DoneCount)}/{Checklists.Sum(c => c.Items.Count)}";
    public bool HasProject => ProjectName.Length > 0;

    /// <summary>
    /// When it's planned, for its row in a list of its own: "Hoje", "Esta noite", "Amanhã" or a day
    /// such as "sex, 9 out". Empty for Anytime and Someday, which the list's sections already say.
    /// </summary>
    public string WhenText => When switch
    {
        WhenKind.Today => IsEvening ? "Esta noite" : "Hoje",
        WhenKind.Upcoming when ScheduledDate is { } day => day <= PtDates.Today() ? "Hoje" : PtDates.Relative(day, PtDates.Today()),
        _ => "",
    };

    public bool HasWhenText => When == WhenKind.Today || (When == WhenKind.Upcoming && ScheduledDate is not null);

    public bool HasDeadline => Deadline is not null;
    public string DeadlineText => Deadline is { } d ? PtDates.Relative(d, PtDates.Today()) : "";

    /// <summary>The deadline is today or already past.</summary>
    public bool IsDeadlineDue => Deadline is { } d && d <= PtDates.Today();

    /// <summary>The deadline has passed and the task isn't done: it counts as late.</summary>
    public bool IsOverdue => !IsDone && !IsTrashed && Deadline is { } d && d < PtDates.Today();

    /// <summary>The local day it was completed, or null if it isn't (or the day was never recorded).</summary>
    public DateOnly? CompletedOn => IsDone && CompletedAt is { } c ? DateOnly.FromDateTime(c.LocalDateTime) : null;

    /// <summary>Completes the task, or opens it again.</summary>
    public void SetDone(bool done, DateTimeOffset now)
    {
        IsDone = done;
        CompletedAt = done ? now : null;
    }

    public void MoveToTrash(DateTimeOffset now)
    {
        IsTrashed = true;
        TrashedAt = now;
    }

    public void Restore()
    {
        IsTrashed = false;
        TrashedAt = null;
    }

    /// <summary>The day changed: labels that say "Hoje" or "Amanhã" need to be read again.</summary>
    public void RefreshDates()
    {
        if (HasDeadline)
        {
            OnPropertyChanged(nameof(DeadlineText));
            OnPropertyChanged(nameof(IsDeadlineDue));
            OnPropertyChanged(nameof(IsOverdue));
        }
        if (When == WhenKind.Upcoming)
            OnPropertyChanged(nameof(WhenText));
        if (HasReminder)
            OnPropertyChanged(nameof(ReminderText));
    }

    private void OnChecklistsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (Checklist c in e.NewItems)
                c.ContentChanged += OnChecklistContentChanged;
        if (e.OldItems is not null)
            foreach (Checklist c in e.OldItems)
                c.ContentChanged -= OnChecklistContentChanged;
        OnPropertyChanged(nameof(HasChecklist));
        NotifyChecklist();
    }

    private void OnChecklistContentChanged(object? sender, EventArgs e) => NotifyChecklist();

    // Raised for any change inside the checklists, titles and item texts included: the store saves on it.
    private void NotifyChecklist() => OnPropertyChanged(nameof(ChecklistSummary));
}
