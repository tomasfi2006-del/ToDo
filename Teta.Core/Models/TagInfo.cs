using CommunityToolkit.Mvvm.ComponentModel;

namespace Teta.Models;

/// <summary>What the app keeps about a tag besides the tasks that have it: its colour.</summary>
public sealed partial class TagInfo : ObservableObject
{
    public TagInfo(string name, int color)
    {
        Name = name;
        Color = color;
    }

    /// <summary>Without the '#'.</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>One of the <see cref="TagColors.Count"/> colours.</summary>
    [ObservableProperty]
    public partial int Color { get; set; }
}

/// <summary>A tag as a chip shows it: the name without '#', and the text with it.</summary>
public sealed record TagLabel(string Name)
{
    public string Text => "#" + Name;

    public static IReadOnlyList<TagLabel> Of(string tags) => TagText.Split(tags).Select(t => new TagLabel(t)).ToList();
}

/// <summary>The tag colours: a fixed set the interface draws, picked by number.</summary>
public static class TagColors
{
    public const int Count = 8;

    /// <summary>
    /// The colour a tag has until one is picked: always the same for the same name (ignoring
    /// case and accents), so "#casa" looks the same everywhere and after a restart.
    /// </summary>
    public static int Default(string name)
    {
        // FNV-1a: string.GetHashCode changes from run to run.
        var hash = 2166136261;
        foreach (var c in TextFold.Fold(name.Trim().TrimStart('#')))
            hash = (hash ^ c) * 16777619;
        return (int)(hash % Count);
    }

    public static int Clamp(int color) => color is >= 0 and < Count ? color : 0;
}
