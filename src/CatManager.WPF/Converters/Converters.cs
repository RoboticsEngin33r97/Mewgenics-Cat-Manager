using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using CatManager.Core.Models;

namespace CatManager.WPF.Converters;

/// <summary>
/// Colours a heritable base stat. The game rolls heritable stats in 3–7 (observed range; see SAVE_FORMAT.md),
/// so 7 is best and 3 is worst. Purely visual.
/// </summary>
public sealed class StatBrushConverter : IValueConverter
{
    private static readonly Brush Best = Frozen(0x4C, 0xC2, 0x6A);
    private static readonly Brush Good = Frozen(0x8F, 0xCF, 0x6B);
    private static readonly Brush Low = Frozen(0xE0, 0x9A, 0x3E);
    private static readonly Brush Worst = Frozen(0xE0, 0x55, 0x55);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value is string s && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : value) switch
    {
        >= 7 => Best,
        6 => Good,
        4 => Low,
        <= 3 and int => Worst,
        _ => Neutral.Text,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    internal static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>Status → accent colour: living cats normal, dead red-ish, departed muted, adventure blue.</summary>
public sealed class StatusBrushConverter : IValueConverter
{
    private static readonly Brush InHouse = StatBrushConverter.Frozen(0x4C, 0xC2, 0x6A);
    private static readonly Brush Adventure = StatBrushConverter.Frozen(0x4A, 0x9E, 0xE8);
    private static readonly Brush Dead = StatBrushConverter.Frozen(0xC0, 0x50, 0x50);
    private static readonly Brush Departed = StatBrushConverter.Frozen(0x9A, 0x8A, 0xC8);
    private static readonly Brush Unknown = StatBrushConverter.Frozen(0x90, 0x90, 0x90);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        CatStatus.InHouse => InHouse,
        CatStatus.OnAdventure => Adventure,
        CatStatus.Dead => Dead,
        CatStatus.Departed => Departed,
        _ => Unknown,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Dims rows of cats that are no longer in the colony.</summary>
public sealed class StatusOpacityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is CatStatus.Dead or CatStatus.Departed ? 0.6 : 1.0;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Shows the tombstone only for a dead cat: <see cref="CatStatus.Dead"/> → Visible, anything else → Collapsed.</summary>
public sealed class DeadToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is CatStatus.Dead ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Inbreeding coefficient → colour by the game's descriptive bands.</summary>
public sealed class InbreedingBrushConverter : IValueConverter
{
    private static readonly Brush Moderate = StatBrushConverter.Frozen(0xE0, 0x9A, 0x3E);
    private static readonly Brush High = StatBrushConverter.Frozen(0xE0, 0x55, 0x55);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        double d when d >= 0.25 => High,
        double d when d >= 0.10 => Moderate,
        _ => Neutral.Text,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value is true) ^ Invert ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null || (value is string s && s.Length == 0) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Positive/negative trait colouring in the details view.</summary>
public sealed class NegativeBrushConverter : IValueConverter
{
    private static readonly Brush Negative = StatBrushConverter.Frozen(0xE0, 0x6A, 0x6A);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Negative : Neutral.Text;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>The theme's normal text brush. Converters return it instead of UnsetValue, which would not inherit the themed colour.</summary>
internal static class Neutral
{
    public static object Text => Application.Current?.TryFindResource("TextFillColorPrimaryBrush") ?? SystemColors.ControlTextBrush;
}

/// <summary>A portrait name of swfs/portraits.swf (e.g. "PyrophinaPortrait") → the game icon that draws it from the user's installation.</summary>
public sealed class PortraitIconConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string { Length: > 0 } name ? new CatManager.WPF.Portraits.IconRef(CatManager.GameData.CatArt.GameIconKind.Portrait, name, Title: parameter as string) : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
