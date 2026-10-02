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
    /// The colours, in order: vermelho, laranja, amarelo, verde, turquesa, azul, roxo, rosa. Mid tones,
    /// so a faint wash of them reads on light and dark alike; <see cref="TagShades"/> derives the rest.
    /// </summary>
    public static readonly IReadOnlyList<Rgb> Palette =
    [
        new(0xE5, 0x48, 0x4D),
        new(0xF7, 0x6B, 0x15),
        new(0xE2, 0xA3, 0x1B),
        new(0x30, 0xA4, 0x6C),
        new(0x12, 0xA5, 0x94),
        new(0x00, 0x90, 0xFF),
        new(0x8E, 0x4E, 0xC6),
        new(0xD6, 0x40, 0x9F),
    ];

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
