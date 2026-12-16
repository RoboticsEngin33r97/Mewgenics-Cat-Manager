using System.Text.Json;
using System.Text.Json.Serialization;
using CatManager.Core.Colony;

namespace CatManager.Infrastructure;

public enum AppTheme
{
    Dark,
    Light,
}

/// <summary>A named registry filter saved by the user.</summary>
public sealed record FilterPreset(string Name, CatFilterCriteria Criteria);

/// <summary>Application settings (JSON in the data directory).</summary>
public sealed record AppSettings
{
    public AppTheme Theme { get; init; } = AppTheme.Dark;

    /// <summary>The save opened last; reopened on start if it still exists.</summary>
    public string? LastSavePath { get; init; }

    /// <summary>Manual path to resources.gpak; null = find it through Steam.</summary>
    public string? GamePackagePath { get; init; }

    /// <summary>Language column of the game's text table ("en", "de", "ru", …).</summary>
    public string GameTextLanguage { get; init; } = "en";

    /// <summary>Show unknown/raw fields in the cat details view.</summary>
    public bool ShowRawFields { get; init; }

    /// <summary>Registry columns the user hid (by column key).</summary>
    public IReadOnlyList<string> HiddenColumns { get; init; } = [];

    public IReadOnlyList<FilterPreset> FilterPresets { get; init; } = [];
}

/// <summary>Loads and saves <see cref="AppSettings"/>. A broken file is kept aside and defaults are used.</summary>
public sealed class SettingsStore(string? path = null)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path = path ?? AppPaths.SettingsFile;

    public AppSettings Load()
    {
        if (!File.Exists(_path))
        {
            return new AppSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Options) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            File.Copy(_path, _path + ".broken", overwrite: true);
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options));
        File.Move(tmp, _path, overwrite: true);
    }
}
