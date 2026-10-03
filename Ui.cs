using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Teta.Models;
using Teta.Tasks;
using Teta.ViewModels;
using Windows.UI.Text;

namespace Teta;

/// <summary>Small functions used from x:Bind in XAML.</summary>
public static class Ui
{
    /// <summary>The theme the person picked in "Aparência"; Default follows Windows.</summary>
    public static ElementTheme ThemeOverride { get; set; }

    /// <summary>
    /// A brush from the resources, for the theme on screen. The application's own lookup follows
    /// Windows' theme, which isn't the one on screen once "Claro" or "Escuro" is picked, so then the
    /// brush is found in that theme's dictionary.
    /// </summary>
    public static Brush Res(string key)
    {
        var resources = Application.Current.Resources;
        if (ThemeOverride != ElementTheme.Default && (ThemeOverride == ElementTheme.Dark) != (Application.Current.RequestedTheme == ApplicationTheme.Dark)
            && Find(resources, ThemeOverride == ElementTheme.Dark ? "Default" : "Light", key) is Brush found)
            return found;
        return (Brush)resources[key];
    }

    private static object? Find(ResourceDictionary dictionary, string theme, string key)
    {
        try
        {
            if (dictionary.ThemeDictionaries.TryGetValue(theme, out var themed) && themed is ResourceDictionary themes && themes.TryGetValue(key, out var value))
                return value;
            foreach (var merged in dictionary.MergedDictionaries)
                if (Find(merged, theme, key) is { } deeper)
                    return deeper;
        }
        catch (Exception)
        {
            // A dictionary that can't be searched is skipped: the caller falls back to its own lookup.
        }
        return null;
    }

    public static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility Visible(int count) => Visible(count > 0);

