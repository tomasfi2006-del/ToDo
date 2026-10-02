using Teta.Tasks;

namespace Teta.Tests;

public class DropContentTests
{
    [Fact]
    public void Each_file_makes_a_task_titled_by_its_name_with_the_path_in_the_notes()
    {
        var tasks = DropContent.ToTasks(null, null, [@"C:\Users\Eu\Documentos\Orçamento.xlsx", @"D:\Fotos\"]);

        Assert.Equal(
            [new DroppedTask("Orçamento.xlsx", @"C:\Users\Eu\Documentos\Orçamento.xlsx"), new DroppedTask("Fotos", @"D:\Fotos\")],
            tasks);
    }

    [Fact]
    public void Files_win_over_the_text_dragged_with_them()
    {
        var tasks = DropContent.ToTasks("Orçamento.xlsx", null, [@"C:\x\Orçamento.xlsx"]);

        Assert.Equal("Orçamento.xlsx", Assert.Single(tasks).Title);
    }

    [Fact]
    public void A_text_makes_one_task_titled_by_its_first_line()
    {
        var task = Assert.Single(DropContent.ToTasks("  Ligar ao banco \r\n\r\nPedir o extrato\nde setembro  ", null, []));

        Assert.Equal(("Ligar ao banco", "Pedir o extrato\nde setembro"), (task.Title, task.Notes));
    }

    [Fact]
    public void A_text_that_is_only_a_link_is_a_link()
    {
        var task = Assert.Single(DropContent.ToTasks("https://exemplo.pt/artigo/novo?x=1", null, []));

        Assert.Equal(("exemplo.pt/artigo/novo", "https://exemplo.pt/artigo/novo?x=1"), (task.Title, task.Notes));
    }

    [Fact]
    public void A_link_with_a_headline_takes_it_as_the_title_and_keeps_the_link_in_the_notes()
    {
        var task = Assert.Single(DropContent.ToTasks("Como arrumar a casa", new Uri("https://exemplo.pt/casa"), []));

        Assert.Equal(("Como arrumar a casa", "https://exemplo.pt/casa"), (task.Title, task.Notes));
    }

    [Fact]
    public void A_link_without_a_path_is_called_by_its_site()
    {
        var task = Assert.Single(DropContent.ToTasks(null, new Uri("https://exemplo.pt/"), []));

        Assert.Equal("exemplo.pt", task.Title);
    }

    [Fact]
    public void Words_are_not_links()
    {
        Assert.Null(DropContent.AsLink("ver https://exemplo.pt"));
        Assert.Null(DropContent.AsLink("ftp://exemplo.pt/x"));
        Assert.Null(DropContent.AsLink("exemplo.pt"));
        Assert.NotNull(DropContent.AsLink("http://exemplo.pt"));
    }

    [Fact]
    public void A_long_title_is_cut_and_nothing_at_all_makes_nothing()
    {
        var task = Assert.Single(DropContent.ToTasks(new string('a', 900), null, []));

        Assert.Equal(TaskDraft.MaxTitleLength, task.Title.Length);
        Assert.EndsWith("…", task.Title);
        Assert.Empty(DropContent.ToTasks("  \r\n ", null, []));
        Assert.Empty(DropContent.ToTasks(null, null, [" "]));
    }
}
