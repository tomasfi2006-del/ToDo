using Teta.Persistence;

namespace Teta.Tests;

public sealed class AppSettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "teta-tests", Guid.NewGuid().ToString("N"));

    private string File_ => Path.Combine(_folder, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Without_a_file_the_defaults_apply()
    {
        var settings = AppSettings.Load(File_);

        Assert.False(settings.Compact);
        Assert.Equal(ThemeChoice.System, settings.Theme);
        Assert.Equal(AppSettings.NoAccent, settings.Accent);
    }

    [Fact]
    public void The_choices_survive_a_save_and_load()
    {
        var saved = new AppSettings { Compact = true, Theme = ThemeChoice.Dark, Accent = 5 };

        Assert.True(saved.Save(File_));
        var loaded = AppSettings.Load(File_);

        Assert.True(loaded.Compact);
        Assert.Equal(ThemeChoice.Dark, loaded.Theme);
        Assert.Equal(5, loaded.Accent);
        Assert.False(File.Exists(File_ + ".tmp"));
    }

    [Fact]
    public void A_damaged_file_or_odd_values_mean_the_defaults()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(File_, "{ not json");
        Assert.False(AppSettings.Load(File_).Compact);

        File.WriteAllText(File_, """{"Compact":true,"Theme":"Purple","Accent":42}""");
        var odd = AppSettings.Load(File_);

        Assert.Equal(ThemeChoice.System, odd.Theme);
        Assert.Equal(AppSettings.NoAccent, odd.Accent);
    }

    [Fact]
    public void The_assistant_choices_survive_and_an_empty_key_is_not_written()
    {
        new AppSettings { AssistantKeyProtected = "abc", AssistantConsent = true }.Save(File_);
        var loaded = AppSettings.Load(File_);

        Assert.Equal("abc", loaded.AssistantKeyProtected);
        Assert.True(loaded.AssistantConsent);
        Assert.Null(loaded.AssistantKey);
        Assert.DoesNotContain("\"AssistantKey\"", File.ReadAllText(File_));
    }

    [Fact]
    public void A_key_typed_into_the_file_is_read()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(File_, """{"AssistantKey":"AIza-test"}""");

        Assert.Equal("AIza-test", AppSettings.Load(File_).AssistantKey);
    }
}
