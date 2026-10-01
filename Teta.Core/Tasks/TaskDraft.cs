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
    public const int MaxChecklistItemLength = 300;

    public TaskDraft()
    {
        Title = Notes = Tags = "";
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTitle))]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; }

    /// <summary>Free text such as "#casa trabalho"; tidied by <see cref="TagText.Normalize"/>.</summary>
    [ObservableProperty]
    public partial string Tags { get; set; }

    [ObservableProperty]
    public partial WhenChoice When { get; set; }

    /// <summary>The day picked when <see cref="When"/> is <see cref="WhenChoice.Date"/>.</summary>
    [ObservableProperty]
    public partial DateOnly? Date { get; set; }

    [ObservableProperty]
    public partial DateOnly? Deadline { get; set; }

    public ObservableCollection<DraftChecklistItem> Checklist { get; } = [];

    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);

    /// <summary>Something was typed or picked that would be lost by clearing.</summary>
    public bool IsDirty =>
        HasTitle || !string.IsNullOrWhiteSpace(Notes) || !string.IsNullOrWhiteSpace(Tags) ||
        Date is not null || Deadline is not null || Checklist.Any(c => !string.IsNullOrWhiteSpace(c.Text));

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
            Tags = TagText.Normalize(Tags),
            Deadline = Deadline,
        };

        switch (When)
        {
            case WhenChoice.Today:
                item.When = WhenKind.Today;
                break;
            case WhenChoice.Evening:
                item.When = WhenKind.Today;
                item.IsEvening = true;
                break;
            case WhenChoice.Tomorrow:
                item.When = WhenKind.Upcoming;
                item.ScheduledDate = today.AddDays(1);
                break;
            case WhenChoice.Date when Date == today:
                item.When = WhenKind.Today;
                break;
            case WhenChoice.Date:
                item.When = WhenKind.Upcoming;
                item.ScheduledDate = Date;
                break;
            case WhenChoice.Anytime:
                item.When = WhenKind.Anytime;
                break;
            case WhenChoice.Someday:
                item.When = WhenKind.Someday;
                break;
            default:
                item.When = WhenKind.Inbox;
                break;
        }

        foreach (var entry in Checklist)
        {
            var text = entry.Text.Trim();
            if (text.Length > 0)
                item.Checklist.Add(new ChecklistItem { Text = text.Length > MaxChecklistItemLength ? text[..MaxChecklistItemLength] : text });
        }

        return item;
    }

    /// <summary>Empties every field and selects <paramref name="when"/>.</summary>
    public void Clear(WhenChoice when)
    {
        Title = Notes = Tags = "";
        Date = null;
        Deadline = null;
        Checklist.Clear();
        When = when;
    }

    /// <summary>The choice that keeps a task created in <paramref name="view"/> in that list.</summary>
    public static WhenChoice DefaultFor(ViewKind view) => view switch
    {
        ViewKind.Today => WhenChoice.Today,
        ViewKind.Upcoming => WhenChoice.Tomorrow,
        ViewKind.Anytime => WhenChoice.Anytime,
        ViewKind.Someday => WhenChoice.Someday,
        _ => WhenChoice.Inbox,
    };

    // A pasted title can carry line breaks; a title is one line.
    private static string CleanTitle(string title) =>
        string.Join(' ', title.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}

public sealed partial class DraftChecklistItem : ObservableObject
{
    public DraftChecklistItem(string text = "") => Text = text;

    [ObservableProperty]
    public partial string Text { get; set; }
}
