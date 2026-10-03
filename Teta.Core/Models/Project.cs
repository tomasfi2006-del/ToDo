using CommunityToolkit.Mvvm.ComponentModel;

namespace Teta.Models;

/// <summary>
/// One of the user's own lists, such as "Casa" or "Trabalho". The interface says "lista"; the
/// code and the data file say project, as Things does, so it isn't confused with the built-in lists.
/// </summary>
public sealed partial class Project : ObservableObject
{
    public Project() => Name = "";

    public Guid Id { get; init; } = Guid.NewGuid();

    public DateTimeOffset? CreatedAt { get; init; }

    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>The list's colour: an index into <see cref="TagColors.Palette"/>, or -1 for none.</summary>
    [ObservableProperty]
    public partial int Color { get; set; } = NoColor;

    /// <summary>The list's icon: one of <see cref="ProjectIcons.All"/>.</summary>
    [ObservableProperty]
    public partial string Icon { get; set; } = ProjectIcons.Default;

    /// <summary>The tasks in the list are tinted with its colour (rows, circles and list icon), wherever they show.</summary>
    [ObservableProperty]
    public partial bool TintTasks { get; set; }

    /// <summary>The area it is grouped under in the side menu, if any.</summary>
    [ObservableProperty]
    public partial Guid? AreaId { get; set; }

    public const int NoColor = -1;
}

/// <summary>The icons a list can have (Segoe Fluent glyphs), with the names screen readers and menus use.</summary>
public static class ProjectIcons
{
    public const string Default = "\uE8FD";

    public static readonly IReadOnlyList<(string Glyph, string Name)> All =
    [
        (Default, "Lista"), ("\uE80F", "Casa"), ("\uE7BF", "Compras"), ("\uE774", "Mundo"),
        ("\uE943", "Código"), ("\uE8A5", "Documento"), ("\uE715", "Correio"), ("\uE717", "Telefone"),
        ("\uE77B", "Pessoa"), ("\uEB52", "Coração"), ("\uE706", "Sol"), ("\uE7C1", "Bandeira"),
    ];

    /// <summary>The glyph if it is one of ours, otherwise the default (a file edited by hand can't break the menu).</summary>
    public static string Clamp(string? glyph) => glyph is not null && All.Any(i => i.Glyph == glyph) ? glyph : Default;

    /// <summary>A colour index in range, or <see cref="Project.NoColor"/>.</summary>
    public static int ClampColor(int? color) => color is { } c && c >= 0 && c < TagColors.Count ? c : Project.NoColor;
}
