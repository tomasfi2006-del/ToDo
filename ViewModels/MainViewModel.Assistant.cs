using CommunityToolkit.Mvvm.ComponentModel;
using Teta.Assistant;
using Teta.Models;
using Teta.Tasks;

namespace Teta.ViewModels;

// What the assistant offers, once the person has accepted it.
public sealed partial class MainViewModel
{
    /// <summary>The assistant's pane is open, in the details pane's place.</summary>
    [ObservableProperty]
    public partial bool IsAssistantOpen { get; set; }

    /// <summary>
    /// Makes the tasks and does the changes of <paramref name="proposal"/>, as one change that Ctrl+Z
    /// undoes. A task that was completed or trashed since the offer is left alone. Says what it did.
    /// </summary>
    public string ApplyProposal(AssistantProposal proposal)
    {
        if (!Store.IsReady)
            return "As tarefas ainda estão a carregar. Tenta daqui a pouco.";
        var today = PtDates.Today();
        var now = DateTimeOffset.Now;

        // Snapshots first, while the tasks are as they were.
        var targets = proposal.Actions.Where(a => TaskViews.IsOpen(a.Task)).ToList();
        var before = Family(targets.Select(a => a.Task)).Select(TaskSnapshot.Of).ToList();
        foreach (var action in targets)
        {
            if (action.Kind == ProposedActionKind.Complete)
                Subtasks.SetDone(Store.Items, action.Task, true, now);
            else if (action.When is { } when)
                BulkOps.Choose([action.Task], when, action.Date, today);
        }

        var created = new List<TodoItem>();
        foreach (var offer in proposal.Tasks)
        {
            var subtasks = offer.Draft.CollectSubtasks();
            var item = offer.Draft.TryCreate(today, now, out _);
            if (item is null)
                continue;
            // The list may have been deleted since the offer: the task then goes without one.
            if (item.ProjectId is not null && Store.FindProject(item.ProjectId) is null)
                TaskSchedule.AssignProject(item, null);
            Store.Add(item);
            created.Add(item);
            foreach (var title in subtasks)
            {
                var child = Subtasks.Create(item, title, now);
                Store.Add(child);
                created.Add(child);
            }
        }

        if (targets.Count == 0 && created.Count == 0)
            return "Nada para fazer: as tarefas já mudaram.";
        var made = created.Count(t => !t.IsSubtask);
        var parts = new List<string>();
        if (made > 0)
            parts.Add(made == 1 ? "1 tarefa criada" : $"{made} tarefas criadas");
        if (targets.Count > 0)
            parts.Add(targets.Count == 1 ? "1 tarefa mudada" : $"{targets.Count} tarefas mudadas");
        var text = string.Join(" e ", parts) + ".";
        // "Tarefa criada." as the rest of the app says it.
        if (text == "1 tarefa criada.")
            text = "Tarefa criada.";
        ShowUndoNotice(text, _undo.RememberCreated("Pedido do assistente.", created, now, before));
        return text;
    }
}
