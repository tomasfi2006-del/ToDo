using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Teta.Models;

namespace Teta.ViewModels;

/// <summary>A list in the side menu: its name and how many of its tasks are done.</summary>
public sealed partial class ListEntry : ObservableObject
{
    public ListEntry(Project project)
    {
        Project = project;
        Progress = ProgressText = "";
        project.PropertyChanged += OnProjectChanged;
        SetProgress(0, 0);
    }

    public Project Project { get; }

    public string Name => Project.Name;

    /// <summary>"2/5", or nothing for an empty list.</summary>
    [ObservableProperty]
    public partial string Progress { get; set; }

    /// <summary>"2 de 5 concluídas", for the header and screen readers.</summary>
    [ObservableProperty]
    public partial string ProgressText { get; set; }

    public void SetProgress(int done, int total)
    {
        Progress = total == 0 ? "" : $"{done}/{total}";
        ProgressText = Describe(done, total);
    }

    // What the menu shows wherever it falls back to text.
    public override string ToString() => Name;

    /// <summary>Stops following the list, once it's gone from the menu.</summary>
    public void Detach() => Project.PropertyChanged -= OnProjectChanged;

    public static string Describe(int done, int total) => total switch
    {
        0 => "Sem tarefas",
        1 => $"{done} de 1 concluída",
        _ => $"{done} de {total} concluídas",
    };

    private void OnProjectChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Project.Name))
            OnPropertyChanged(nameof(Name));
    }
}

/// <summary>A tag in the bar above a list. Picking one shows only the tasks that have it.</summary>
public sealed partial class TagChip(string name) : ObservableObject
{
    /// <summary>The tag without the '#'.</summary>
    public string Name { get; } = name;

    public string Label => "#" + Name;

    [ObservableProperty]
    public partial bool IsActive { get; set; }
}
