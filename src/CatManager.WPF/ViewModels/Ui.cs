using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace CatManager.WPF.ViewModels;

/// <summary>Small shared converters reachable through x:Static.</summary>
public static class Ui
{
    public static IValueConverter CountToVisibility { get; } = new CountVis();

    /// <summary>Visible when the value is null (for fallbacks shown until something has loaded).</summary>
    /// <summary>Visible when every bound value is true.</summary>
    public static IMultiValueConverter AllTrueToVisible { get; } = new AllTrue();

    private sealed class AllTrue : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) =>
            values.All(v => v is true) ? Visibility.Visible : Visibility.Collapsed;

        public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    public static IValueConverter NullToVisible { get; } = new NullVis();

    private sealed class NullVis : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is null ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>Collapsed when the value is null (an optional icon).</summary>
    public static IValueConverter NullToCollapsed { get; } = new NotNullVis();

    private sealed class NotNullVis : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is null ? Visibility.Collapsed : Visibility.Visible;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    public static IValueConverter ZeroToVisibility { get; } = new ZeroVis();

    private sealed class ZeroVis : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is 0 ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private sealed class CountVis : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is int n && n > 0 ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
