using System.Text.Json;
using System.Text.Json.Serialization;
using Teta.Models;

namespace Teta.Persistence;

public enum ThemeChoice { System, Light, Dark }

/// <summary>
/// How the app looks, kept in its own small file (settings.json) so it never touches the tasks.
/// A missing or damaged file means the defaults: it only ever costs the choices, never the data.
/// </summary>
public sealed class AppSettings
{
    /// <summary>Rows closer together.</summary>
    public bool Compact { get; set; }

    /// <summary>Light, dark, or whichever Windows uses. Applied when the app starts.</summary>
    public ThemeChoice Theme { get; set; }

    /// <summary>An index into <see cref="TagColors.Palette"/> for the accent colour, or -1 for Windows' own. Applied when the app starts.</summary>
    public int Accent { get; set; } = NoAccent;

    public const int NoAccent = -1;

    /// <summary>The Gemini key, encrypted for this Windows account (base64). Never written in the clear.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AssistantKeyProtected { get; set; }

    /// <summary>
    /// A key typed by hand into settings.json. The app reads it, keeps it encrypted in
    /// <see cref="AssistantKeyProtected"/> from then on, and takes it out of the file.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AssistantKey { get; set; }

    /// <summary>The person agreed to their tasks' titles, days and lists being sent to Google when they ask the assistant.</summary>
    public bool AssistantConsent { get; set; }

    /// <summary>Reads the file; the defaults if it isn't there or can't be read. Values out of range are put right.</summary>
    public static AppSettings Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJsonContext.Default.AppSettings) is { } settings)
            {
                if (!Enum.IsDefined(settings.Theme))
                    settings.Theme = ThemeChoice.System;
                if (settings.Accent < 0 || settings.Accent >= TagColors.Count)
                    settings.Accent = NoAccent;
                return settings;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
        }
        return new AppSettings();
    }

    /// <summary>Writes the file. False if it couldn't be (the choices then last until the app closes).</summary>
    public bool Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, SettingsJsonContext.Default.AppSettings));
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true, WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
