using Teta.Models;

namespace Teta.Tasks;

/// <summary>Why a name can't be given to a list.</summary>
public enum ListNameProblem { None, Missing, TooLong, Taken }

/// <summary>The rules for naming a list of the user's own.</summary>
public static class ListNames
{
    public const int MaxLength = 60;

    private static readonly char[] Spaces = [' ', '\t', '\r', '\n'];

    /// <summary>The name as it's kept: one line, trimmed, with single spaces.</summary>
    public static string Clean(string name) => string.Join(' ', name.Split(Spaces, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// The first problem with naming a list <paramref name="name"/>, given the <paramref name="lists"/>
    /// there are. Two names clash when they differ only in case or accents ("Casa" and "casá");
    /// <paramref name="self"/>, the list being renamed, doesn't clash with itself.
    /// </summary>
    public static ListNameProblem Check(string name, IEnumerable<Project> lists, Project? self = null) =>
        Check(name, lists.Where(p => p != self).Select(p => p.Name));

    /// <summary>The same rules for any name that must differ from <paramref name="others"/> (areas, headings).</summary>
    public static ListNameProblem Check(string name, IEnumerable<string> others)
    {
        var clean = Clean(name);
        if (clean.Length == 0)
            return ListNameProblem.Missing;
        if (clean.Length > MaxLength)
            return ListNameProblem.TooLong;
        var key = TextFold.Fold(clean);
        return others.Any(other => TextFold.Fold(Clean(other)) == key) ? ListNameProblem.Taken : ListNameProblem.None;
    }

    public static string Describe(ListNameProblem problem) => problem switch
    {
        ListNameProblem.Missing => "Dá um nome à lista.",
        ListNameProblem.TooLong => $"O nome pode ter até {MaxLength} caracteres.",
        ListNameProblem.Taken => "Já tens uma lista com esse nome.",
        _ => "",
    };
}
