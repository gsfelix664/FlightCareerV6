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
            SizeChanged += (_, _) => FitColumns();
        }

        private const double Splitters = 24, MapMin = 480;
        private double _autoContractsWidth = 460;
        private double _autoDetailsWidth = 440;

        /// <summary>
        /// Larguras em que os textos aparecem inteiros: lista até 760 px (700 já mostra todos os filtros em uma linha)
        /// e painel da missão até 620 px. Em janela menor cedem espaço ao mapa, a lista por último.
        /// Cada coluna acompanha a janela até o usuário arrastar o divisor dela.
        /// </summary>
        private void FitColumns()
        {
            if (ActualWidth <= 0) return;
            double free = ActualWidth - Splitters - MapMin;

            if (IsAuto(DetailsColumn, _autoDetailsWidth))
            {
                _autoDetailsWidth = System.Math.Clamp(free - 700, 440, 620);
                DetailsColumn.Width = new System.Windows.GridLength(_autoDetailsWidth);
            }

            if (IsAuto(ContractsColumn, _autoContractsWidth))
            {
                // Janela estreita: a lista encolhe até 320 para o painel direito não sair da tela (margens 32, mapa mínimo 260).
                double fits = ActualWidth - 32 - Splitters - 260 - DetailsColumn.Width.Value;
                double min = System.Math.Clamp(fits, 320, 460);
                _autoContractsWidth = System.Math.Clamp(free - DetailsColumn.Width.Value, min, 760);
                ContractsColumn.Width = new System.Windows.GridLength(_autoContractsWidth);
            }
        }

        private static bool IsAuto(ColumnDefinition column, double autoWidth) =>
            column.Width.IsAbsolute && System.Math.Abs(column.Width.Value - autoWidth) <= 0.5;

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
