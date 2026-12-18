using System.Windows;
using FlightCareer.UI.ViewModels;

namespace FlightCareer.UI.Views
{
    public partial class CreatePilotWindow : Window
    {
        public CreatePilotWindow()
        {
            InitializeComponent();
            // A altura segue o conteúdo, mas nunca passa da área útil da tela (aí os campos rolam)
            MaxHeight = SystemParameters.WorkArea.Height;
            DataContextChanged += (s, e) =>
            {
                if (DataContext is CreatePilotViewModel vm)
                {
                    vm.RequestClose = () => {
                        this.DialogResult = true;
                        this.Close();
                    };
                }
            };
        }
    }
}
