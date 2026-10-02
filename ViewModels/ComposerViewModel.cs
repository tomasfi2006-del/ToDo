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
    public ComposerViewModel()
    {
        Error = "";
        Draft.PropertyChanged += OnDraftChanged;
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

    // CalendarDatePicker works in DateTimeOffset; the draft in plain days.
    public DateTimeOffset? DateValue
    {
        get => ToOffset(Draft.Date);
        set => Draft.Date = ToDay(value);
    }

    public DateTimeOffset? DeadlineValue
    {
        get => ToOffset(Draft.Deadline);
        set => Draft.Deadline = ToDay(value);
    }

    /// <summary>Earliest day the pickers offer.</summary>
    public DateTimeOffset MinDate => ToOffset(PtDates.Today())!.Value;

    public void Revalidate()
    {
        var problem = Draft.Check(PtDates.Today());
        Error = problem is DraftProblem.None or DraftProblem.MissingTitle ? "" : TaskDraft.Describe(problem);
        CanCreate = IsReady && problem == DraftProblem.None;
    }

    partial void OnIsReadyChanged(bool value) => Revalidate();

    private void OnDraftChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TaskDraft.When):
                OnPropertyChanged(nameof(IsDateChoice));
                break;
            case nameof(TaskDraft.Date):
                OnPropertyChanged(nameof(DateValue));
                break;
            case nameof(TaskDraft.Deadline):
                OnPropertyChanged(nameof(DeadlineValue));
                OnPropertyChanged(nameof(HasDeadline));
                break;
            case nameof(TaskDraft.Title) or nameof(TaskDraft.Notes):
                break;
            default:
                return;
        }
        Revalidate();
    }

    // Noon, so no time zone or daylight-saving shift can move the day.
    private static DateTimeOffset? ToOffset(DateOnly? day) =>
        day is { } d ? new DateTimeOffset(d.ToDateTime(new TimeOnly(12, 0))) : null;

    // The picker reports the chosen day in local time.
    private static DateOnly? ToDay(DateTimeOffset? value) =>
        value is { } v ? DateOnly.FromDateTime(v.LocalDateTime) : null;
}
