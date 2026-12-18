using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace FlightCareer.UI.Utils
{
    public sealed class FractionToGridLengthConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double fraction = value switch
            {
                double d => d,
                float f => f,
                decimal m => (double)m,
                int i => i,
                _ => 0.0
            };

            if (double.IsNaN(fraction) || double.IsInfinity(fraction) || fraction <= 0.0)
                return new GridLength(0.0, GridUnitType.Star);

            return new GridLength(fraction, GridUnitType.Star);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
