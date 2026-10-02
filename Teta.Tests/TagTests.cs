using Teta.Models;
using Teta.Persistence;
using Teta.Tasks;

namespace Teta.Tests;

public class TagEditingTests
{
    [Fact]
    public void Tags_are_added_removed_and_renamed_in_place()
    {
        Assert.Equal("#casa #praia", TagText.Add("#casa", "praia"));
        Assert.Equal("#casa", TagText.Add("#casa", "#CASA"));
        Assert.Equal("#praia", TagText.Remove("#casa #praia", "Casá"));
        Assert.Equal("#lar #praia", TagText.Replace("#casa #praia", "casa", "lar"));
        // Renaming onto a tag the task already has leaves one.
        Assert.Equal("#praia", TagText.Replace("#casa #praia", "casa", "praia"));
    }

    [Theory]
    [InlineData("casa", "casa")]
    [InlineData(" #Casa ", "Casa")]
    [InlineData("casa praia", "")]
    [InlineData("#", "")]
    public void A_tag_name_is_one_word(string typed, string expected)
    {
        Assert.Equal(expected, TagText.Clean(typed));
    }

    [Theory]
    [InlineData("casa", TagNameProblem.None)]
    [InlineData("#casa", TagNameProblem.None)]
    [InlineData("  ", TagNameProblem.Missing)]
    [InlineData("duas palavras", TagNameProblem.Invalid)]
    [InlineData("a,b", TagNameProblem.Invalid)]
    public void Tag_names_are_checked(string name, TagNameProblem expected)
    {
        Assert.Equal(expected, TagOps.Check(name));
        Assert.Equal(TagNameProblem.TooLong, TagOps.Check(new string('x', TagText.MaxLength + 1)));
    }

    [Fact]
    public void Each_problem_has_a_message()
    {
        foreach (var problem in Enum.GetValues<TagNameProblem>().Where(p => p != TagNameProblem.None))
            Assert.NotEmpty(TagOps.Describe(problem));
    }
}

public class TagColorTests
{
    [Fact]
    public void A_tag_without_a_colour_always_gets_the_same_one()
    {
        var colour = TagColors.Default("casa");

        Assert.InRange(colour, 0, TagColors.Count - 1);
        Assert.Equal(colour, TagColors.Default("Casá"));
        Assert.Equal(colour, TagOps.ColorOf([], "#casa"));
        // Not every tag the same colour.
        Assert.True(new[] { "casa", "trabalho", "praia", "compras", "urgente", "ler" }.Select(TagColors.Default).Distinct().Count() > 1);
    }

    [Fact]
    public void A_picked_colour_wins()
    {
        var tags = new List<TagInfo>();

        TagOps.SetColor(tags, "#casa", 5);
        TagOps.SetColor(tags, "CASA", 3);

        Assert.Equal(3, TagOps.ColorOf(tags, "casa"));
        Assert.Equal("casa", Assert.Single(tags).Name);
        TagOps.SetColor(tags, "x", 99);
        Assert.Equal(0, TagOps.ColorOf(tags, "x"));
    }
}

public class TagOpsTests
{
    private static TodoItem Task(string tags) => new() { Title = tags, Tags = tags };

    [Fact]
    public void Renaming_a_tag_changes_every_task()
    {
        var a = Task("#casa #urgente");
        var b = Task("#Casa");
        var c = Task("#praia");
        var tags = new List<TagInfo> { new("casa", 4) };

        var changed = TagOps.Rename([a, b, c], tags, "casa", "#lar");

        Assert.Equal(2, changed);
        Assert.Equal("#lar #urgente", a.Tags);
        Assert.Equal("#lar", b.Tags);
        Assert.Equal("#praia", c.Tags);
        Assert.Equal(4, TagOps.ColorOf(tags, "lar"));
    }

    [Fact]
    public void Renaming_onto_an_existing_tag_merges_them()
    {
        var both = Task("#casa #lar");
        var one = Task("#casa");
        var tags = new List<TagInfo> { new("casa", 4), new("lar", 2) };

        TagOps.Rename([both, one], tags, "casa", "lar");

        Assert.Equal("#lar", both.Tags);
        Assert.Equal("#lar", one.Tags);
        Assert.Equal(2, TagOps.ColorOf(tags, "lar"));
        Assert.Single(tags);
    }

    [Fact]
    public void Deleting_a_tag_takes_it_off_every_task()
    {
        var a = Task("#casa #praia");
        var tags = new List<TagInfo> { new("casa", 1) };

        Assert.Equal(1, TagOps.Delete([a, Task("#praia")], tags, "Casa"));
        Assert.Equal("#praia", a.Tags);
        Assert.Empty(tags);
    }

    [Fact]
    public void Usage_counts_the_tasks_with_each_tag()
    {
        var usage = TagOps.Usage([Task("#casa #praia"), Task("#Casa"), Task("")]);

        Assert.Equal([("casa", 2), ("praia", 1)], usage);
    }

    [Fact]
    public void Suggestions_start_with_what_was_typed_and_skip_the_tags_already_on()
    {
        string[] known = ["casa", "compras", "acasalar", "praia"];

        Assert.Equal(["casa", "acasalar"], TagOps.Suggest(known, "#cas", ""));
        Assert.Equal(["acasalar"], TagOps.Suggest(known, "cas", "#casa"));
        Assert.Equal(["casa", "compras"], TagOps.Suggest(known, "", "", max: 2));
    }

    [Fact]
    public void Tag_colours_survive_saving_and_odd_entries_are_dropped()
    {
        var folder = Path.Combine(Path.GetTempPath(), "teta-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(folder, "teta.json");
            var repository = new TodoRepository(path);
            repository.Save(repository.Snapshot([Task("#casa")], [], [new TagInfo("casa", 6)]));
            var json = File.ReadAllText(path);
            Assert.Contains("\"Tags\":[{\"Name\":\"casa\",\"Color\":6}]", json);

            File.WriteAllText(path, """{"SchemaVersion":1,"Tags":[{"Name":"casa","Color":6},{"Name":"Casa","Color":1},{"Name":"duas palavras"},{"Color":2},null,{"Name":"x","Color":40}]}""");
            var loaded = new TodoRepository(path).Load().Tags;

            Assert.Equal([("casa", 6), ("x", 0)], loaded.Select(t => (t.Name, t.Color)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_draft_keeps_the_tag_still_being_typed()
    {
        var draft = new TaskDraft { Title = "x", Tags = "#casa", PendingTag = "praia" };
        Assert.Equal(["casa"], draft.TagList.Select(t => t.Name));
        Assert.True(new TaskDraft { PendingTag = "a" }.IsDirty);

        var item = draft.TryCreate(new DateOnly(2026, 10, 1), DateTimeOffset.Now, out _);

        Assert.Equal("#casa #praia", item!.Tags);
        Assert.Equal(["#casa", "#praia"], item.TagList.Select(t => t.Text));

        draft.PendingTag = "#lar";
        draft.AddPendingTag();
        Assert.Equal("#casa #lar", draft.Tags);
        Assert.Equal("", draft.PendingTag);
    }
}
