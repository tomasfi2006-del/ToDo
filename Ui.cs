using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Teta.Models;
using Teta.ViewModels;
using Windows.UI.Text;

namespace Teta;

/// <summary>Small functions used from x:Bind in XAML.</summary>
public static class Ui
{
    public static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility Collapsed(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility VisibleIf(string? text) => Visible(!string.IsNullOrEmpty(text));

    public static Visibility CollapsedIf(string? text) => Collapsed(!string.IsNullOrEmpty(text));

    public static Visibility VisibleIfPositive(int count) => Visible(count > 0);

    public static bool IsPositive(int count) => count > 0;

    public static TextDecorations Strike(bool done) => done ? TextDecorations.Strikethrough : TextDecorations.None;

    public static double Dim(bool done) => done ? 0.45 : 1.0;

    public static bool Not(bool value) => !value;

    /// <summary>What the round button of a task says to a screen reader.</summary>
    public static string CheckName(string title, bool done) => done ? $"Reabrir {title}" : $"Concluir {title}";

    public static string CheckTip(bool done) => done ? "Reabrir" : "Concluir";

    /// <summary>What a screen reader says for a task row.</summary>
    public static string Describe(TodoItem item)
    {
        var parts = new List<string> { item.DisplayTitle };
        if (item.HasDeadline)
            parts.Add($"prazo {item.DeadlineText.ToLowerInvariant()}");
        if (item.HasChecklist)
            parts.Add($"checklist {item.ChecklistSummary}");
        if (item.HasNotes)
            parts.Add("com notas");
        if (item.HasTags)
            parts.Add(item.Tags);
        return string.Join(", ", parts);
    }
}

/// <summary>Picks the header or task template for the flat task list.</summary>
public sealed partial class RowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Header { get; set; }

    public DataTemplate? Task { get; set; }

    protected override DataTemplate SelectTemplateCore(object item) => (item is GroupHeader ? Header : Task)!;

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
