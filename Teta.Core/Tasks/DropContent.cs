namespace Teta.Tasks;

/// <summary>What a task made from something dragged onto the window starts with.</summary>
public sealed record DroppedTask(string Title, string Notes);

/// <summary>
/// Turns what was dragged onto the window (a text selection, a link from a browser, files from
/// Explorer) into tasks: files make one task each, with the path in the notes; a link or a text
/// makes one task, titled by its first line.
/// </summary>
public static class DropContent
{
    public static IReadOnlyList<DroppedTask> ToTasks(string? text, Uri? link, IEnumerable<string> files)
    {
        var paths = files.Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
        if (paths.Count > 0)
            return paths.Select(p => new DroppedTask(Clip(FileName(p)), Notes(p))).ToList();

        text = text?.Trim();
        link ??= AsLink(text);
        var body = text is not null && link is not null && SameLink(text, link) ? "" : text ?? "";

        if (link is not null)
        {
            // A link with words dragged along (a headline, say) takes them as its title.
            var title = FirstLine(body) is { Length: > 0 } words ? words : Describe(link);
            var rest = FirstLine(body) is { Length: > 0 } ? Rest(body) : body;
            return [new DroppedTask(Clip(title), Notes(string.Join("\n\n", new[] { link.ToString(), rest }.Where(s => s.Length > 0))))];
        }

        if (FirstLine(body) is not { Length: > 0 } first)
            return [];
        return [new DroppedTask(Clip(first), Notes(Rest(body)))];
    }

    // The last part of a path, with either kind of slash (Path.GetFileName only knows this system's).
    private static string FileName(string path) =>
        path.Trim().TrimEnd('\\', '/').Split('\\', '/').LastOrDefault(part => part.Length > 0) ?? path;

    /// <summary>The text as a link, when that is all it is.</summary>
    public static Uri? AsLink(string? text) =>
        text is not null && !text.Any(char.IsWhiteSpace) && Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri : null;

    // "example.com/page", for a link with nothing else to call it.
    private static string Describe(Uri link)
    {
        var path = link.AbsolutePath.Trim('/');
        return path.Length == 0 ? link.Host : $"{link.Host}/{path}";
    }

    private static bool SameLink(string text, Uri link) => AsLink(text) is { } parsed && parsed == link;

    private static string FirstLine(string text) =>
        text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";

    private static string Rest(string text) =>
        string.Join('\n', text.Split(['\r', '\n'], StringSplitOptions.TrimEntries).SkipWhile(l => l.Length == 0).Skip(1)).Trim();

    private static string Clip(string title)
    {
        title = string.Join(' ', title.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries));
        return title.Length <= TaskDraft.MaxTitleLength ? title : title[..(TaskDraft.MaxTitleLength - 1)] + "…";
    }

    private static string Notes(string notes) =>
        notes.Length <= TaskDraft.MaxNotesLength ? notes : notes[..TaskDraft.MaxNotesLength];
}
