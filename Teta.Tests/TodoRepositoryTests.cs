using System.Text;
using Teta.Models;
using Teta.Persistence;

namespace Teta.Tests;

public sealed class TodoRepositoryTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "teta-tests", Guid.NewGuid().ToString("N"));

    public TodoRepositoryTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string DataFile => Path.Combine(_folder, "teta.json");

    private TodoRepository Repository() => new(DataFile);

    [Fact]
    public void A_first_run_has_no_file()
    {
        var result = Repository().Load();

        Assert.Equal(LoadStatus.Missing, result.Status);
        Assert.Empty(result.Items);
    }

    [Fact]
    public void Everything_survives_a_save_and_load()
    {
        var casa = new Project { Name = "Casa", CreatedAt = new DateTimeOffset(2026, 9, 30, 18, 0, 0, TimeSpan.FromHours(1)) };
        var item = new TodoItem
        {
            CreatedAt = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.FromHours(1)),
            Title = "Comprar pão",
            Notes = "Na padaria\ndo bairro",
            When = WhenKind.Upcoming,
            ScheduledDate = new DateOnly(2026, 10, 9),
            Deadline = new DateOnly(2026, 10, 12),
            Tags = "#casa #férias",
            ProjectId = casa.Id,
        };
        var shopping = new Checklist { Title = "Compras" };
        shopping.Items.Add(new ChecklistItem { Text = "Pão", IsDone = true });
        shopping.Items.Add(new ChecklistItem { Text = "Leite" });
        item.Checklists.Add(shopping);
        item.Checklists.Add(new Checklist { Title = "Vazia" });
        var evening = new TodoItem { Title = "Ler", When = WhenKind.Today, IsEvening = true, IsDone = true, CompletedAt = DateTimeOffset.Now };

        var repository = Repository();
        Assert.Equal(SaveResult.Saved, repository.Save(repository.Snapshot([item, evening], [casa])));
        var result = Repository().Load();

        Assert.Equal(LoadStatus.Loaded, result.Status);
        var list = Assert.Single(result.Projects);
        Assert.Equal((casa.Id, casa.Name, casa.CreatedAt), (list.Id, list.Name, list.CreatedAt));
        Assert.Equal(2, result.Items.Count);
        var loaded = result.Items[0];
        Assert.Equal(item.Id, loaded.Id);
        Assert.Equal(item.CreatedAt, loaded.CreatedAt);
        Assert.Equal(item.Title, loaded.Title);
        Assert.Equal(item.Notes, loaded.Notes);
        Assert.Equal(item.When, loaded.When);
        Assert.Equal(item.ScheduledDate, loaded.ScheduledDate);
        Assert.Equal(item.Deadline, loaded.Deadline);
        Assert.Equal(item.Tags, loaded.Tags);
        Assert.Equal(item.ProjectId, loaded.ProjectId);
        Assert.Equal(["Compras", "Vazia"], loaded.Checklists.Select(c => c.Title));
        Assert.Equal([("Pão", true), ("Leite", false)], loaded.Checklists[0].Items.Select(c => (c.Text, c.IsDone)));
        Assert.Empty(loaded.Checklists[1].Items);
        Assert.True(result.Items[1].IsEvening);
        Assert.True(result.Items[1].IsDone);
        Assert.Equal(evening.CompletedAt, result.Items[1].CompletedAt);
    }

    [Fact]
    public void Dates_are_written_as_plain_days()
    {
        var repository = Repository();
        repository.Save(repository.Snapshot([new TodoItem { Title = "x", When = WhenKind.Upcoming, ScheduledDate = new DateOnly(2026, 10, 9) }], []));

        var json = File.ReadAllText(DataFile);

        Assert.Contains("\"ScheduledDate\":\"2026-10-09\"", json);
        Assert.Contains("\"SchemaVersion\":1", json);
        Assert.False(File.Exists(DataFile + ".tmp"));
    }

    [Fact]
    public void Files_from_the_first_version_still_load()
    {
        // Written by the placeholder app: timestamps for dates, DayPart, no SchemaVersion.
        var projectId = Guid.NewGuid();
        File.WriteAllText(DataFile, $$"""
            {"Projects":[{"Id":"{{projectId}}","Name":"Casa"}],
             "Items":[
              {"Id":"6b0f1d0e-2b8a-4f5e-9a51-3f3c9d2e8a10","Title":"Jantar","Notes":"","IsDone":false,"CompletedAt":null,
               "When":"Today","DayPart":"Evening","ScheduledDate":null,"Deadline":"2026-10-03T00:00:00+01:00",
               "ProjectId":"{{projectId}}","IsTrashed":false,"Tags":"#casa","Checklist":[{"Text":"Massa","IsDone":true}]},
              {"Id":"0d4b6c1a-6f0e-4f3b-8a2b-9c8d7e6f5a40","Title":"Dentista","Notes":"","IsDone":false,"CompletedAt":null,
               "When":"Upcoming","DayPart":"Morning","ScheduledDate":"2026-10-02T00:00:00+01:00","Deadline":null,
               "ProjectId":null,"IsTrashed":false,"Tags":"","Checklist":[]}
             ]}
            """);

        var repository = Repository();
        var result = repository.Load();

        Assert.Equal(LoadStatus.Loaded, result.Status);
        var dinner = result.Items[0];
        Assert.True(dinner.IsEvening);
        Assert.Equal(new DateOnly(2026, 10, 3), dinner.Deadline);
        Assert.Equal(projectId, dinner.ProjectId);
        Assert.Equal("#casa", dinner.Tags);
        // The one checklist of the old format becomes a checklist without a title.
        var checklist = Assert.Single(dinner.Checklists);
        Assert.Equal("", checklist.Title);
        Assert.Equal("Massa", Assert.Single(checklist.Items).Text);
        Assert.Empty(result.Items[1].Checklists);
        var dentist = result.Items[1];
        Assert.Equal(WhenKind.Upcoming, dentist.When);
        Assert.False(dentist.IsEvening);
        Assert.Equal(new DateOnly(2026, 10, 2), dentist.ScheduledDate);

        var casa = Assert.Single(result.Projects);
        Assert.Equal((projectId, "Casa"), (casa.Id, casa.Name));
        Assert.Null(casa.CreatedAt);
        repository.Save(repository.Snapshot(result.Items, result.Projects));
        Assert.Contains("\"Name\":\"Casa\"", File.ReadAllText(DataFile));
    }

    [Fact]
    public void An_unknown_value_does_not_lose_the_file()
    {
        File.WriteAllText(DataFile, """{"SchemaVersion":1,"Items":[{"Title":"a","When":"Tomorrowish"},{"Title":"b","When":"Someday"}]}""");

        var result = Repository().Load();

        Assert.Equal(LoadStatus.Loaded, result.Status);
        Assert.Equal([WhenKind.Inbox, WhenKind.Someday], result.Items.Select(i => i.When));
        Assert.NotEqual(Guid.Empty, result.Items[0].Id);
        Assert.NotEqual(result.Items[0].Id, result.Items[1].Id);
    }

    [Fact]
    public void Odd_records_are_repaired_on_load()
    {
        var id = Guid.NewGuid();
        File.WriteAllText(DataFile, $$"""
            {"SchemaVersion":1,"Items":[
              {"Id":"{{id}}","Title":"a","When":"Upcoming"},
              {"Id":"{{id}}","When":"Anytime","ScheduledDate":"2026-10-09","IsEvening":true},
              null
            ]}
            """);

        var items = Repository().Load().Items;

        Assert.Equal(2, items.Count);
        Assert.Equal(WhenKind.Anytime, items[0].When); // Upcoming needs a day
        Assert.Null(items[1].ScheduledDate);           // only Upcoming keeps a day
        Assert.False(items[1].IsEvening);              // only Today has an evening
        Assert.Equal("", items[1].Title);
        Assert.NotEqual(items[0].Id, items[1].Id);
    }

    [Fact]
    public void A_damaged_file_is_copied_aside_before_starting_over()
    {
        const string damaged = "{\"Items\":[{\"Title\":\"meio fich";
        File.WriteAllText(DataFile, damaged);

        var repository = Repository();
        var result = repository.Load();

        Assert.Equal(LoadStatus.Recovered, result.Status);
        Assert.Empty(result.Items);
        Assert.NotNull(result.BackupPath);
        Assert.Equal(damaged, File.ReadAllText(result.BackupPath));
        Assert.StartsWith("teta.corrupt-", Path.GetFileName(result.BackupPath));

        // With the copy safe, saving is allowed again.
        Assert.False(repository.IsReadOnly);
        Assert.Equal(SaveResult.Saved, repository.Save(repository.Snapshot([new TodoItem { Title = "novo" }], [])));
        Assert.Equal(damaged, File.ReadAllText(result.BackupPath));
    }

    [Fact]
    public void Two_damaged_loads_keep_both_copies()
    {
        File.WriteAllText(DataFile, "not json");
        var first = Repository().Load().BackupPath;
        var second = Repository().Load().BackupPath;

        Assert.NotEqual(first, second);
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(second));
    }

    [Fact]
    public void A_byte_order_mark_is_fine()
    {
        File.WriteAllText(DataFile, """{"SchemaVersion":1,"Items":[{"Title":"a"}]}""", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var result = Repository().Load();

        Assert.Equal(LoadStatus.Loaded, result.Status);
        Assert.Equal("a", Assert.Single(result.Items).Title);
    }

    [Fact]
    public void A_file_that_cannot_be_read_is_never_written_over()
    {
        // A folder where the file should be: reading it fails on every OS.
        Directory.CreateDirectory(DataFile);

        var repository = Repository();
        var result = repository.Load();

        Assert.Equal(LoadStatus.Unreadable, result.Status);
        Assert.True(repository.IsReadOnly);
        Assert.Equal(SaveResult.Skipped, repository.Save(repository.Snapshot([new TodoItem { Title = "x" }], [])));
        Assert.True(Directory.Exists(DataFile));
    }

    [Fact]
    public void A_file_from_a_newer_version_loads_but_is_not_written_over()
    {
        const string newer = """{"SchemaVersion":99,"Items":[{"Title":"a","When":"Today","Priority":"High"}]}""";
        File.WriteAllText(DataFile, newer);

        var repository = Repository();
        var result = repository.Load();

        Assert.Equal(LoadStatus.NewerVersion, result.Status);
        Assert.Equal("a", Assert.Single(result.Items).Title);
        Assert.Equal(SaveResult.Skipped, repository.Save(repository.Snapshot(result.Items, result.Projects)));
        Assert.Equal(newer, File.ReadAllText(DataFile));
    }

    [Fact]
    public void A_failed_write_is_reported_and_leaves_no_temporary_file()
    {
        // The data file's folder is a file, so the folder can't be created.
        var blocker = Path.Combine(_folder, "blocked");
        File.WriteAllText(blocker, "");
        var repository = new TodoRepository(Path.Combine(blocker, "teta.json"));

        Assert.Equal(SaveResult.Failed, repository.Save(repository.Snapshot([new TodoItem { Title = "x" }], [])));
        Assert.Equal(["blocked"], Directory.GetFiles(_folder).Select(Path.GetFileName));
    }

    [Fact]
    public void Tasks_lose_a_list_that_no_longer_exists()
    {
        var kept = Guid.NewGuid();
        File.WriteAllText(DataFile, $$"""
            {"SchemaVersion":1,"Projects":[{"Id":"{{kept}}","Name":"Casa"}],"Items":[
              {"Title":"a","When":"Anytime","ProjectId":"{{kept}}"},
              {"Title":"b","When":"Anytime","ProjectId":"{{Guid.NewGuid()}}"}
            ]}
            """);

        var items = Repository().Load().Items;

        Assert.Equal(kept, items[0].ProjectId);
        Assert.Null(items[1].ProjectId);
    }

    [Fact]
    public void A_task_in_a_list_is_not_left_in_the_inbox()
    {
        var list = Guid.NewGuid();
        File.WriteAllText(DataFile, $$"""
            {"SchemaVersion":1,"Projects":[{"Id":"{{list}}","Name":"Casa"}],"Items":[{"Title":"a","When":"Inbox","ProjectId":"{{list}}"}]}
            """);

        var item = Assert.Single(Repository().Load().Items);

        Assert.Equal(WhenKind.Anytime, item.When);
        Assert.Equal(list, item.ProjectId);
    }

    [Fact]
    public void Odd_lists_are_repaired_on_load()
    {
        var id = Guid.NewGuid();
        File.WriteAllText(DataFile, $$"""
            {"SchemaVersion":1,"Projects":[
              {"Id":"{{id}}","Name":"  Casa \n nova "},
              {"Id":"{{id}}","Name":"Outra"},
              {"Name":null},
              null
            ],"Items":[{"Title":"a","When":"Anytime","ProjectId":"{{id}}"}]}
            """);

        var result = Repository().Load();

        Assert.Equal(["Casa nova", "Outra", "Sem nome"], result.Projects.Select(p => p.Name));
        Assert.Equal(3, result.Projects.Select(p => p.Id).Where(i => i != Guid.Empty).Distinct().Count());
        Assert.Equal(id, result.Projects[0].Id);
        Assert.Equal(id, Assert.Single(result.Items).ProjectId);
    }

    [Theory]
    [InlineData("2026-10-09", 2026, 10, 9)]
    [InlineData("2026-10-09T00:00:00+01:00", 2026, 10, 9)]
    [InlineData("2026-10-09T00:00:00-03:00", 2026, 10, 9)]
    [InlineData("2026-10-09T23:00:00Z", 2026, 10, 9)]
    public void Dates_from_either_version_parse(string text, int year, int month, int day)
    {
        Assert.Equal(new DateOnly(year, month, day), TodoRepository.ParseDate(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("amanhã")]
    public void Unparseable_dates_are_dropped(string? text)
    {
        Assert.Null(TodoRepository.ParseDate(text));
    }

    [Fact]
    public void IsFavorite_survives_save_and_load()
    {
        var repo = Repository();
        var fav = new TodoItem { Title = "Favorito", IsFavorite = true };
        var regular = new TodoItem { Title = "Normal", IsFavorite = false };

        repo.Save(repo.Snapshot([fav, regular], []));
        var loaded = Repository().Load();

        Assert.Equal(2, loaded.Items.Count);
        Assert.True(loaded.Items.First(i => i.Title == "Favorito").IsFavorite);
        Assert.False(loaded.Items.First(i => i.Title == "Normal").IsFavorite);
    }

    [Fact]
    public void The_repeat_survives_save_and_load_and_is_left_out_when_there_is_none()
    {
        var repo = Repository();
        var weekly = new TodoItem { Title = "Lixo", Repeat = RepeatKind.Weekly };
        var made = new TodoItem { Title = "Lixo", Repeat = RepeatKind.Weekly, RepeatedFrom = weekly.Id };
        var once = new TodoItem { Title = "Uma vez" };

        repo.Save(repo.Snapshot([weekly, made, once], []));
        var text = File.ReadAllText(DataFile);
        var loaded = Repository().Load().Items;

        Assert.Equal(RepeatKind.Weekly, loaded.First(i => i.Id == weekly.Id).Repeat);
        Assert.Equal(weekly.Id, loaded.First(i => i.Id == made.Id).RepeatedFrom);
        Assert.Equal(RepeatKind.None, loaded.First(i => i.Id == once.Id).Repeat);
        Assert.Equal(2, text.Split("\"Repeat\"").Length - 1);
    }

    [Fact]
    public void An_unknown_repeat_reads_as_none()
    {
        File.WriteAllText(DataFile, """{"SchemaVersion":1,"Items":[{"Id":"6f1c2f43-8a8e-4d1e-9a52-0b1f0e1d2c3b","Title":"x","Repeat":"Fortnightly"}]}""");

        Assert.Equal(RepeatKind.None, Assert.Single(Repository().Load().Items).Repeat);
    }

    [Fact]
    public void Whether_a_list_tints_its_tasks_survives_and_the_default_is_left_out()
    {
        var repo = Repository();
        repo.Save(repo.Snapshot([], [new Project { Name = "Casa", Color = 3, TintTasks = true }, new Project { Name = "Simples" }]));
        var text = File.ReadAllText(DataFile);
        var loaded = Repository().Load().Projects;

        Assert.True(loaded.First(p => p.Name == "Casa").TintTasks);
        Assert.False(loaded.First(p => p.Name == "Simples").TintTasks);
        Assert.Single(text.Split("\"TintTasks\"").Skip(1));
    }

    [Fact]
    public void A_lists_colour_and_icon_survive_and_the_defaults_are_left_out()
    {
        var repo = Repository();
        var casa = new Project { Name = "Casa", Color = 3, Icon = "\uE80F" };
        var plain = new Project { Name = "Simples" };

        repo.Save(repo.Snapshot([], [casa, plain]));
        var text = File.ReadAllText(DataFile);
        var loaded = Repository().Load().Projects;

        Assert.Equal((3, "\uE80F"), (loaded.First(p => p.Name == "Casa").Color, loaded.First(p => p.Name == "Casa").Icon));
        var simple = loaded.First(p => p.Name == "Simples");
        Assert.Equal((Project.NoColor, ProjectIcons.Default), (simple.Color, simple.Icon));
        Assert.Single(text.Split("\"Color\"").Skip(1));
        Assert.Single(text.Split("\"Icon\"").Skip(1));
    }

    [Fact]
    public void A_colour_or_icon_out_of_range_reads_as_the_default()
    {
        File.WriteAllText(DataFile, """{"SchemaVersion":1,"Projects":[{"Id":"6f1c2f43-8a8e-4d1e-9a52-0b1f0e1d2c3b","Name":"X","Color":99,"Icon":"zzz"}]}""");

        var project = Assert.Single(Repository().Load().Projects);

        Assert.Equal((Project.NoColor, ProjectIcons.Default), (project.Color, project.Icon));
    }
}
