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
            Loaded += OnFirstLoaded;
        }

        /// <summary>
        /// Largura inicial da lista: 700 px mostra todos os filtros em uma linha; em janela menor cede espaço ao mapa
        /// (painel direito 440 + divisores 24 + mapa 480). Depois vale o que o usuário arrastar.
        /// </summary>
        private void OnFirstLoaded(object sender, System.Windows.RoutedEventArgs e)
        {
            Loaded -= OnFirstLoaded;
            double available = ActualWidth - 440 - 24 - 480;
            ContractsColumn.Width = new System.Windows.GridLength(System.Math.Clamp(available, 460, 700));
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
