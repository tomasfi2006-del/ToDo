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

    /// <summary>The tags with <paramref name="tag"/> added at the end, unless it's already there.</summary>
    public static string Add(string text, string tag) => Normalize(text + " " + tag);

    /// <summary>The tags without <paramref name="tag"/> (ignoring case and accents).</summary>
    public static string Remove(string text, string tag)
    {
        var key = TextFold.Fold(tag.TrimStart('#'));
        return string.Join(' ', Split(text).Where(t => TextFold.Fold(t) != key).Select(t => "#" + t));
    }

    /// <summary>The tags with <paramref name="tag"/> renamed to <paramref name="name"/>, in the same place; a repeat goes.</summary>
    public static string Replace(string text, string tag, string name)
    {
        var key = TextFold.Fold(tag.TrimStart('#'));
        return Normalize(string.Join(' ', Split(text).Select(t => TextFold.Fold(t) == key ? name : t)));
    }

    /// <summary>A tag as typed for a name ("#Casa " gives "Casa"), or empty if it can't be one.</summary>
    public static string Clean(string name) => Split(name) is [var only] ? only : "";

    /// <summary>Whether <paramref name="text"/> has the tag, ignoring case and accents.</summary>
    public static bool Has(string text, string tag)
    {
        var key = TextFold.Fold(tag.TrimStart('#'));
        return key.Length > 0 && Split(text).Any(t => TextFold.Fold(t) == key);
    }
}
