using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Teta.Models;
using Teta.Tasks;

namespace Teta.Assistant;

/// <summary>
/// Reads the assistant's JSON answer into an <see cref="AssistantProposal"/>. The answer comes from
/// a model, so everything is checked: what doesn't make sense is dropped or put right, and nothing
/// in it can fail the whole thing except not being JSON at all.
/// </summary>
public static class AssistantParser
{
    public const int MaxTasks = 20;
    public const int MaxSubtasks = 10;
    public const int MaxActions = 20;

    /// <summary>Null if <paramref name="json"/> isn't an answer in the expected shape.</summary>
    public static AssistantProposal? Parse(string json, AssistantContext context, IEnumerable<Project> projects, DateTimeOffset now)
    {
        AnswerDto? answer;
        try
        {
            answer = JsonSerializer.Deserialize(json, AssistantJsonContext.Default.AnswerDto);
        }
        catch (JsonException)
        {
            return null;
        }
        if (answer is null)
            return null;

        var today = DateOnly.FromDateTime(now.LocalDateTime);
        var lists = projects.ToList();
        var tasks = (answer.Tasks ?? []).Select(t => ToTask(t, lists, today, now)).OfType<ProposedTask>().Take(MaxTasks).ToList();
        var actions = (answer.Actions ?? []).Select(a => ToAction(a, context, today)).OfType<ProposedAction>().Take(MaxActions).ToList();
        return new AssistantProposal((answer.Reply ?? "").Trim(), tasks, actions);
    }

