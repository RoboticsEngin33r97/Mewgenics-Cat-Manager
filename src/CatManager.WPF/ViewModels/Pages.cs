using CommunityToolkit.Mvvm.ComponentModel;

namespace CatManager.WPF.ViewModels;

/// <summary>A navigation entry in the side bar.</summary>
public sealed record NavItem(string Key, string Title, string Glyph, string Shortcut);

/// <summary>A section that is planned for a later phase. Says so instead of pretending.</summary>
public sealed class PlaceholderViewModel(string title, string description) : ObservableObject
{
    public string Title { get; } = title;
    public string Description { get; } = description;
}
