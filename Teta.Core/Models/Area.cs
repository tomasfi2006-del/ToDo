using CommunityToolkit.Mvvm.ComponentModel;

namespace Teta.Models;

/// <summary>A group of the user's lists in the side menu, such as "Casa" or "Trabalho".</summary>
public sealed partial class Area : ObservableObject
{
    public Area() => Name = "";

    public Guid Id { get; init; } = Guid.NewGuid();

    [ObservableProperty]
    public partial string Name { get; set; }
}

/// <summary>A title that divides one of the user's lists into blocks. A task belongs to at most one.</summary>
public sealed partial class Heading : ObservableObject
{
    public Heading() => Title = "";

    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The list it divides.</summary>
    public Guid ProjectId { get; init; }

    [ObservableProperty]
    public partial string Title { get; set; }
}