    private static ProposedTask? ToTask(TaskDto dto, List<Project> lists, DateOnly today, DateTimeOffset now)
    {
        var title = string.Join(' ', (dto.Title ?? "").Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        if (title.Length == 0)
            return null;
        if (title.Length > TaskDraft.MaxTitleLength)
            title = title[..TaskDraft.MaxTitleLength];

        var draft = new TaskDraft { Title = title, Notes = (dto.Notes ?? "").Trim() };
        if (draft.Notes.Length > TaskDraft.MaxNotesLength)
            draft.Notes = draft.Notes[..TaskDraft.MaxNotesLength];
        draft.Tags = TagText.Normalize(string.Join(' ', dto.Tags ?? []));

        if (ProjectNamed(lists, dto.List) is { } project)
            draft.ProjectId = project.Id;

        var date = Day(dto.Date);
        var when = Enum.TryParse<WhenChoice>(dto.When, ignoreCase: true, out var w) && Enum.IsDefined(w) ? w : date is null ? WhenChoice.Inbox : WhenChoice.Date;
        // A day that isn't ahead is today; a "Date" with no day is the day it was said for, or nothing.
        if (when == WhenChoice.Date)
        {
            if (date is null)
                when = WhenChoice.Inbox;
            else if (date <= today)
            {
                when = WhenChoice.Today;
                date = null;
            }
        }
        else
        {
            date = null;
        }
        draft.When = when;
        draft.Date = date;

        if (Day(dto.Deadline) is { } deadline && deadline >= today)
            draft.Deadline = deadline;
        if (Moment(dto.Reminder) is { } at && at > now.AddMinutes(-1))
            draft.Reminder = at;
        if (Enum.TryParse<RepeatKind>(dto.Repeat, ignoreCase: true, out var repeat) && Enum.IsDefined(repeat))
            draft.Repeat = repeat;

        foreach (var sub in (dto.Subtasks ?? []).Select(s => (s ?? "").Trim()).Where(s => s.Length > 0).Take(MaxSubtasks))
            draft.Subtasks.Add(new DraftSubtaskItem(sub.Length > TaskDraft.MaxTitleLength ? sub[..TaskDraft.MaxTitleLength] : sub));
        draft.HasSubtasksSection = draft.Subtasks.Count > 0;

        // Anything that would still stop the task from being made drops it, rather than offering it.
        return draft.Check(today) == DraftProblem.None ? new ProposedTask(Describe(draft, lists, today), draft) : null;
    }

    private static ProposedAction? ToAction(ActionDto dto, AssistantContext context, DateOnly today)
    {
        if (dto.TaskId is null || !context.Tasks.TryGetValue(dto.TaskId.Trim(), out var task))
            return null;
        var name = $"«{task.DisplayTitle}»";
        switch (dto.Type?.Trim().ToLowerInvariant())
        {
            case "complete":
                return new ProposedAction(ProposedActionKind.Complete, task, $"Concluir {name}", null, null);
            case "reschedule":
                var date = Day(dto.Date);
                var when = Enum.TryParse<WhenChoice>(dto.When, ignoreCase: true, out var w) && Enum.IsDefined(w) ? w : date is null ? (WhenChoice?)null : WhenChoice.Date;
                if (when is null)
                    return null;
                if (when == WhenChoice.Date && date is null)
                    return null;
                if (when == WhenChoice.Date && date <= today)
                {
                    when = WhenChoice.Today;
                    date = null;
                }
                if (when != WhenChoice.Date)
                    date = null;
                return new ProposedAction(ProposedActionKind.Reschedule, task, $"Mudar {name} para {Where(when.Value, date, today)}", when, date);
        }
        return null;
    }

    private static Project? ProjectNamed(List<Project> lists, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var key = TextFold.Fold(ListNames.Clean(name));
        return lists.FirstOrDefault(p => TextFold.Fold(ListNames.Clean(p.Name)) == key);
    }

    private static DateOnly? Day(string? text) =>
        DateOnly.TryParseExact(text?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    // "2026-10-07T18:30", read on this computer's clock.
    private static DateTimeOffset? Moment(string? text)
    {
        if (!DateTime.TryParse(text?.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal | DateTimeStyles.AdjustToUniversal, out var utc))
            return null;
        var local = utc.ToLocalTime();
        return TaskReminders.At(DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local));
    }

    private static string Where(WhenChoice when, DateOnly? date, DateOnly today) => when switch
    {
        WhenChoice.Date when date is { } d => PtDates.Relative(d, today).ToLowerInvariant(),
        WhenChoice.Today => "hoje",
        WhenChoice.Evening => "hoje à noite",
        WhenChoice.Tomorrow => "amanhã",
        WhenChoice.Anytime => "a qualquer altura",
        WhenChoice.Someday => "algum dia",
        _ => "a entrada",
    };

    // "Ligar à avó · amanhã · 18:00 · #família · lista Casa", what the card says.
    private static string Describe(TaskDraft draft, List<Project> lists, DateOnly today)
    {
        var parts = new List<string> { draft.Title };
        if (draft.When is not WhenChoice.Inbox)
            parts.Add(Where(draft.When, draft.Date, today));
        if (draft.Deadline is { } deadline)
            parts.Add($"prazo {PtDates.Relative(deadline, today).ToLowerInvariant()}");
        if (draft.Reminder is { } at)
            parts.Add($"lembrete {TaskReminders.Describe(at, today).ToLowerInvariant()}");
        if (draft.Repeat != RepeatKind.None)
            parts.Add(TaskRepeat.Describe(draft.Repeat).ToLowerInvariant());
        if (draft.Tags.Length > 0)
            parts.Add(draft.Tags);
        if (lists.FirstOrDefault(p => p.Id == draft.ProjectId) is { } project)
            parts.Add($"lista {project.Name}");
        if (draft.Subtasks.Count > 0)
            parts.Add(draft.Subtasks.Count == 1 ? "1 subtarefa" : $"{draft.Subtasks.Count} subtarefas");
        return string.Join(" · ", parts);
    }
}

internal sealed class AnswerDto
{
    public string? Reply { get; set; }
    public List<TaskDto>? Tasks { get; set; }
    public List<ActionDto>? Actions { get; set; }
}

internal sealed class TaskDto
{
    public string? Title { get; set; }
    public string? Notes { get; set; }
    public string? When { get; set; }
    public string? Date { get; set; }
    public string? Deadline { get; set; }
    public string? Reminder { get; set; }
    public string? List { get; set; }
    public string? Repeat { get; set; }
    public List<string>? Tags { get; set; }
    public List<string>? Subtasks { get; set; }
}

internal sealed class ActionDto
{
    public string? Type { get; set; }
    public string? TaskId { get; set; }
    public string? When { get; set; }
    public string? Date { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(AnswerDto))]
internal sealed partial class AssistantJsonContext : JsonSerializerContext;
