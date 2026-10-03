using Teta.Models;
using Teta.Tasks;

namespace Teta.Assistant;

/// <summary>A task the assistant offers to create, as a draft the app turns into a task (and its subtasks) once accepted.</summary>
public sealed record ProposedTask(string Summary, TaskDraft Draft);

public enum ProposedActionKind { Complete, Reschedule }

/// <summary>A change the assistant offers to make to a task there already is.</summary>
public sealed record ProposedAction(ProposedActionKind Kind, TodoItem Task, string Summary, WhenChoice? When, DateOnly? Date);

/// <summary>What the assistant said and what it offers to do. Nothing happens until the person accepts.</summary>
public sealed record AssistantProposal(string Reply, IReadOnlyList<ProposedTask> Tasks, IReadOnlyList<ProposedAction> Actions)
{
    public bool HasOffers => Tasks.Count > 0 || Actions.Count > 0;
}
