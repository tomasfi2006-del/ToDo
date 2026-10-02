using Teta.Models;
using Teta.Persistence;
using Teta.Tasks;

namespace Teta.Tests;

public sealed class AreaAndHeadingTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 10, 7);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "teta-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private static TodoItem InList(string title, Project project, Heading? heading = null) =>
        new() { Title = title, When = WhenKind.Anytime, ProjectId = project.Id, HeadingId = heading?.Id };

    [Fact]
    public void Deleting_an_area_keeps_its_lists_without_one()
    {
        var area = new Area { Name = "Casa" };
        var kitchen = new Project { Name = "Cozinha", AreaId = area.Id };
        var work = new Project { Name = "Trabalho" };
        var areas = new List<Area> { area };

        AreaOps.Delete(area, areas, [kitchen, work]);

        Assert.Empty(areas);
        Assert.Null(kitchen.AreaId);
        Assert.Equal([kitchen, work], new[] { kitchen, work });
    }

    [Fact]
    public void Lists_are_found_by_area_and_the_ones_without_one()
    {
        var area = new Area { Name = "Casa" };
        var a = new Project { Name = "A", AreaId = area.Id };
        var b = new Project { Name = "B" };

        Assert.Equal([a], AreaOps.ListsOf([a, b], area));
        Assert.Equal([b], AreaOps.ListsOf([a, b], null));
        Assert.Null(AreaOps.Valid(Guid.NewGuid(), [area]));
        Assert.Equal(area.Id, AreaOps.Valid(area.Id, [area]));
    }

    [Fact]
    public void Tasks_only_go_under_a_heading_of_their_own_list()
    {
        var casa = new Project { Name = "Casa" };
        var work = new Project { Name = "Trabalho" };
        var heading = new Heading { ProjectId = casa.Id, Title = "Cozinha" };
        var mine = InList("mine", casa);
        var other = InList("other", work);

        var moved = HeadingOps.Assign([mine, other], heading);

        Assert.Equal([mine], moved);
        Assert.Equal(heading.Id, mine.HeadingId);
        Assert.Null(other.HeadingId);
        Assert.Empty(HeadingOps.Assign([mine], heading));                    // already there
        Assert.Equal([mine], HeadingOps.Assign([mine], null));
        Assert.Null(mine.HeadingId);
    }

    [Fact]
    public void Deleting_a_heading_keeps_its_tasks_in_the_list()
    {
        var casa = new Project { Name = "Casa" };
        var heading = new Heading { ProjectId = casa.Id, Title = "Cozinha" };
        var task = InList("t", casa, heading);
        var headings = new List<Heading> { heading };

        HeadingOps.Delete(heading, headings, [task]);

        Assert.Empty(headings);
        Assert.Null(task.HeadingId);
        Assert.Equal(casa.Id, task.ProjectId);
    }

    [Fact]
    public void A_task_that_leaves_the_list_of_its_heading_is_under_none()
    {
        var casa = new Project { Name = "Casa" };
        var heading = new Heading { ProjectId = casa.Id, Title = "Cozinha" };
        var task = InList("t", casa, heading);

        HeadingOps.Tidy(task, [heading]);
        Assert.Equal(heading.Id, task.HeadingId);

        task.ProjectId = Guid.NewGuid();
        HeadingOps.Tidy(task, [heading]);
        Assert.Null(task.HeadingId);
    }

    [Fact]
    public void Deleting_a_list_takes_its_headings_with_it()
    {
        var casa = new Project { Name = "Casa" };
        var work = new Project { Name = "Trabalho" };
        var mine = new Heading { ProjectId = casa.Id, Title = "Cozinha" };
        var other = new Heading { ProjectId = work.Id, Title = "Reuniões" };
        var task = InList("t", casa, mine);
        var headings = new List<Heading> { mine, other };

        ProjectOps.Delete(casa, new List<Project> { casa, work }, [task], DateTimeOffset.UnixEpoch, headings);

        Assert.Equal([other], headings);
        Assert.Null(task.HeadingId);
    }

    [Fact]
    public void A_list_shows_its_headings_in_order_with_their_tasks_even_when_empty()
    {
        var casa = new Project { Name = "Casa" };
        var kitchen = new Heading { ProjectId = casa.Id, Title = "Cozinha" };
        var garden = new Heading { ProjectId = casa.Id, Title = "Jardim" };
        var loose = InList("solta", casa);
        var inKitchen = InList("tacho", casa, kitchen);
        var scheduledInKitchen = InList("agendada", casa, kitchen);
        TaskSchedule.Apply(scheduledInKitchen, WhenChoice.Date, Today.AddDays(3), Today);
        var scheduledLoose = InList("depois", casa);
        TaskSchedule.Apply(scheduledLoose, WhenChoice.Date, Today.AddDays(5), Today);

        var sections = TaskViews.Sections([loose, inKitchen, scheduledInKitchen, scheduledLoose], ViewKind.Project, Today, casa.Id, headings: [kitchen, garden]);

        Assert.Equal(["now", $"h:{kitchen.Id}", $"h:{garden.Id}", "scheduled"], sections.Select(s => s.Key));
        Assert.Equal([loose], sections[0].Items);
        Assert.Equal(["Cozinha", "Jardim"], sections.Skip(1).Take(2).Select(s => s.Title));
        Assert.Equal([inKitchen, scheduledInKitchen], sections[1].Items);        // whatever their day
        Assert.Empty(sections[2].Items);
        Assert.Equal([scheduledLoose], sections[3].Items);
        Assert.Equal(kitchen.Id, TaskViews.HeadingOf(sections[1]));
        Assert.Null(TaskViews.HeadingOf(sections[0]));
    }

    [Fact]
    public void A_task_under_a_heading_that_is_gone_shows_with_the_rest()
    {
        var casa = new Project { Name = "Casa" };
        var task = InList("t", casa, new Heading { ProjectId = casa.Id, Title = "Apagado" });

        var sections = TaskViews.Sections([task], ViewKind.Project, Today, casa.Id, headings: []);

        Assert.Equal([task], Assert.Single(sections).Items);
    }

    [Fact]
    public void Areas_and_headings_survive_a_save_and_load_and_odd_ones_are_repaired()
    {
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, "teta.json");
        var area = new Area { Name = "Casa" };
        var casa = new Project { Name = "Casa", AreaId = area.Id };
        var heading = new Heading { ProjectId = casa.Id, Title = "Cozinha" };
        var task = InList("t", casa, heading);
        var repo = new TodoRepository(file);
        repo.Save(repo.Snapshot([task], [casa], null, [area], [heading]));

        var loaded = new TodoRepository(file).Load();

        Assert.Equal(area.Id, Assert.Single(loaded.Projects).AreaId);
        Assert.Equal("Casa", Assert.Single(loaded.Areas).Name);
        Assert.Equal(("Cozinha", casa.Id), (Assert.Single(loaded.Headings).Title, loaded.Headings[0].ProjectId));
        Assert.Equal(heading.Id, Assert.Single(loaded.Items).HeadingId);

        // A list in an area that isn't there, a heading of a list that isn't there, a task under a heading of another list.
        var ghost = Guid.NewGuid();
        File.WriteAllText(file, $$"""
            {"SchemaVersion":1,
             "Areas":[{"Id":"{{area.Id}}","Name":"Casa"},{"Id":"{{Guid.NewGuid()}}","Name":"  "}],
             "Projects":[{"Id":"{{casa.Id}}","Name":"Casa","AreaId":"{{ghost}}"}],
             "Headings":[{"Id":"{{heading.Id}}","ProjectId":"{{ghost}}","Title":"Órfão"},{"Id":"{{Guid.NewGuid()}}","ProjectId":"{{casa.Id}}","Title":"Bom"}],
             "Items":[{"Id":"{{task.Id}}","Title":"t","ProjectId":"{{casa.Id}}","HeadingId":"{{heading.Id}}"}]}
            """);
        var repaired = new TodoRepository(file).Load();

        Assert.Null(Assert.Single(repaired.Projects).AreaId);
        Assert.Equal(["Casa"], repaired.Areas.Select(a => a.Name));
        Assert.Equal(["Bom"], repaired.Headings.Select(h => h.Title));
        Assert.Null(Assert.Single(repaired.Items).HeadingId);
    }

    [Fact]
    public void Names_for_areas_and_headings_follow_the_names_of_lists()
    {
        Assert.Equal(ListNameProblem.Missing, ListNames.Check("  ", ["Casa"]));
        Assert.Equal(ListNameProblem.Taken, ListNames.Check("casá", ["Casa"]));
        Assert.Equal(ListNameProblem.None, ListNames.Check("Trabalho", ["Casa"]));
        Assert.Equal(ListNameProblem.TooLong, ListNames.Check(new string('x', 61), []));
    }
}
