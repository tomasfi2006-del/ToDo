namespace Teta.Models;

public static class TagText
{
    public const int MaxLength = 40;

    private static readonly char[] Separators = [' ', ',', ';', '#', '\t', '\r', '\n'];

    /// <summary>
    /// Tidies what was typed into the tags box: "trabalho, #casa ##Casa" becomes "#trabalho #casa".
    /// Duplicates are dropped ignoring case, keeping the first spelling.
    /// </summary>
    public static string Normalize(string text)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tags = new List<string>();
        foreach (var part in text.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var name = part.Length > MaxLength ? part[..MaxLength] : part;
            if (seen.Add(name))
                tags.Add("#" + name);
        }
        return string.Join(' ', tags);
    }
}
