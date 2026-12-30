using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace TBHAutoStudio.Controls;

public sealed class PillCornerConverter : IValueConverter
{
    public static readonly PillCornerConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is double h && !double.IsNaN(h) && h > 0)
        {
            return new CornerRadius(h / 2.0);
        }
        return new CornerRadius(18);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }
}