    public static Visibility Collapsed(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility VisibleIf(string? text) => Visible(!string.IsNullOrEmpty(text));

    public static Visibility CollapsedIf(string? text) => Collapsed(!string.IsNullOrEmpty(text));

    public static Visibility VisibleIfPositive(int count) => Visible(count > 0);

    public static bool IsPositive(int count) => count > 0;

    public static TextDecorations Strike(bool done) => done ? TextDecorations.Strikethrough : TextDecorations.None;

    public static double Dim(bool done) => done ? 0.45 : 1.0;

    public static bool Not(bool value) => !value;

    // The assistant's conversation: what the person says on the right, in the accent colour.
    public static HorizontalAlignment ChatAlign(bool isUser) => isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left;

    public static Brush ChatBubble(bool isUser, bool isError) => Res(
        isUser ? "AccentFillColorDefaultBrush" : isError ? "SystemFillColorCriticalBackgroundBrush" : "ControlFillColorSecondaryBrush");

    public static Brush ChatText(bool isUser) => Res(isUser ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush");

    public static bool Either(bool a, bool b) => a || b;

    public static bool AnyOf(bool a, bool b, bool c, bool d) => a || b || c || d;

    /// <summary>A bar of the Logbook's chart: today's in the accent colour, the others softer.</summary>
    public static Brush BarBrush(bool isToday) => Res(isToday ? "AccentFillColorDefaultBrush" : "ControlStrongFillColorDefaultBrush");

    /// <summary>Rows closer together ("Aparência"). The page draws the rows again when it changes.</summary>
    public static bool Compact { get; set; }

    /// <summary>A row's padding: a subtask under its parent sits further in.</summary>
    public static Thickness RowPadding(bool nested) => new(nested ? 30 : 0, Compact ? 4 : 9, 0, Compact ? 4 : 9);

    /// <summary>"↳ Mudança", for a subtask away from its parent.</summary>
    public static string ParentLabel(string name) => "↳ " + name;

    private static readonly SolidColorBrush[] TagBrushes =
        TagColors.Palette.Select(c => new SolidColorBrush(Windows.UI.Color.FromArgb(255, c.R, c.G, c.B))).ToArray();

    /// <summary>The names of the tag colours, in the order of <see cref="ColorBrush"/>.</summary>
    public static readonly string[] TagColorNames = ["Vermelho", "Laranja", "Amarelo", "Verde", "Turquesa", "Azul", "Roxo", "Rosa"];

    /// <summary>A tag colour in full, for picking one.</summary>
    public static SolidColorBrush ColorBrush(int color) => TagBrushes[TagColors.Clamp(color)];

    private static readonly Dictionary<(int Color, int Percent), SolidColorBrush> Tints = [];

    /// <summary>A list's colour as a faint wash (<paramref name="percent"/> opaque), for what sits in the list: it reads on light and dark alike. Null without a colour.</summary>
    public static SolidColorBrush? Tint(int color, int percent)
    {
        if (color < 0 || color >= TagColors.Count)
            return null;
        if (!Tints.TryGetValue((color, percent), out var brush))
        {
            var c = TagColors.Palette[color];
            Tints[(color, percent)] = brush = new SolidColorBrush(Windows.UI.Color.FromArgb((byte)(255 * percent / 100), c.R, c.G, c.B));
        }
        return brush;
    }

    /// <summary>A task row in a list that has a colour is washed with it.</summary>
    public static Brush? RowTint(int color) => Tint(color, 12);

    /// <summary>The open circle of a task: in its list's colour, or neutral.</summary>
    public static Brush CircleBrush(int color) => ColorBrushOrNull(color) ?? Res("ControlStrongStrokeColorDefaultBrush");

    /// <summary>The done circle of a task: its list's colour, or the accent.</summary>
    public static Brush DoneBrush(int color) => ColorBrushOrNull(color) ?? Res("AccentFillColorDefaultBrush");

    /// <summary>The small list icon on a row: its list's colour, or quiet grey.</summary>
    public static Brush ListIconBrush(int color) => ColorBrushOrNull(color) ?? Res("TextFillColorTertiaryBrush");

    private static SolidColorBrush? ColorBrushOrNull(int color) => color >= 0 && color < TagColors.Count ? TagBrushes[color] : null;

    /// <summary>What a screen reader says for a tag's × button.</summary>
    public static string RemoveTagName(string name) => $"Tirar a etiqueta {name}";

    /// <summary>A tag in the bar: an outline, or filled in while it filters the list.</summary>
    public static TagLook FilterLook(bool active) => active ? TagLook.Active : TagLook.Outline;

    public static string FilterTip(bool active) => active ? "Mostrar todas as tarefas" : "Mostrar só as tarefas com esta etiqueta";

    /// <summary>The nearest element above <paramref name="element"/> that matches, if any.</summary>
    public static DependencyObject? FindAncestor(DependencyObject element, Func<DependencyObject, bool> match)
    {
        for (var e = VisualTreeHelper.GetParent(element); e is not null; e = VisualTreeHelper.GetParent(e))
            if (match(e))
                return e;
        return null;
    }

    /// <summary>The first element below <paramref name="root"/> that matches, if any.</summary>
    public static T? FindDescendant<T>(DependencyObject root, Func<T, bool> match) where T : class
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found && match(found))
                return found;
            if (FindDescendant(child, match) is { } deeper)
                return deeper;
        }
        return null;
    }

    /// <summary>Focuses the text box tagged <paramref name="tag"/> inside <paramref name="root"/>.</summary>
    public static void FocusTagged(DependencyObject root, string tag) =>
        FindDescendant<TextBox>(root, box => box.Tag as string == tag)?.Focus(FocusState.Programmatic);

    /// <summary>The "Lista" button: the list's name, or "Sem lista".</summary>
    public static string ListLabel(string? name) => string.IsNullOrEmpty(name) ? "Sem lista" : name;

    /// <summary>The icon beside "Hoje", "Esta noite" or a day, on a row in one of the user's lists.</summary>
    public static string WhenGlyph(WhenKind when, bool isEvening) =>
        when == WhenKind.Today ? (isEvening ? "\uE708" : "\uE735") : "\uE787";

    /// <summary>What the round button of a task says to a screen reader.</summary>
    public static string CheckName(string title, bool done) => done ? $"Reabrir {title}" : $"Concluir {title}";

    public static string CheckTip(bool done) => done ? "Reabrir" : "Concluir";

    private static readonly SolidColorBrush FavoriteGold = new(Windows.UI.Color.FromArgb(255, 0xF5, 0x9E, 0x0B));

    public static Brush FavoriteBrush(bool isFavorite) =>
        isFavorite ? FavoriteGold : Res("TextFillColorTertiaryBrush");

    public static string FavoriteGlyph(bool isFavorite) => isFavorite ? "\uE735" : "\uE734";

    public static string FavoriteTip(bool isFavorite) => isFavorite ? "Tirar dos favoritos" : "Adicionar aos favoritos";

    public static string FavoriteName(string title, bool isFavorite) =>
        isFavorite ? $"Tirar {title} dos favoritos" : $"Adicionar {title} aos favoritos";

    public static Brush LogbookPillBg(int currentMode, int pillMode) =>
        currentMode == pillMode
            ? Res("CardBackgroundFillColorDefaultBrush")
            : Res("SubtleFillColorTransparentBrush");

    public static Brush LogbookPillFg(int currentMode, int pillMode) =>
        currentMode == pillMode
            ? Res("TextFillColorPrimaryBrush")
            : Res("TextFillColorSecondaryBrush");

    public static Brush ComposerWhenBrush(WhenChoice when) => when switch
    {
        WhenChoice.Inbox => Res("TetaInboxBrush"),
        WhenChoice.Today => Res("TetaTodayBrush"),
        WhenChoice.Evening => Res("TetaEveningBrush"),
        WhenChoice.Tomorrow => Res("TetaUpcomingBrush"),
        WhenChoice.Anytime => Res("TetaAnytimeBrush"),
        WhenChoice.Someday => Res("TetaSomedayBrush"),
        _ => Res("TextFillColorSecondaryBrush"),
    };

    public static Brush PillHighlightBg(bool active) => active
        ? Res("SubtleFillColorTertiaryBrush")
        : Res("SubtleFillColorSecondaryBrush");

    /// <summary>The "Repetir" button of the details pane: how often, or "Não repetir".</summary>
    public static string RepeatLabel(RepeatKind repeat) => TaskRepeat.Describe(repeat);

    /// <summary>What a screen reader says for a task row.</summary>
    public static string Describe(TodoItem item)
    {
        var parts = new List<string> { item.DisplayTitle };
        if (item.HasParent)
            parts.Add($"subtarefa de {item.ParentName}");
        if (item.HasSubtasks)
            parts.Add($"subtarefas {item.SubtaskSummary}");
        if (item.HasProject)
            parts.Add($"lista {item.ProjectName}");
        if (item.HasDeadline)
            parts.Add($"prazo {item.DeadlineText.ToLowerInvariant()}");
        if (item.IsRepeating)
            parts.Add($"repete-se {item.RepeatText.ToLowerInvariant()}");
        if (item.HasReminder)
            parts.Add($"lembrete {item.ReminderText.ToLowerInvariant()}");
        if (item.HasChecklist)
            parts.Add($"checklist {item.ChecklistSummary}");
        if (item.HasNotes)
            parts.Add("com notas");
        if (item.HasTags)
            parts.Add(item.Tags);
        return string.Join(", ", parts);
    }
}

