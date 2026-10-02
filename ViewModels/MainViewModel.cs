using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Teta.Models;
using Teta.Services;
using Windows.UI;

namespace Teta.ViewModels;

public enum ViewKind { Inbox, Today, Upcoming, Anytime, Someday, Logbook, Trash, Project }

/// <summary>
/// A section heading inside the task list. Instances are reused between refreshes
/// so a changed count updates in place instead of re-creating the row.
/// </summary>
public sealed partial class GroupHeader : ObservableObject
{
    public GroupHeader(string title, string glyph, Color color)
    {
        Title = title.ToUpperInvariant();
        Glyph = glyph;
        Color = color;
        Count = "";
    }

    public string Title { get; }
    public string Glyph { get; }
    public Color Color { get; }

    [ObservableProperty]
    public partial string Count { get; set; }
}

public partial class MainViewModel : ObservableObject
{
    public static readonly Color Blue = Rgb(0x2C72DC);
    public static readonly Color Yellow = Rgb(0xE09B13);
    public static readonly Color Red = Rgb(0xE0433E);
    public static readonly Color Teal = Rgb(0x1DB3A4);
    public static readonly Color Brown = Rgb(0xA97545);
    public static readonly Color Green = Rgb(0x3FA557);
    public static readonly Color Gray = Rgb(0x8A909A);
    public static readonly Color Accent = Rgb(0x0078D4);

    private readonly Dictionary<string, GroupHeader> _headers = [];
    private TodoItem? _expanded;

    public MainViewModel(TodoStore store)
    {
        Store = store;
        Title = Glyph = Subtitle = SearchText = QuickEntryText = "";
        Rows = [];
        Store.Changed += (_, _) => Refresh();
        Navigate(ViewKind.Today);
    }

