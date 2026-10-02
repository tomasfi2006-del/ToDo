using CommunityToolkit.Mvvm.ComponentModel;

namespace Teta.ViewModels;

/// <summary>
/// A section heading inside the task list. Instances are reused between refreshes,
/// so a changed count updates in place instead of re-creating the row.
/// </summary>
public sealed partial class GroupHeader : ObservableObject
{
    public GroupHeader(string title, bool isEvening)
    {
        Title = title;
        IsEvening = isEvening;
        Count = "";
    }

    public string Title { get; }

    /// <summary>The "Esta noite" section, shown with a moon.</summary>
    public bool IsEvening { get; }

    [ObservableProperty]
    public partial string Count { get; set; }
}