/// <summary>Picks the header or task template for the flat task list.</summary>
public sealed partial class RowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Header { get; set; }

    /// <summary>A task row that names its list.</summary>
    public DataTemplate? Task { get; set; }

    /// <summary>A task row in one of the user's lists, which says when instead.</summary>
    public DataTemplate? ListTask { get; set; }

    /// <summary>The rows are one of the user's lists. Set it before the rows change.</summary>
    public bool InList { get; set; }

    protected override DataTemplate SelectTemplateCore(object item) => (item is GroupHeader ? Header : InList ? ListTask : Task)!;

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}

/// <summary>The "Lista" menu of the composer and the details pane, filled each time it opens.</summary>
/// <summary>Fills a "Repetir" menu: "Não repetir" and how often, with a tick on the current one.</summary>
public static class RepeatMenu
{
    public static void Fill(MenuFlyout menu, RepeatKind current, Action<RepeatKind> choose)
    {
        menu.Items.Clear();
        foreach (var kind in TaskRepeat.Choices)
        {
            if (kind == RepeatKind.Daily)
                menu.Items.Add(new MenuFlyoutSeparator());
            var item = new MenuFlyoutItem { Text = TaskRepeat.Describe(kind) };
            if (kind == current)
                item.Icon = new FontIcon { Glyph = "\uE73E" };
            item.Click += (_, _) => choose(kind);
            menu.Items.Add(item);
        }
    }
}