    public TodoStore Store { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTrashView))]
    public partial ViewKind View { get; set; }

    [ObservableProperty]
    public partial Project? Project { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string Glyph { get; set; }

    [ObservableProperty]
    public partial Color Color { get; set; }

    [ObservableProperty]
    public partial string Subtitle { get; set; }

    /// <summary>Flat list of <see cref="GroupHeader"/> and <see cref="TodoItem"/> rows, updated in place.</summary>
    [ObservableProperty]
    public partial ObservableCollection<object> Rows { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial int InboxCount { get; set; }

    [ObservableProperty]
    public partial int TodayCount { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; }

    [ObservableProperty]
    public partial bool IsQuickEntryOpen { get; set; }

    [ObservableProperty]
    public partial string QuickEntryText { get; set; }

    public bool IsTrashView => View == ViewKind.Trash;

    private bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);

    partial void OnSearchTextChanged(string value)
    {
        if (Rows is not null)
            Refresh();
    }

    public void Navigate(ViewKind view, Project? project = null)
    {
        CollapseAll();
        Store.PromoteDueItems();
        View = view;
        Project = project;
        SearchText = "";
        Refresh(reset: true);
    }

    public void ToggleExpanded(TodoItem item)
    {
        var expand = !item.IsExpanded;
        CollapseAll();
        item.IsExpanded = expand;
        _expanded = expand ? item : null;
    }

    public void CollapseAll()
    {
        if (_expanded is not null)
            _expanded.IsExpanded = false;
        _expanded = null;
    }

    [RelayCommand]
    private void OpenQuickEntry()
    {
        CollapseAll();
        IsQuickEntryOpen = true;
    }

    public void CloseQuickEntry()
    {
        QuickEntryText = "";
        IsQuickEntryOpen = false;
    }

    /// <summary>
    /// Adds a task from the quick-entry line. "#word" becomes a tag and anything
    /// after a standalone "//" becomes the note.
    /// </summary>
    public void CommitQuickEntry()
    {
        var text = QuickEntryText.Trim();
        if (text.Length == 0)
            return;

        var notes = "";
        var split = NoteMarker(text);
        if (split >= 0)
        {
            notes = text[(split + 2)..].Trim();
            text = text[..split];
        }

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        static bool IsTag(string w) => w.Length > 1 && w[0] == '#';
        var title = string.Join(' ', words.Where(w => !IsTag(w)));
        var item = new TodoItem
        {
            Title = title.Length > 0 ? title : text.Trim(),
            Notes = notes,
            Tags = string.Join(' ', words.Where(IsTag)),
        };

        switch (IsSearching ? ViewKind.Inbox : View)
        {
            case ViewKind.Today:
                item.When = WhenKind.Today;
                item.DayPart = TodoItem.CurrentDayPart();
                break;
            case ViewKind.Upcoming:
                item.When = WhenKind.Upcoming;
                item.ScheduledDate = new DateTimeOffset(DateTime.Today.AddDays(1));
                break;
            case ViewKind.Anytime:
                item.When = WhenKind.Anytime;
                break;
            case ViewKind.Someday:
                item.When = WhenKind.Someday;
                break;
            case ViewKind.Project:
                item.When = WhenKind.Anytime;
                item.ProjectId = Project?.Id;
                break;
        }

        Store.Items.Add(item);
        QuickEntryText = "";
    }

    /// <summary>Index of a "//" that stands alone, so URLs such as "https://x.com" stay in the title.</summary>
    private static int NoteMarker(string text)
    {
        for (var i = text.IndexOf("//", StringComparison.Ordinal); i >= 0; i = text.IndexOf("//", i + 1, StringComparison.Ordinal))
            if ((i == 0 || char.IsWhiteSpace(text[i - 1])) && (i + 2 == text.Length || char.IsWhiteSpace(text[i + 2])))
                return i;
        return -1;
    }

    [RelayCommand]
    private void EmptyTrash() => Store.EmptyTrash();

    /// <summary>
    /// Recomputes the visible rows and applies only the difference, so unchanged
    /// rows (and the open card, focus and scroll position) are left alone.
    /// <paramref name="reset"/> swaps in a fresh list, used when changing views.
    /// </summary>
    public void Refresh(bool reset = false)
    {
        int inbox = 0, today = 0;
        foreach (var i in Store.Items)
            if (!i.IsTrashed && !i.IsDone)
            {
                if (i.When == WhenKind.Inbox) inbox++;
                else if (i.When == WhenKind.Today) today++;
            }
        InboxCount = inbox;
        TodayCount = today;
        Describe();

        if (reset)
            _headers.Clear();
        var rows = BuildRows();
        if (reset)
            Rows = new ObservableCollection<object>(rows);
        else
            Sync(Rows, rows);
        IsEmpty = rows.Count == 0;
    }

    private void Describe()
    {
        (Title, Glyph, Color, Subtitle) = IsSearching
            ? ("Resultados", "", Accent, $"“{SearchText.Trim()}”")
            : View switch
            {
                ViewKind.Inbox => ("Entrada", "", Blue, ""),
                ViewKind.Today => ("Hoje", "", Yellow, Capitalize(PtDates.Long(DateTime.Today))),
                ViewKind.Upcoming => ("Próximos", "", Red, ""),
                ViewKind.Anytime => ("A qualquer altura", "", Teal, ""),
                ViewKind.Someday => ("Algum dia", "", Brown, ""),
                ViewKind.Logbook => ("Registo", "", Green, ""),
                ViewKind.Trash => ("Lixo", "", Gray, ""),
                _ => (Project?.Name ?? "", "", Accent, Project?.ProgressText is { Length: > 0 } p ? $"{p} concluído" : ""),
            };
    }

    private List<object> BuildRows()
    {
        var rows = new List<object>();
        var items = Store.Items;
        var today = DateTime.Today;

        void Group(string key, string title, string glyph, Color color, IEnumerable<TodoItem> group)
        {
            var start = rows.Count + 1;
            var open = 0;
            foreach (var item in group)
            {
                if (rows.Count < start)
                    rows.Add(Header(key, title, glyph, color));
                rows.Add(item);
                if (!item.IsDone) open++;
            }
            if (rows.Count >= start)
                ((GroupHeader)rows[start - 1]).Count = open > 0 ? open.ToString() : "";
        }

        if (IsSearching)
        {
            var q = SearchText.Trim();
            foreach (var i in items)
                if (!i.IsTrashed && (
                    i.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                    i.Notes.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                    i.Tags.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
                    rows.Add(i);
            return rows;
        }

        switch (View)
        {
            case ViewKind.Inbox:
                rows.AddRange(items.Where(i => i.IsLive && i.When == WhenKind.Inbox));
                break;

            case ViewKind.Today:
                var todays = items.Where(i => i.IsLive && i.When == WhenKind.Today).ToList();
                Group("m", "Esta manhã", "", Rgb(0xD68B00), todays.Where(i => i.DayPart == DayPart.Morning));
                Group("a", "Esta tarde", "", Accent, todays.Where(i => i.DayPart == DayPart.Afternoon));
                Group("e", "Esta noite", "", Rgb(0x8A6A2A), todays.Where(i => i.DayPart == DayPart.Evening));
                break;

            case ViewKind.Upcoming:
                foreach (var day in items
                    .Where(i => i.IsLive && i.When == WhenKind.Upcoming)
                    .GroupBy(i => i.ScheduledDate?.LocalDateTime.Date ?? today.AddDays(1))
                    .OrderBy(g => g.Key))
                    Group(day.Key.ToString("yyyyMMdd"), PtDates.Relative(day.Key, longForm: true), "", Red, day);
                break;

            case ViewKind.Anytime:
                var anytime = items.Where(i => i.IsLive && i.When is WhenKind.Today or WhenKind.Anytime).ToList();
                rows.AddRange(anytime.Where(i => i.ProjectId is null));
                foreach (var project in Store.Projects)
                    Group(project.Id.ToString(), project.Name, "", Accent, anytime.Where(i => i.ProjectId == project.Id));
                break;

            case ViewKind.Someday:
                rows.AddRange(items.Where(i => i.IsLive && i.When == WhenKind.Someday));
                break;

            case ViewKind.Logbook:
                foreach (var day in items
                    .Where(i => i.IsDone && !i.IsTrashed)
                    .OrderByDescending(i => i.CompletedAt)
                    .GroupBy(i => i.CompletedAt?.LocalDateTime.Date ?? today))
                    Group(day.Key.ToString("yyyyMMdd"), PtDates.Relative(day.Key, longForm: true), "", Green, day);
                break;

            case ViewKind.Trash:
                rows.AddRange(items.Where(i => i.IsTrashed));
                break;

            case ViewKind.Project when Project is not null:
                rows.AddRange(items.Where(i => i.IsLive && i.ProjectId == Project.Id));
                break;
        }

        return rows;
    }

    private GroupHeader Header(string key, string title, string glyph, Color color)
    {
        if (!_headers.TryGetValue(key, out var header) || header.Title != title.ToUpperInvariant())
            _headers[key] = header = new GroupHeader(title, glyph, color);
        return header;
    }

    /// <summary>Makes <paramref name="target"/> equal to <paramref name="source"/> with minimal removes, moves and inserts.</summary>
    private static void Sync(ObservableCollection<object> target, List<object> source)
    {
        var keep = new HashSet<object>(source, ReferenceEqualityComparer.Instance);
        for (var i = target.Count - 1; i >= 0; i--)
            if (!keep.Contains(target[i]))
                target.RemoveAt(i);

        for (var i = 0; i < source.Count; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], source[i]))
                continue;
            var at = -1;
            for (var j = i + 1; j < target.Count; j++)
                if (ReferenceEquals(target[j], source[i]))
                {
                    at = j;
                    break;
                }
            if (at >= 0)
                target.Move(at, i);
            else
                target.Insert(i, source[i]);
        }
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static Color Rgb(uint rgb) =>
        Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
