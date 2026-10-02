using Teta.Models;
using Teta.Tasks;

namespace Teta.Tests;

public class TaskSearchTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 30, 0, TimeSpan.FromHours(1));

    private static IReadOnlyList<TodoItem> Found(IEnumerable<TodoItem> items, string query) =>
        TaskSearch.Find(items, query, Today).SelectMany(s => s.Items).ToList();

    [Theory]
    [InlineData("loiça")]
    [InlineData("LOICA")]
    [InlineData("lavar")]
    [InlineData("var lo")]
    public void Accents_and_case_do_not_matter(string query)
    {
        var item = new TodoItem { Title = "Lavar a loiça", When = WhenKind.Today };

        Assert.Equal([item], Found([item], query));
    }

    [Fact]
    public void Every_word_has_to_be_somewhere_in_the_task()
    {
        var item = new TodoItem { Title = "Comprar pão", Notes = "Na padaria do bairro", Tags = "#casa", ProjectName = "Mercearia" };
        var list = new Checklist { Title = "Receita" };
        list.Items.Add(new ChecklistItem { Text = "Fermento" });
        item.Checklists.Add(list);

        Assert.Equal([item], Found([item], "pão padaria"));
        Assert.Equal([item], Found([item], "fermento comprar"));
        Assert.Equal([item], Found([item], "receita"));
        Assert.Equal([item], Found([item], "mercearia"));
        Assert.Equal([item], Found([item], "casa"));
        Assert.Empty(Found([item], "pão leite"));
    }

    [Fact]
    public void A_hash_word_has_to_be_one_of_the_tags()
    {
        var home = new TodoItem { Title = "Regar", Tags = "#casa #jardim" };
        var wedding = new TodoItem { Title = "Fato", Tags = "#casamento" };
        var mention = new TodoItem { Title = "Limpar a casa" };

        Assert.Equal([home], Found([home, wedding, mention], "#casa"));
        Assert.Equal([home], Found([home, wedding, mention], "#CASA #Jardim"));
        Assert.Equal([home], Found([home, wedding, mention], "#casa regar"));
        Assert.Empty(Found([home, wedding, mention], "#casa fato"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#")]
    [InlineData(" ## ")]
    public void An_empty_search_finds_nothing(string query)
    {
        Assert.True(TaskSearch.IsEmpty(query));
        Assert.Empty(TaskSearch.Find([new TodoItem { Title = "x" }], query, Today));
    }

    [Fact]
    public void The_logbook_is_searched_but_not_the_trash()
    {
        var done = new TodoItem { Title = "pão velho", When = WhenKind.Anytime };
        done.SetDone(true, Now.AddDays(-3));
        var trashed = new TodoItem { Title = "pão apagado" };
        trashed.MoveToTrash(Now);

        var section = Assert.Single(TaskSearch.Find([done, trashed], "pão", Today));

        Assert.Equal("Registo", section.Title);
        Assert.Equal([done], section.Items);
    }

    [Fact]
    public void Results_are_grouped_by_where_they_are_in_menu_order()
    {
        var someday = new TodoItem { Title = "x algum", When = WhenKind.Someday };
        var later = new TodoItem { Title = "x depois", When = WhenKind.Upcoming, ScheduledDate = Today.AddDays(9) };
        var inbox = new TodoItem { Title = "x entrada" };
        var soon = new TodoItem { Title = "x amanhã", When = WhenKind.Upcoming, ScheduledDate = Today.AddDays(1) };
        var due = new TodoItem { Title = "x hoje", When = WhenKind.Upcoming, ScheduledDate = Today };
        var anytime = new TodoItem { Title = "x qualquer", When = WhenKind.Anytime };
        var doneToday = new TodoItem { Title = "x feito", When = WhenKind.Anytime };
        doneToday.SetDone(true, Now);

        var sections = TaskSearch.Find([someday, later, inbox, soon, due, anytime, doneToday], "x", Today);

        Assert.Equal(["Entrada", "Hoje", "Próximos", "A qualquer altura", "Algum dia", "Registo"], sections.Select(s => s.Title));
        Assert.Equal([soon, later], sections[2].Items);
        Assert.Equal([due], sections[1].Items);
        Assert.Equal([anytime], sections[3].Items);
        Assert.Equal([someday], sections[4].Items);
        Assert.Equal([doneToday], sections[5].Items);
        Assert.Equal(sections.Count, sections.Select(s => s.Key).Distinct().Count());
    }
}

public class TagTests
{
    [Fact]
    public void Split_gives_each_tag_once_without_the_hash()
    {
        Assert.Equal(["casa", "trabalho"], TagText.Split("#casa trabalho, #Casa"));
        Assert.Empty(TagText.Split(""));
    }

    [Fact]
    public void Spellings_that_differ_only_in_accents_are_one_tag()
    {
        Assert.Equal("#férias", TagText.Normalize("férias #ferias #FÉRIAS"));
        Assert.True(TagText.Has("#férias #casa", "ferias"));
        Assert.True(TagText.Has("#férias #casa", "#Casa"));
        Assert.False(TagText.Has("#casamento", "casa"));
        Assert.False(TagText.Has("#casa", "#"));
    }

    [Fact]
    public void A_view_offers_its_tags_most_used_first()
    {
        TodoItem[] items =
        [
            new() { Tags = "#trabalho #urgente" },
            new() { Tags = "#casa" },
            new() { Tags = "#Urgente" },
            new() { Tags = "#compras #casa" },
            new() { Tags = "#urgente" },
            new(),
        ];

        Assert.Equal(["urgente", "casa", "compras", "trabalho"], TaskViews.TagsIn(items));
    }
}

public class TextFoldTests
{
    [Theory]
    [InlineData("Loiça", "loica")]
    [InlineData("ÁGUA à mão", "agua a mao")]
    [InlineData("Ação", "acao")]
    [InlineData("plain ASCII 123", "plain ascii 123")]
    [InlineData("", "")]
    public void Folding_drops_case_and_accents(string text, string expected)
    {
        Assert.Equal(expected, TextFold.Fold(text));
    }
}
