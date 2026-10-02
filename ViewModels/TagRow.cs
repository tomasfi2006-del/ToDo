using CommunityToolkit.Mvvm.ComponentModel;

namespace Teta.ViewModels;

/// <summary>A tag in "Gerir etiquetas": its name as being edited, its colour and how many tasks have it.</summary>
public sealed partial class TagRow : ObservableObject
{
    public TagRow(string name, int count, int color)
    {
        OriginalName = Name = name;
        Count = count;
        Color = color;
    }

    /// <summary>The tag's name before any edit; the tasks have this one.</summary>
    public string OriginalName { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRenamed))]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial int Color { get; set; }

    /// <summary>The delete button was pressed: waiting for "Apagar" or "Cancelar".</summary>
    [ObservableProperty]
    public partial bool IsConfirming { get; set; }

    public int Count { get; }

    public bool IsRenamed => Name.Trim().TrimStart('#') != OriginalName;

    public string Label => "#" + OriginalName;

    public string CountText => Count == 1 ? "1 tarefa" : $"{Count} tarefas";

    public string ConfirmText => Count == 1 ? $"Tirar {Label} da tarefa que a tem?" : $"Tirar {Label} das {Count} tarefas que a têm?";

    // What screen readers (and the smoke test) call each control of the row.
    public string ColorButtonName => $"Cor de {Label}";
    public string NameFieldName => $"Nome de {Label}";
    public string SaveName => $"Guardar o nome de {Label}";
    public string DeleteName => $"Apagar {Label}";
    public string ConfirmDeleteName => $"Confirmar apagar {Label}";
}
