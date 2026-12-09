using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using PittIT.VbsControl.Models;

namespace PittIT.VbsControl.Converters;

public sealed class HealthToBrushConverter : IValueConverter
{
    public bool Background { get; set; }

    private static SolidColorBrush B(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }

    private static readonly SolidColorBrush Ok = B("#2E9D5B"), OkBg = B("#E6F4EC");
    private static readonly SolidColorBrush Warn = B("#D99A1E"), WarnBg = B("#FBF2DD");
    private static readonly SolidColorBrush Bad = B("#C83A32"), BadBg = B("#F9E3E1");
    private static readonly SolidColorBrush Info = B("#6B7280"), InfoBg = B("#EFEFEA");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value as Health? ?? Health.Info) switch
        {
            Health.Ok => Background ? OkBg : Ok,
            Health.Warning => Background ? WarnBg : Warn,
            Health.Bad => Background ? BadBg : Bad,
            _ => Background ? InfoBg : Info,
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null || value is string { Length: 0 } ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Alle Werte true → true (für IsEnabled aus mehreren Bedingungen).</summary>
public sealed class AllTrueConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.All(v => v is true);
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
