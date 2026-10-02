using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Teta.Models;
using Teta.Tasks;
using Teta.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;

namespace Teta;

// Dragging tasks: into another order in the list, onto another task (it becomes a subtask), or
// onto a list in the side menu (its "Quando", one of the user's lists, or the Trash).
public sealed partial class MainPage
{
    // Where a drop over the list would go.
    private enum DropKind { None, Before, After, Onto }

    private List<TodoItem> _dragged = [];
    private NavigationViewItem? _dropTarget;

    private void TaskList_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        _dragged = e.Items.OfType<TodoItem>().ToList();
        if (_dragged.Count == 0)
        {
            e.Cancel = true;
            return;
        }
        e.Data.SetText(string.Join(Environment.NewLine, _dragged.Select(i => i.DisplayTitle)));
        e.Data.RequestedOperation = DataPackageOperation.Move;
    }

    private void TaskList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        _dragged = [];
        HighlightDropTarget(null);
    }

    // The heading of a list that the tasks being dragged are over, if any.
    private Heading? HeadingUnder(Point point) =>
        _dragged.Count > 0 && RowAt(point) is (GroupHeader { HeadingId: { } id }, _)
            ? ViewModel.Store.Headings.FirstOrDefault(h => h.Id == id)
            : null;

    private void TaskList_DragOver(object sender, DragEventArgs e)
    {
        if (HeadingUnder(e.GetPosition(TaskList)) is { } heading)
        {
            e.AcceptedOperation = DataPackageOperation.Move;
            e.DragUIOverride.Caption = $"Pôr sob «{heading.Title}»";
            e.DragUIOverride.IsGlyphVisible = false;
            return;
        }
        var (kind, target) = DropAt(e.GetPosition(TaskList));
        if (kind == DropKind.None || target is null)
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }
        e.AcceptedOperation = DataPackageOperation.Move;
        e.DragUIOverride.Caption = kind == DropKind.Onto ? $"Tornar subtarefa de «{target.DisplayTitle}»" : "Mover para aqui";
        e.DragUIOverride.IsGlyphVisible = false;
    }

    private void TaskList_Drop(object sender, DragEventArgs e)
    {
        if (HeadingUnder(e.GetPosition(TaskList)) is { } heading)
        {
            ViewModel.AssignHeading(_dragged, heading);
            return;
        }
        var (kind, target) = DropAt(e.GetPosition(TaskList));
        var dragged = _dragged;
        if (target is null || dragged.Count == 0)
            return;
        switch (kind)
        {
            case DropKind.Onto:
                ViewModel.NestUnder(dragged, target);
                break;
            case DropKind.Before:
                ViewModel.MoveTasks(dragged, Neighbour(target, -1, dragged), target);
                break;
            case DropKind.After:
                ViewModel.MoveTasks(dragged, target, Neighbour(target, +1, dragged));
                break;
        }
    }

    /// <summary>
    /// The task row under <paramref name="point"/> and where on it: the middle half makes the dragged
    /// tasks its subtasks (when allowed), the edges put them before or after it. Reordering only
    /// happens within a section, in lists that keep a dragged order.
    /// </summary>
    private (DropKind Kind, TodoItem? Target) DropAt(Point point)
    {
        if (_dragged.Count == 0 || RowAt(point) is not (TodoItem target, var bounds) || _dragged.Contains(target))
            return (DropKind.None, null);

        var share = (point.Y - bounds.Y) / Math.Max(bounds.Height, 1);
        var canNest = _dragged.All(d => Subtasks.CanNest(ViewModel.Store.Items, d, target));
        if (canNest && share is > 0.25 and < 0.75)
            return (DropKind.Onto, target);
        if (!ViewModel.CanReorder || _dragged.Any(d => SectionOf(d) != SectionOf(target)))
            return canNest ? (DropKind.Onto, target) : (DropKind.None, null);
        return (share < 0.5 ? DropKind.Before : DropKind.After, target);
    }

    // The realized row under a point of the list, with its bounds in the list's coordinates.
    private (object? Item, Rect Bounds) RowAt(Point point)
    {
        for (var i = 0; i < ViewModel.Rows.Count; i++)
        {
            if (TaskList.ContainerFromIndex(i) is not FrameworkElement container)
                continue;
            var bounds = container.TransformToVisual(TaskList).TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
            if (bounds.Contains(point))
                return (ViewModel.Rows[i], bounds);
        }
        return (null, default);
    }

    // The header a row falls under (null for the first, untitled section).
    private GroupHeader? SectionOf(TodoItem item)
    {
        var index = ViewModel.Rows.IndexOf(item);
        for (var i = index - 1; i >= 0; i--)
            if (ViewModel.Rows[i] is GroupHeader header)
                return header;
        return null;
    }

    // The task row next to target, skipping the ones being dragged; null at the end of its section.
    private TodoItem? Neighbour(TodoItem target, int step, List<TodoItem> dragged)
    {
        for (var i = ViewModel.Rows.IndexOf(target) + step; i >= 0 && i < ViewModel.Rows.Count; i += step)
        {
            switch (ViewModel.Rows[i])
            {
                case GroupHeader:
                    return null;
                case TodoItem item when !dragged.Contains(item):
                    return item;
            }
        }
        return null;
    }

    // The side menu's lists take dropped tasks too. Called once the menu items exist.
    private void AllowDrops(NavigationViewItem item)
    {
        if (TargetOf(item) is not { } target || !TaskOrder.Accepts(target.View))
            return;
        item.AllowDrop = true;
        item.DragOver += (_, e) =>
        {
            if (_dragged.Count == 0)
                return;
            e.AcceptedOperation = DataPackageOperation.Move;
            e.DragUIOverride.Caption = target.View == ViewKind.Trash ? "Apagar" : $"Mover para «{NameOf(target)}»";
            e.DragUIOverride.IsGlyphVisible = false;
            HighlightDropTarget(item);
        };
        item.DragLeave += (_, _) => HighlightDropTarget(null);
        item.Drop += (_, _) =>
        {
            HighlightDropTarget(null);
            if (TargetOf(item) is { } now)
                ViewModel.DropOn(_dragged, now.View, now.Project);
        };
    }

    private static (ViewKind View, Project? Project)? TargetOf(NavigationViewItem item) => item.Tag switch
    {
        string tag when Enum.TryParse<ViewKind>(tag, out var view) => (view, null),
        ListEntry entry => (ViewKind.Project, entry.Project),
        _ => null,
    };

    private static string NameOf((ViewKind View, Project? Project) target) =>
        target.Project?.Name ?? TaskViews.Title(target.View);

    // The menu item under a drag shows that it will take it.
    private void HighlightDropTarget(NavigationViewItem? item)
    {
        if (ReferenceEquals(item, _dropTarget))
            return;
        _dropTarget?.ClearValue(BackgroundProperty);
        _dropTarget = item;
        if (item is not null && Application.Current.Resources.TryGetValue("SubtleFillColorSecondaryBrush", out var brush) && brush is Brush fill)
            item.Background = fill;
    }
}
