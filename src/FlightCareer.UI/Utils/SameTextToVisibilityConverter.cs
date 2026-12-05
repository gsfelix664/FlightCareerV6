using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace FlightCareer.UI.Utils
{
    /// <summary>
    /// Compara o primeiro texto com o segundo (sem diferenciar espaços nas pontas nem maiúsculas).
    /// Sem parâmetro: visível salvo quando os dois têm conteúdo e são iguais.
    /// Com ConverterParameter="same": visível quando os dois têm conteúdo e são iguais.
    /// Uso: esconder o METAR da origem quando ele é o mesmo do destino (voo local).
    /// </summary>
    public class SameTextToVisibilityConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            string first = (values.Length > 0 ? values[0] as string : null)?.Trim() ?? string.Empty;
            string second = (values.Length > 1 ? values[1] as string : null)?.Trim() ?? string.Empty;

            bool same = first.Length > 0 && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
            bool wantSame = string.Equals(parameter as string, "same", StringComparison.OrdinalIgnoreCase);

            bool visible = wantSame ? same : !same;
            return visible ? Visibility.Visible : Visibility.Collapsed;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
