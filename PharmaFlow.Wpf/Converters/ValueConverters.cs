using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace PharmaFlow.Wpf.Converters
{
    /// <summary>Inverts a bool (true → false).</summary>
    public class InverseBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b ? !b : true;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b ? !b : false;
    }

    /// <summary>Maps ExpiryAlertLevel string ("Red"/"Orange"/"Yellow") to a SolidColorBrush.</summary>
    public class AlertLevelToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value?.ToString() switch
            {
                "Red" => new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35)),
                "Orange" => new SolidColorBrush(Color.FromRgb(0xFB, 0x8C, 0x00)),
                "Yellow" => new SolidColorBrush(Color.FromRgb(0xFD, 0xD8, 0x35)),
                _ => new SolidColorBrush(Colors.Transparent)
            };
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }

    /// <summary>Formats a decimal as Pakistani Rupees: Rs.1,234.</summary>
    public class RupeeConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is decimal d ? $"Rs.{d:N0}" : "Rs.0";
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }

    /// <summary>Returns Visibility.Visible if string is non-empty.</summary>
    public class StringToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => string.IsNullOrWhiteSpace(value?.ToString()) ? Visibility.Collapsed : Visibility.Visible;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }

    /// <summary>Returns Visibility.Collapsed if bool is true (inverse of BoolToVisibility).</summary>
    public class InverseBoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b && b ? Visibility.Collapsed : Visibility.Visible;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }

    /// <summary>Formats a DateTime as "dd-MMM-yyyy".</summary>
    public class DateFormatConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is DateTime dt)
            {
                string fmt = parameter?.ToString() ?? "dd-MMM-yyyy";
                return dt.ToString(fmt);
            }
            return value?.ToString() ?? "";
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }

    /// <summary>Maps UrgencyLevel string to background color for the reorder table.</summary>
    public class UrgencyToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value?.ToString() switch
            {
                "Critical" => new SolidColorBrush(Color.FromArgb(0x30, 0xE5, 0x39, 0x35)),
                "High" => new SolidColorBrush(Color.FromArgb(0x30, 0xFB, 0x8C, 0x00)),
                "Medium" => new SolidColorBrush(Color.FromArgb(0x30, 0xFD, 0xD8, 0x35)),
                _ => new SolidColorBrush(Colors.Transparent)
            };
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }

    public class GuidShortConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is Guid g ? g.ToString().Substring(0, 8).ToUpper() : value?.ToString() ?? "";

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }
}
