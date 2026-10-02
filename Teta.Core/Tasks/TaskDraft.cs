using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Teta.Models;

namespace Teta.Tasks;

/// <summary>The "Quando" choices offered when creating a task.</summary>
public enum WhenChoice { Inbox, Today, Evening, Tomorrow, Date, Anytime, Someday }

/// <summary>Why a draft can't become a task yet.</summary>
public enum DraftProblem { None, MissingTitle, TitleTooLong, NotesTooLong, MissingDate, DateInPast, DeadlineInPast }

/// <summary>
/// What the task composer edits. Nothing reaches the store until <see cref="TryCreate"/>,
/// so typing in the composer costs nothing anywhere else.
/// </summary>
public sealed partial class TaskDraft : ObservableObject
{
    public const int MaxTitleLength = 500;
    public const int MaxNotesLength = 10_000;
    public const int MaxChecklistItemLength = Checklist.MaxTextLength;

    public TaskDraft()
    {
        Title = Notes = Tags = PendingTag = "";
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTitle))]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; }

    /// <summary>Free text such as "#casa trabalho"; tidied by <see cref="TagText.Normalize"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TagList))]
    public partial string Tags { get; set; }

    /// <summary>Each tag without the '#', for the chips.</summary>
    public IReadOnlyList<TagLabel> TagList => TagLabel.Of(Tags);

    /// <summary>What's typed in the "add tag" box and not added yet; it counts when the task is created.</summary>
    [ObservableProperty]
    public partial string PendingTag { get; set; }

    [ObservableProperty]
    public partial WhenChoice When { get; set; }

    /// <summary>The list the task goes in. It follows the same rule as a task: a list means not the Inbox.</summary>
    [ObservableProperty]
    public partial Guid? ProjectId { get; set; }

    /// <summary>The day picked when <see cref="When"/> is <see cref="WhenChoice.Date"/>.</summary>
    [ObservableProperty]
    public partial DateOnly? Date { get; set; }

    [ObservableProperty]
    public partial DateOnly? Deadline { get; set; }

    /// <summary>How often the task comes back once completed.</summary>
    [ObservableProperty]
    public partial RepeatKind Repeat { get; set; }

    /// <summary>When to remind about the task.</summary>
    [ObservableProperty]
    public partial DateTimeOffset? Reminder { get; set; }

    /// <summary>The checklists being written, each with a title and items.</summary>
    public ObservableCollection<DraftChecklist> Checklists { get; } = [];

    /// <summary>Subtasks being written for this task.</summary>
    public ObservableCollection<DraftSubtaskItem> Subtasks { get; } = [];

    [ObservableProperty]
    public partial string PendingSubtask { get; set; } = "";

    [ObservableProperty]
    public partial bool HasSubtasksSection { get; set; }

    public void AddPendingSubtask()
    {
        if (CleanTitle(PendingSubtask) is { Length: > 0 } title)
        {
            Subtasks.Add(new DraftSubtaskItem(title));
            HasSubtasksSection = true;
        }
        PendingSubtask = "";
    }

    public IReadOnlyList<string> CollectSubtasks() =>
        Subtasks.Select(s => s.Title.Trim())
                .Append(PendingSubtask?.Trim() ?? "")
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .ToList();

    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);

    /// <summary>
    /// Something was typed or picked that would be lost by clearing. "Quando" and the list don't
    /// count: they follow the list on screen until something is typed.
    /// </summary>
    public bool IsDirty =>
        HasTitle || !string.IsNullOrWhiteSpace(Notes) || !string.IsNullOrWhiteSpace(Tags) || !string.IsNullOrWhiteSpace(PendingTag) ||
        Date is not null || Deadline is not null || Repeat != RepeatKind.None || Reminder is not null || Checklists.Any(c => !c.IsEmpty) ||
        Subtasks.Count > 0 || !string.IsNullOrWhiteSpace(PendingSubtask);

    /// <summary>The first thing stopping the draft from becoming a task.</summary>
    public DraftProblem Check(DateOnly today)
    {
        // Date problems first: they can be shown before a title is typed.
        if (When == WhenChoice.Date)
        {
            if (Date is not { } date) return DraftProblem.MissingDate;
            if (date < today) return DraftProblem.DateInPast;
        }
        if (Deadline is { } deadline && deadline < today) return DraftProblem.DeadlineInPast;

        var title = CleanTitle(Title);
        if (title.Length == 0) return DraftProblem.MissingTitle;
        if (title.Length > MaxTitleLength) return DraftProblem.TitleTooLong;
        if (Notes.Trim().Length > MaxNotesLength) return DraftProblem.NotesTooLong;
        return DraftProblem.None;
    }

    public static string Describe(DraftProblem problem) => problem switch
    {
        DraftProblem.MissingTitle => "Escreve o que há para fazer.",
        DraftProblem.TitleTooLong => $"O título pode ter até {MaxTitleLength} caracteres.",
        DraftProblem.NotesTooLong => $"As notas podem ter até {MaxNotesLength} caracteres.",
        DraftProblem.MissingDate => "Escolhe o dia.",
        DraftProblem.DateInPast => "Esse dia já passou.",
        DraftProblem.DeadlineInPast => "O prazo já passou.",
        _ => "",
    };

    /// <summary>Turns the draft into a task, or returns null with the reason.</summary>
    public TodoItem? TryCreate(DateOnly today, DateTimeOffset now, out DraftProblem problem)
    {
        problem = Check(today);
        if (problem != DraftProblem.None)
            return null;

        var item = new TodoItem
        {
            CreatedAt = now,
            Title = CleanTitle(Title),
            Notes = Notes.Trim(),
            Tags = TagText.Normalize(Tags + " " + PendingTag),
            Deadline = Deadline,
            Repeat = Repeat,
            Reminder = Reminder,
        };

        TaskSchedule.Apply(item, When, Date, today);
        TaskSchedule.AssignProject(item, ProjectId);

        // Blank checklists are dropped; an item still being typed counts.
        foreach (var draft in Checklists)
        {
            var checklist = new Checklist { Title = Checklist.Clip(draft.Title) };
            foreach (var text in draft.Items.Select(i => i.Text).Append(draft.PendingItem))
                if (Checklist.Clip(text) is { Length: > 0 } clean)
                    checklist.Items.Add(new ChecklistItem { Text = clean });
            if (checklist.HasTitle || checklist.Items.Count > 0)
                item.Checklists.Add(checklist);
        }

        return item;
    }

    /// <summary>Empties every field and selects <paramref name="when"/> and the list <paramref name="projectId"/>.</summary>
    public void Clear(WhenChoice when, Guid? projectId = null)
    {
        Title = Notes = Tags = PendingTag = "";
        Date = null;
        Deadline = null;
        Repeat = RepeatKind.None;
        Reminder = null;
        Checklists.Clear();
        Subtasks.Clear();
        PendingSubtask = "";
        HasSubtasksSection = false;
        ProjectId = projectId;
        When = when;
    }

    /// <summary>The choice that keeps a task created in <paramref name="view"/> in that list.</summary>
    public static WhenChoice DefaultFor(ViewKind view) => view switch
    {
        ViewKind.Today => WhenChoice.Today,
        ViewKind.Upcoming => WhenChoice.Tomorrow,
        ViewKind.Anytime or ViewKind.Project => WhenChoice.Anytime,
        ViewKind.Someday => WhenChoice.Someday,
        _ => WhenChoice.Inbox,
    };

    partial void OnWhenChanged(WhenChoice value)
    {
        if (value == WhenChoice.Inbox)
            ProjectId = null;
    }

    partial void OnProjectIdChanged(Guid? value)
    {
        if (value is not null && When == WhenChoice.Inbox)
            When = WhenChoice.Anytime;
    }

    /// <summary>Adds what's in the "add tag" box as a tag, and empties the box.</summary>
    public void AddPendingTag()
    {
        if (TagText.Split(PendingTag).Count > 0)
            Tags = TagText.Add(Tags, PendingTag);
        PendingTag = "";
    }

    // A pasted title can carry line breaks; a title is one line.
    private static string CleanTitle(string title) =>
        string.Join(' ', title.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}

/// <summary>A checklist in the composer.</summary>
public sealed partial class DraftChecklist : ObservableObject
{
    public DraftChecklist() => Title = PendingItem = "";

    [ObservableProperty]
    public partial string Title { get; set; }

    public ObservableCollection<DraftChecklistItem> Items { get; } = [];

    /// <summary>What's typed in the "add item" box and not added yet.</summary>
    [ObservableProperty]
    public partial string PendingItem { get; set; }

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(PendingItem) && Items.All(i => string.IsNullOrWhiteSpace(i.Text));

    /// <summary>Adds what's in the "add item" box as an item, and empties the box.</summary>
    public void AddPending()
    {
        if (Checklist.Clip(PendingItem) is { Length: > 0 } text)
            Items.Add(new DraftChecklistItem(text));
        PendingItem = "";
    }
}

public sealed partial class DraftChecklistItem : ObservableObject
{
    public DraftChecklistItem(string text = "") => Text = text;

    [ObservableProperty]
    public partial string Text { get; set; }
}

public sealed partial class DraftSubtaskItem : ObservableObject
{
    public DraftSubtaskItem(string title = "") => Title = title;

    [ObservableProperty]
    public partial string Title { get; set; }
}