/// <summary>The "Cor" and "Ícone" submenus of a list's actions: pick a colour and an icon for it.</summary>
public static class ListStyleMenu
{
    /// <param name="target">The list the menu is for, asked when an item is picked (the header's menu serves whichever list is on screen).</param>
    public static IEnumerable<MenuFlyoutItemBase> Items(Func<Project?> target)
    {
        var colour = new MenuFlyoutSubItem { Text = "Cor", Icon = new FontIcon { Glyph = "\uE790" } };
        colour.Items.Add(Pick("Sem cor", new FontIcon { Glyph = "\u25CB" }, () => Set(target(), p => p.Color = Project.NoColor)));
        for (var i = 0; i < TagColors.Count; i++)
        {
            var index = i;
            colour.Items.Add(Pick(Ui.TagColorNames[i], new FontIcon { Glyph = "\u25CF", Foreground = Ui.ColorBrush(i) }, () => Set(target(), p => p.Color = index)));
        }

        var icon = new MenuFlyoutSubItem { Text = "Ícone", Icon = new FontIcon { Glyph = ProjectIcons.Default } };
        foreach (var (glyph, name) in ProjectIcons.All)
        {
            var chosen = glyph;
            icon.Items.Add(Pick(name, new FontIcon { Glyph = glyph }, () => Set(target(), p => p.Icon = chosen)));
        }

        // Colours the tasks of the list itself, not only its entry in the menu. Ticked by Sync each time the menu opens.
        var tint = new ToggleMenuFlyoutItem { Text = "Tingir as tarefas", Icon = new FontIcon { Glyph = "\uE790" }, Tag = TintTag };
        AutomationProperties.SetName(tint, "Tingir as tarefas");
        tint.Click += (_, _) => Set(target(), p => p.TintTasks = tint.IsChecked);
        return [colour, icon, tint];
    }

    private const string TintTag = "tint";

    /// <summary>Ticks "Tingir as tarefas" if <paramref name="project"/> has it on. Called as the menu opens.</summary>
    public static void Sync(IEnumerable<MenuFlyoutItemBase> items, Project? project)
    {
        foreach (var item in items)
            if (item is ToggleMenuFlyoutItem { Tag: TintTag } toggle)
                toggle.IsChecked = project?.TintTasks == true;
    }

    private static void Set(Project? project, Action<Project> change)
    {
        if (project is not null)
            change(project);
    }

    private static MenuFlyoutItem Pick(string text, FontIcon glyph, Action apply)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = glyph };
        AutomationProperties.SetName(item, text);
        item.Click += (_, _) => apply();
        return item;
    }

    /// <summary>The brush of a list's colour, or null for none (the caller keeps its own).</summary>
    public static SolidColorBrush? BrushOf(Project project) => project.Color == Project.NoColor ? null : Ui.ColorBrush(project.Color);
}

public static class ListMenu
{
    /// <param name="current">The list picked now, if any.</param>
    /// <param name="choose">Called with the list picked, or null for "Sem lista".</param>
    /// <param name="createList">Asks for a new list to pick; without it, there is no "Nova lista…".</param>
    public static void Fill(MenuFlyout menu, IEnumerable<Project> lists, Guid? current, Action<Project?> choose, Func<Task<Project?>>? createList)
    {
        menu.Items.Clear();
        menu.Items.Add(Choice("Sem lista", null, current is null, choose));
        var first = true;
        foreach (var project in lists)
        {
            if (first)
                menu.Items.Add(new MenuFlyoutSeparator());
            first = false;
            menu.Items.Add(Choice(project.Name, project, project.Id == current, choose));
        }
        if (createList is null)
            return;
        menu.Items.Add(new MenuFlyoutSeparator());
        var create = new MenuFlyoutItem { Text = "Nova lista…", Icon = new FontIcon { Glyph = "\uE710" } };
        create.Click += async (_, _) =>
        {
            if (await createList() is { } project)
                choose(project);
        };
        menu.Items.Add(create);
    }

    private static RadioMenuFlyoutItem Choice(string text, Project? project, bool isChecked, Action<Project?> choose)
    {
        var item = new RadioMenuFlyoutItem { Text = text, GroupName = "Lista", IsChecked = isChecked };
        item.Click += (_, _) => choose(project);
        return item;
    }
}
