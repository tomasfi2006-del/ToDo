using CommunityToolkit.Mvvm.ComponentModel;

namespace Teta.Models;

/// <summary>
/// One of the user's own lists, such as "Casa" or "Trabalho". The interface says "lista"; the
/// code and the data file say project, as Things does, so it isn't confused with the built-in lists.
/// </summary>
public sealed partial class Project : ObservableObject
{
    public Project() => Name = "";

    public Guid Id { get; init; } = Guid.NewGuid();

    public DateTimeOffset? CreatedAt { get; init; }

    [ObservableProperty]
    public partial string Name { get; set; }
}
