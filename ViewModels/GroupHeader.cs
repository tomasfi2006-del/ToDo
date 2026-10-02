using CommunityToolkit.Mvvm.ComponentModel;

namespace Teta.ViewModels;

/// <summary>One bar of the Logbook's chart: how tall, what it says when hovered, and whether it is today.</summary>
public sealed record DayBar(double Height, string Tip, bool IsToday);

/// <summary>
/// A section heading inside the task list. Instances are reused between refreshes,
/// so a changed count updates in place instead of re-creating the row.
/// </summary>
public sealed partial class GroupHeader : ObservableObject
{
    public GroupHeader(string title, bool isEvening, bool isOverdue = false)
    {
        Title = title;
        IsEvening = isEvening;
        IsOverdue = isOverdue;
        Count = "";
    }

    /// <summary>The "Em atraso" section: it has a button to move its tasks to today.</summary>
    public bool IsOverdue { get; }

    public string Title { get; }

    /// <summary>The "Esta noite" section, shown with a moon.</summary>
    public bool IsEvening { get; }

    [ObservableProperty]
    public partial string Count { get; set; }
}
