using Teta.Models;
using Teta.Tasks;

namespace Teta.Assistant;

/// <summary>
/// What the assistant is told about the tasks: a short text, and which task each short id (t1, t2…)
/// is. Ids are short so that real ones never leave the app and so the model can't make one up that works.
/// </summary>
public sealed record AssistantContext(string Text, IReadOnlyDictionary<string, TodoItem> Tasks);

public static class AssistantContextBuilder
{
    /// <summary>Most tasks listed, so a big list stays cheap and fast.</summary>
    public const int MaxTasks = 200;

    private const int MaxTitle = 120;
    private static readonly string[] Weekdays = ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado"];

    public static AssistantContext Build(IEnumerable<TodoItem> items, IEnumerable<Project> projects, DateTimeOffset now)
    {
        var local = now.LocalDateTime;
        var today = DateOnly.FromDateTime(local);
        var text = new System.Text.StringBuilder();
        text.AppendLine($"Hoje é {Weekdays[(int)local.DayOfWeek]}, {today:yyyy-MM-dd}, {local:HH:mm}.");
        var lists = projects.Select(p => p.Name).ToList();
        text.AppendLine(lists.Count == 0 ? "Listas: nenhuma." : $"Listas: {string.Join(", ", lists)}.");

        // Late tasks first, then today's, then the rest in their own order.
        var open = items.Where(TaskViews.IsOpen).ToList();
        var ordered = open
            .OrderBy(i => TaskViews.IsOverdue(i, today) ? 0 : TaskViews.ViewOf(i, today) == ViewKind.Today ? 1 : 2)
            .ThenBy(i => i.Order)
            .Take(MaxTasks)
            .ToList();

        var tasks = new Dictionary<string, TodoItem>();
        text.AppendLine(ordered.Count == 0 ? "Tarefas abertas: nenhuma." : "Tarefas abertas (id | título | quando | prazo | lista | etiquetas):");
        for (var n = 0; n < ordered.Count; n++)
        {
            var item = ordered[n];
            var id = $"t{n + 1}";
            tasks[id] = item;
            text.AppendLine(string.Join(" | ", id, Clean(item.DisplayTitle), When(item, today), Deadline(item, today), item.ProjectName.Length > 0 ? Clean(item.ProjectName) : "sem lista", item.HasTags ? item.Tags : "sem etiquetas"));
        }
        if (open.Count > ordered.Count)
            text.AppendLine($"(mais {open.Count - ordered.Count} tarefas abertas não listadas)");
        return new AssistantContext(text.ToString().TrimEnd(), tasks);
    }

    private static string When(TodoItem item, DateOnly today) => TaskViews.ViewOf(item, today) switch
    {
        ViewKind.Today => item.IsEvening ? "hoje à noite" : "hoje",
        ViewKind.Upcoming => $"em {item.ScheduledDate:yyyy-MM-dd}",
        ViewKind.Anytime => "a qualquer altura",
        ViewKind.Someday => "algum dia",
        _ => "na entrada",
    };

    private static string Deadline(TodoItem item, DateOnly today) => item.Deadline is not { } d
        ? "sem prazo"
        : d < today ? $"prazo {d:yyyy-MM-dd} (em atraso)" : $"prazo {d:yyyy-MM-dd}";

    // One line, no separators of ours, not too long.
    private static string Clean(string text)
    {
        text = string.Join(' ', text.Split(['\r', '\n', '\t', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return text.Length <= MaxTitle ? text : text[..(MaxTitle - 1)] + "…";
    }
}
