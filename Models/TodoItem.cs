using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Teta.Models;

public enum WhenKind { Inbox, Today, Upcoming, Anytime, Someday }

public enum DayPart { Morning, Afternoon, Evening }

/// <summary>
/// A single to-do. It is both the stored model and the row's view model, so the
/// list template binds straight to it.
/// </summary>
public partial class TodoItem : ObservableObject
{
    public TodoItem()
    {
        Title = Notes = ProjectName = Tags = "";
        Checklist.CollectionChanged += OnChecklistChanged;
    }

    public Guid Id { get; init; } = Guid.NewGuid();

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    public partial string Notes { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CompletedText))]
    public partial DateTimeOffset? CompletedAt { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WhenLabel), nameof(WhenGlyph))]
    public partial WhenKind When { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WhenLabel), nameof(WhenGlyph))]
    public partial DayPart DayPart { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WhenLabel))]
    public partial DateTimeOffset? ScheduledDate { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeadlineText), nameof(HasDeadline))]
    public partial DateTimeOffset? Deadline { get; set; }

    [ObservableProperty]
    public partial Guid? ProjectId { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProject), nameof(ProjectLabel))]
    public partial string ProjectName { get; set; }

    [ObservableProperty]
    public partial bool IsTrashed { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTags))]
    public partial string Tags { get; set; }

    /// <summary>UI-only: the row is open as a card.</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    public ObservableCollection<ChecklistItem> Checklist { get; } = [];

    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
    public bool HasTags => !string.IsNullOrWhiteSpace(Tags);
    public bool HasProject => !string.IsNullOrEmpty(ProjectName);
    public string ProjectLabel => HasProject ? ProjectName : "Projeto";
    public bool HasDeadline => Deadline is not null;
    public string DeadlineText => Deadline is { } d ? PtDates.Relative(d.LocalDateTime.Date) : "";
    public string CompletedText => CompletedAt is { } c ? c.LocalDateTime.ToString("HH:mm") : "";
    public bool HasChecklist => Checklist.Count > 0;
    public string ChecklistSummary => $"{Checklist.Count(c => c.IsDone)}/{Checklist.Count}";

    /// <summary>Open, or done today: stays in its list struck through until tomorrow, like Things.</summary>
    public bool IsLive => !IsTrashed && (!IsDone || CompletedAt?.LocalDateTime.Date == DateTime.Today);

    public string WhenLabel => When switch
    {
        WhenKind.Today => DayPart == DayPart.Evening ? "Esta noite" : "Hoje",
        WhenKind.Upcoming => ScheduledDate is { } d ? PtDates.Relative(d.LocalDateTime.Date) : "Próximos",
        WhenKind.Anytime => "A qualquer altura",
        WhenKind.Someday => "Algum dia",
        _ => "Quando",
    };

    public string WhenGlyph => When switch
    {
        WhenKind.Today => DayPart == DayPart.Evening ? "" : "",
        WhenKind.Upcoming => "",
        WhenKind.Anytime => "",
        WhenKind.Someday => "",
        _ => "",
    };

    public static DayPart CurrentDayPart() => DateTime.Now.Hour switch
    {
        < 12 => DayPart.Morning,
        < 18 => DayPart.Afternoon,
        _ => DayPart.Evening,
    };

    partial void OnIsDoneChanged(bool value) => CompletedAt = value ? DateTimeOffset.Now : null;

    [RelayCommand]
    private void ToggleDone() => IsDone = !IsDone;

    [RelayCommand]
    private void SetWhen(string? kind)
    {
        ScheduledDate = null;
        switch (kind)
        {
            case "today":
                When = WhenKind.Today;
                DayPart = CurrentDayPart() == DayPart.Evening ? DayPart.Afternoon : CurrentDayPart();
                break;
            case "evening":
                When = WhenKind.Today;
                DayPart = DayPart.Evening;
                break;
            case "tomorrow":
                When = WhenKind.Upcoming;
                ScheduledDate = new DateTimeOffset(DateTime.Today.AddDays(1));
                break;
            case "anytime":
                When = WhenKind.Anytime;
                break;
            case "someday":
                When = WhenKind.Someday;
                break;
            default:
                When = WhenKind.Inbox;
                break;
        }
    }

    [RelayCommand]
    private void Trash()
    {
        IsExpanded = false;
        IsTrashed = true;
    }

    [RelayCommand]
    private void Restore() => IsTrashed = false;

    public void AddChecklistItem(string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
            Checklist.Add(new ChecklistItem { Text = text.Trim() });
    }

    private void OnChecklistChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (ChecklistItem c in e.NewItems)
            {
                c.Owner = this;
                c.PropertyChanged += OnChecklistItemChanged;
            }
        if (e.OldItems is not null)
            foreach (ChecklistItem c in e.OldItems)
                c.PropertyChanged -= OnChecklistItemChanged;
        NotifyChecklist();
    }

    private void OnChecklistItemChanged(object? sender, PropertyChangedEventArgs e) => NotifyChecklist();

    private void NotifyChecklist()
    {
        OnPropertyChanged(nameof(HasChecklist));
        OnPropertyChanged(nameof(ChecklistSummary));
    }
}

public partial class ChecklistItem : ObservableObject
{
    public ChecklistItem() => Text = "";

    [ObservableProperty]
    public partial string Text { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    internal TodoItem? Owner { get; set; }

    [RelayCommand]
    private void Remove() => Owner?.Checklist.Remove(this);
}

public partial class Project : ObservableObject
{
    public Project()
    {
        Name = "";
        Progress = -1;
    }

    public Guid Id { get; init; } = Guid.NewGuid();

    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>Percentage of finished tasks, or -1 when the project is empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText))]
    public partial int Progress { get; set; }

    public string ProgressText => Progress < 0 ? "" : $"{Progress}%";
}

/// <summary>Portuguese date labels, written out so they don't depend on ICU data.</summary>
public static class PtDates
{
    private static readonly string[] Days = ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado"];
    private static readonly string[] ShortDays = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"];
    private static readonly string[] Months = ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];
    private static readonly string[] ShortMonths = ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];

    public static string Long(DateTime d) => $"{Days[(int)d.DayOfWeek]}, {d.Day} de {Months[d.Month - 1]}";

    public static string Short(DateTime d) => $"{ShortDays[(int)d.DayOfWeek]}, {d.Day} {ShortMonths[d.Month - 1]}";

    public static string Relative(DateTime d, bool longForm = false)
    {
        var today = DateTime.Today;
        if (d == today) return "Hoje";
        if (d == today.AddDays(1)) return "Amanhã";
        if (d == today.AddDays(-1)) return "Ontem";
        return longForm ? Long(d) : Short(d);
    }
}
