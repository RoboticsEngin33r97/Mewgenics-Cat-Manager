using System.Windows;
using CatManager.Infrastructure;

namespace CatManager.WPF.Services;

/// <summary>Current settings, persisted on every change, and the theme switch.</summary>
public sealed class SettingsService(SettingsStore store)
{
    public AppSettings Current { get; private set; } = store.Load();

    public event EventHandler? Changed;

    public void Update(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var next = change(Current);
        if (next == Current)
        {
            return;
        }

        var themeChanged = next.Theme != Current.Theme;
        Current = next;
        store.Save(next);
        if (themeChanged)
        {
            ApplyTheme();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void ApplyTheme()
    {
        if (Application.Current is { } app)
        {
            app.ThemeMode = Current.Theme == AppTheme.Light ? ThemeMode.Light : ThemeMode.Dark;
        }
    }
}
