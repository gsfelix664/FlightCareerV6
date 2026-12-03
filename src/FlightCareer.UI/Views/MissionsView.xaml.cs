using System.Windows.Controls;
using System.Windows.Input;
using FlightCareer.UI.ViewModels;

namespace FlightCareer.UI.Views
{
    public partial class MissionsView : UserControl
    {
        public MissionsView()
        {
            InitializeComponent();
            SizeChanged += (_, _) => FitContractsColumn();
        }

        private double _autoColumnWidth = 460;

        /// <summary>
        /// Largura da lista: 700 px mostra todos os filtros em uma linha; em janela menor cede espaço ao mapa
        /// (painel direito 440 + divisores 24 + mapa 480). Acompanha a janela até o usuário arrastar o divisor.
        /// </summary>
        private void FitContractsColumn()
        {
            if (ActualWidth <= 0 || System.Math.Abs(ContractsColumn.Width.Value - _autoColumnWidth) > 0.5) return;
            _autoColumnWidth = System.Math.Clamp(ActualWidth - 440 - 24 - 480, 460, 700);
            ContractsColumn.Width = new System.Windows.GridLength(_autoColumnWidth);
        }

        private void MissionsList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (DataContext is MainViewModel vm && vm.CanAcceptMission)
                {
                    vm.AcceptSelectedMissionsCommand.Execute(null);
                }
            }
        }
    }
}
