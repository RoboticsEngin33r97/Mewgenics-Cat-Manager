using CatManager.Infrastructure;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly DialogService _dialogs;
    private readonly GameCatalogService _catalogs;

    public SettingsViewModel(SettingsService settings, DialogService dialogs, GameCatalogService catalogs)
    {
        _settings = settings;
        _dialogs = dialogs;
        _catalogs = catalogs;
        var s = settings.Current;
        IsDarkTheme = s.Theme == AppTheme.Dark;
        GamePackagePath = s.GamePackagePath ?? "";
        Language = s.GameTextLanguage;
        AnimateCats = s.AnimateCats;
        CatSounds = s.CatSounds;
        CatEffectSounds = s.CatEffectSounds;
        Humor = s.Humor;
        ShowRadio = s.ShowRadio;
        CatSoundVolume = Math.Round(s.CatSoundVolume * 100);
    }

    public IReadOnlyList<string> Languages { get; } = ["en", "de", "fr", "sp", "it", "pt-br", "ru", "ko", "ja", "zh-cn"];

    public string DataDirectory => AppPaths.DataDirectory;

    /// <summary>The app's version (from the build).</summary>
    public string Version { get; } = "Version " + (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "?");

    [RelayCommand]
    private static void OpenDataFolder() => OpenFolder(AppPaths.DataDirectory);

    [RelayCommand]
    private static void OpenLogFolder() => OpenFolder(AppPaths.LogDirectory);

    /// <summary>Shows a local folder in File Explorer (created first if it does not exist yet).</summary>
    private static void OpenFolder(string path)
    {
        System.IO.Directory.CreateDirectory(path);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true })?.Dispose();
    }

    public string DetectedPackage => _catalogs.PackagePath ?? "(not found yet)";

    [ObservableProperty] public partial bool IsDarkTheme { get; set; }
    [ObservableProperty] public partial string GamePackagePath { get; set; }
    [ObservableProperty] public partial string Language { get; set; }
    [ObservableProperty] public partial string? Message { get; private set; }
    [ObservableProperty] public partial bool AnimateCats { get; set; }
    [ObservableProperty] public partial bool CatSounds { get; set; }
    [ObservableProperty] public partial bool CatEffectSounds { get; set; }
    [ObservableProperty] public partial bool Humor { get; set; }
    [ObservableProperty] public partial bool ShowRadio { get; set; }

    /// <summary>Volume in percent (0–100).</summary>
    [ObservableProperty] public partial double CatSoundVolume { get; set; }

    partial void OnAnimateCatsChanged(bool value) => _settings.Update(s => s with { AnimateCats = value });

    partial void OnCatSoundsChanged(bool value) => _settings.Update(s => s with { CatSounds = value });

    partial void OnCatEffectSoundsChanged(bool value) => _settings.Update(s => s with { CatEffectSounds = value });

    partial void OnHumorChanged(bool value) => _settings.Update(s => s with { Humor = value });

    partial void OnShowRadioChanged(bool value) => _settings.Update(s => s with { ShowRadio = value });

    partial void OnCatSoundVolumeChanged(double value) => _settings.Update(s => s with { CatSoundVolume = Math.Clamp(Math.Round(value) / 100, 0, 1) });

    partial void OnIsDarkThemeChanged(bool value) => _settings.Update(s => s with { Theme = value ? AppTheme.Dark : AppTheme.Light });

    partial void OnLanguageChanged(string value)
    {
        _settings.Update(s => s with { GameTextLanguage = value });
        Message = "Reload the save (F5) to apply the new game-text language.";
    }

    [RelayCommand]
    private void BrowseGamePackage()
    {
        if (_dialogs.PickGamePackage() is { } p)
        {
            GamePackagePath = p;
            ApplyGamePackage();
        }
    }

    [RelayCommand]
    private void ApplyGamePackage()
    {
        _settings.Update(s => s with { GamePackagePath = string.IsNullOrWhiteSpace(GamePackagePath) ? null : GamePackagePath.Trim() });
        Message = "Reload the save (F5) to apply the game data path.";
    }
}
