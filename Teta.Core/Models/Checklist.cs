using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Teta.Models;

/// <summary>A named checklist inside a task ("Compras", "Antes de sair"). A task can have several.</summary>
public sealed partial class Checklist : ObservableObject
{
    public const int MaxTextLength = 300;

    public Checklist()
    {
        Title = "";
        Items.CollectionChanged += OnItemsChanged;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTitle), nameof(DisplayTitle))]
    public partial string Title { get; set; }

    public ObservableCollection<ChecklistItem> Items { get; } = [];

    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);

    public string DisplayTitle => HasTitle ? Title : "Checklist";

    public int DoneCount => Items.Count(i => i.IsDone);

    /// <summary>"2/5".</summary>
    public string Summary => $"{DoneCount}/{Items.Count}";

    /// <summary>Anything in it changed: the title, an item, or which items are done.</summary>
    public event EventHandler? ContentChanged;

    /// <summary>Text cut to the length a title or item can have.</summary>
    public static string Clip(string text)
    {
        text = text.Trim();
        return text.Length > MaxTextLength ? text[..MaxTextLength] : text;
    }

    partial void OnTitleChanged(string value) => ContentChanged?.Invoke(this, EventArgs.Empty);

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (ChecklistItem c in e.NewItems)
                c.PropertyChanged += OnItemChanged;
        if (e.OldItems is not null)
            foreach (ChecklistItem c in e.OldItems)
                c.PropertyChanged -= OnItemChanged;
        Notify();
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e) => Notify();

    private void Notify()
    {
        OnPropertyChanged(nameof(DoneCount));
        OnPropertyChanged(nameof(Summary));
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }
}

public partial class ChecklistItem : ObservableObject
{
    public ChecklistItem() => Text = "";

    [ObservableProperty]
    public partial string Text { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }
}
