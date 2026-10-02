namespace Teta.Models;

public static class TagText
{
    public const int MaxLength = 40;

    private static readonly char[] Separators = [' ', ',', ';', '#', '\t', '\r', '\n'];

    /// <summary>
    /// Tidies what was typed into the tags box: "trabalho, #casa ##Casa" becomes "#trabalho #casa".
    /// Duplicates are dropped ignoring case and accents, keeping the first spelling.
    /// </summary>
    public static string Normalize(string text) => string.Join(' ', Split(text).Select(tag => "#" + tag));

    /// <summary>The tags in <paramref name="text"/>, without the '#' and each once: "#casa trabalho" gives "casa" and "trabalho".</summary>
    public static IReadOnlyList<string> Split(string text)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var tags = new List<string>();
        foreach (var part in text.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var name = part.Length > MaxLength ? part[..MaxLength] : part;
            if (seen.Add(TextFold.Fold(name)))
                tags.Add(name);
        }
        return tags;
    }

    /// <summary>Whether <paramref name="text"/> has the tag, ignoring case and accents.</summary>
    public static bool Has(string text, string tag)
    {
        var key = TextFold.Fold(tag.TrimStart('#'));
        return key.Length > 0 && Split(text).Any(t => TextFold.Fold(t) == key);
    }
}
