using Teta.Models;

namespace Teta.Tasks;

/// <summary>Why a name can't be given to a tag.</summary>
public enum TagNameProblem { None, Missing, TooLong, Invalid }

/// <summary>Changes to a tag across every task: renaming (or merging), deleting, colouring.</summary>
public static class TagOps
{
    /// <summary>The tag registry entry for <paramref name="name"/>, if there is one.</summary>
    public static TagInfo? Find(IEnumerable<TagInfo> tags, string name)
    {
        var key = TextFold.Fold(name.TrimStart('#'));
        return tags.FirstOrDefault(t => TextFold.Fold(t.Name) == key);
    }

    /// <summary>The colour of a tag: the one picked for it, or its default.</summary>
    public static int ColorOf(IEnumerable<TagInfo> tags, string name) =>
        Find(tags, name) is { } info ? TagColors.Clamp(info.Color) : TagColors.Default(name);

    /// <summary>Picks a colour for a tag.</summary>
    public static void SetColor(ICollection<TagInfo> tags, string name, int color)
    {
        if (Find(tags, name) is { } info)
            info.Color = TagColors.Clamp(color);
        else
            tags.Add(new TagInfo(name.TrimStart('#'), TagColors.Clamp(color)));
    }

    public static TagNameProblem Check(string name)
    {
        var trimmed = name.Trim().TrimStart('#');
        if (trimmed.Length == 0)
            return TagNameProblem.Missing;
        if (trimmed.Length > TagText.MaxLength)
            return TagNameProblem.TooLong;
        return TagText.Clean(trimmed) == trimmed ? TagNameProblem.None : TagNameProblem.Invalid;
    }

    public static string Describe(TagNameProblem problem) => problem switch
    {
        TagNameProblem.Missing => "Dá um nome à etiqueta.",
        TagNameProblem.TooLong => $"O nome pode ter até {TagText.MaxLength} caracteres.",
        TagNameProblem.Invalid => "Uma etiqueta é uma palavra, sem espaços, vírgulas nem #.",
        _ => "",
    };

    /// <summary>
    /// Renames a tag on every task that has it. If a tag with the new name already exists, the two
    /// become one (and keep that tag's colour). Returns how many tasks changed.
    /// </summary>
    public static int Rename(IEnumerable<TodoItem> items, ICollection<TagInfo> tags, string name, string newName)
    {
        newName = newName.Trim().TrimStart('#');
        var changed = 0;
        foreach (var item in items)
        {
            if (!TagText.Has(item.Tags, name))
                continue;
            item.Tags = TagText.Replace(item.Tags, name, newName);
            changed++;
        }

        var old = Find(tags, name);
        var target = Find(tags, newName);
        if (old is not null && target is not null && old != target)
            tags.Remove(old);
        else if (old is not null)
            old.Name = newName;
        return changed;
    }

    /// <summary>Takes a tag off every task and forgets its colour. Returns how many tasks changed.</summary>
    public static int Delete(IEnumerable<TodoItem> items, ICollection<TagInfo> tags, string name)
    {
        var changed = 0;
        foreach (var item in items)
        {
            if (!TagText.Has(item.Tags, name))
                continue;
            item.Tags = TagText.Remove(item.Tags, name);
            changed++;
        }
        if (Find(tags, name) is { } info)
            tags.Remove(info);
        return changed;
    }

    /// <summary>Every tag in use, most used first, with how many tasks (trash included) have it.</summary>
    public static IReadOnlyList<(string Name, int Count)> Usage(IEnumerable<TodoItem> items)
    {
        var list = items.ToList();
        return TaskViews.TagsIn(list).Select(t => (t, list.Count(i => TagText.Has(i.Tags, t)))).ToList();
    }

    /// <summary>
    /// Tags to suggest while <paramref name="typed"/> is being written: those that start with it
    /// first, then those that contain it, leaving out the ones in <paramref name="taken"/>.
    /// </summary>
    public static IReadOnlyList<string> Suggest(IEnumerable<string> known, string typed, string taken, int max = 8)
    {
        var key = TextFold.Fold(typed.Trim().TrimStart('#'));
        var candidates = known.Where(t => !TagText.Has(taken, t)).ToList();
        if (key.Length == 0)
            return candidates.Take(max).ToList();
        return candidates.Where(t => TextFold.Fold(t).StartsWith(key, StringComparison.Ordinal))
            .Concat(candidates.Where(t => !TextFold.Fold(t).StartsWith(key, StringComparison.Ordinal) && TextFold.Fold(t).Contains(key, StringComparison.Ordinal)))
            .Take(max)
            .ToList();
    }
}
