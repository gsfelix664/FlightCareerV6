using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace FlightCareer.UI.Views
{
    public partial class DebugWindow : Window
    {
        public DebugWindow()
        {
            // Números com a vírgula do Windows em português (o WPF usa en-US por padrão)
            Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
            InitializeComponent();
        }
    }
}
