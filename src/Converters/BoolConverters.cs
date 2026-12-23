using System;
using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace SourceGit.Converters
{
    public static class BoolConverters
    {
        public class ToSelectedIndexConverter : IValueConverter
        {
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return value is true ? 1 : 0;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return value is int idx and >= 0 ? idx == 1 : BindingOperations.DoNothing;
            }
        }

        public static readonly ToSelectedIndexConverter ToSelectedIndex = new ToSelectedIndexConverter();

        public static readonly FuncValueConverter<bool, FontWeight> IsBoldToFontWeight =
            new(x => x ? FontWeight.Bold : FontWeight.Regular);

        public static readonly FuncValueConverter<bool, double> IsMergedToOpacity =
            new(x => x ? 1 : 0.65);

        public static readonly FuncValueConverter<bool, IBrush> IsWarningToBrush =
            new(x => x ? Brushes.DarkGoldenrod : Application.Current?.FindResource("Brush.FG1") as IBrush);
    }
}
