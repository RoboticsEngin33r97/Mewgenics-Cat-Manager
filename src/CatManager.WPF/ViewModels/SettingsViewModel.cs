using System.Windows.Media;
using CatManager.Infrastructure;
using CatManager.Sync;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>A choice of how many cats to keep; null for the automatic number.</summary>
public sealed record KeepCountChoice(int? Count, string Label);

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly DialogService _dialogs;
    private readonly GameCatalogService _catalogs;
    private readonly PhoneSyncService _phones;

    public SettingsViewModel(SettingsService settings, DialogService dialogs, GameCatalogService catalogs, PhoneSyncService phones)
    {
        _settings = settings;
        _dialogs = dialogs;
        _catalogs = catalogs;
        _phones = phones;
        PhoneSync = settings.Current.PhoneSync;
        phones.Changed += (_, _) => RefreshPhones();
        RefreshPhones();
        var s = settings.Current;
        IsDarkTheme = s.Theme == AppTheme.Dark;
        GamePackagePath = s.GamePackagePath ?? "";
        Language = s.GameTextLanguage;
        AnimateCats = s.AnimateCats;
        CatSounds = s.CatSounds;
        CatEffectSounds = s.CatEffectSounds;
        ShowAdvanced = s.ShowAdvanced;
        KeepChoice = KeepChoices.FirstOrDefault(c => c.Count == s.CatsToKeep) ?? KeepChoices[0];
        Humor = s.Humor;
        ShowRadio = s.ShowRadio;
        CatSoundVolume = Math.Round(s.CatSoundVolume * 100);
    }

    /// <summary>Every page in the menu, or only the five for everyday use.</summary>
    [ObservableProperty] public partial bool ShowAdvanced { get; set; }

    partial void OnShowAdvancedChanged(bool value) => _settings.Update(s => s with { ShowAdvanced = value });

    public IReadOnlyList<KeepCountChoice> KeepChoices { get; } =
        [new(null, "Automatic: four to a room"), .. Enumerable.Range(4, 27).Select(n => new KeepCountChoice(n, $"{n} cats"))];

    /// <summary>How many cats the advice keeps.</summary>
    [ObservableProperty] public partial KeepCountChoice? KeepChoice { get; set; }

    partial void OnKeepChoiceChanged(KeepCountChoice? value) => _settings.Update(s => s with { CatsToKeep = value?.Count });

    [ObservableProperty] public partial bool PhoneSync { get; set; }
    [ObservableProperty] public partial IReadOnlyList<PairedPhone> Phones { get; private set; } = [];
    [ObservableProperty] public partial string PhoneStatus { get; private set; } = "";

    /// <summary>The QR code to scan, drawn as one shape; null when no pairing is under way.</summary>
    [ObservableProperty] public partial Geometry? PairingCode { get; private set; }

    /// <summary>The same link as text, for a phone that cannot scan it.</summary>
    [ObservableProperty] public partial string? PairingLink { get; private set; }

    partial void OnPhoneSyncChanged(bool value)
    {
        if (value != _settings.Current.PhoneSync)
        {
            _phones.SetEnabled(value);
        }
    }

    private void RefreshPhones()
    {
        if (Phones.Count < _phones.Phones.Count || !_phones.IsRunning)
        {
            HidePairingCode(); // the code was used
        }

        Phones = _phones.Phones;
        PhoneStatus = _phones.Error ?? (!_phones.IsRunning ? "Off: nothing on the network can reach the app."
            : Phones.Count == 0 ? "On. No phone is paired yet." : "On.");
    }

    [RelayCommand]
    private void ShowPairingCode()
    {
        if (_phones.NewPairingLink() is not { } link)
        {
            return;
        }

        PairingLink = link.ToString();
        using var qr = QRCoder.QRCodeGenerator.GenerateQrCode(PairingLink, QRCoder.QRCodeGenerator.ECCLevel.M);
        var shape = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (var y = 0; y < qr.ModuleMatrix.Count; y++)
        {
            for (var x = 0; x < qr.ModuleMatrix[y].Count; x++)
            {
                if (qr.ModuleMatrix[y][x])
                {
                    shape.Children.Add(new RectangleGeometry(new System.Windows.Rect(x, y, 1, 1)));
                }
            }
        }

        shape.Freeze();
        PairingCode = shape;
    }

    [RelayCommand]
    private void HidePairingCode()
    {
        PairingCode = null;
        PairingLink = null;
    }

    [RelayCommand]
    private void RemovePhone(PairedPhone? phone)
    {
        if (phone is not null)
        {
            _phones.Remove(phone);
        }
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
