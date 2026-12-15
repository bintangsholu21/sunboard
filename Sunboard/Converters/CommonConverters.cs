using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace Sunboard.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool flag = value is bool b && b;
        if (Invert)
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is Visibility v && v == Visibility.Visible;
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool hasValue = value is not null;
        if (Invert)
        {
            hasValue = !hasValue;
        }

        return hasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class StringEqualsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? parameter?.ToString() ?? Binding.DoNothing : Binding.DoNothing;
}

public sealed class HexColorToColorConverter : IValueConverter
{
    private static readonly Color FallbackColor = (Color)ColorConverter.ConvertFromString("#F59E0B");

    internal static Color ParseOrFallback(object? value)
    {
        if (value is string hex && !string.IsNullOrWhiteSpace(hex))
        {
            try
            {
                return (Color)ColorConverter.ConvertFromString(hex);
            }
            catch
            {
                return FallbackColor;
            }
        }

        return FallbackColor;
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => ParseOrFallback(value);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class HexColorToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush FallbackBrush = CreateFrozen((Color)ColorConverter.ConvertFromString("#F59E0B"));

    public byte Alpha { get; set; } = 255;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        Color color = HexColorToColorConverter.ParseOrFallback(value);
        if (Alpha < 255)
        {
            color = Color.FromArgb(Alpha, color.R, color.G, color.B);
        }

        return CreateFrozen(color);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;

    private static SolidColorBrush CreateFrozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

public sealed class HexColorToPadGradientConverter : IValueConverter
{
    private static readonly Color BaseDark = Color.FromRgb(0x18, 0x16, 0x24);

    public double TopMix { get; set; } = 0.32;
    public double BottomMix { get; set; } = 0.12;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        Color accent = HexColorToColorConverter.ParseOrFallback(value);
        Color topColor = Blend(BaseDark, accent, TopMix);
        Color bottomColor = Blend(BaseDark, accent, BottomMix);

        var gradient = new LinearGradientBrush(topColor, bottomColor, new Point(0, 0), new Point(1, 1));
        gradient.Freeze();
        return gradient;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;

    private static Color Blend(Color baseColor, Color accent, double weight)
    {
        byte r = (byte)Math.Clamp(baseColor.R + (accent.R - baseColor.R) * weight, 0, 255);
        byte g = (byte)Math.Clamp(baseColor.G + (accent.G - baseColor.G) * weight, 0, 255);
        byte b = (byte)Math.Clamp(baseColor.B + (accent.B - baseColor.B) * weight, 0, 255);
        return Color.FromRgb(r, g, b);
    }
}
