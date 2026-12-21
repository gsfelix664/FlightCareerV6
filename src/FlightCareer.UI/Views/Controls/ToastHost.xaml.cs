using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FlightCareer.UI.Views.Controls;

/// <summary>Pilha de avisos discretos (<see cref="AppToast"/>) no canto inferior direito da janela.</summary>
public partial class ToastHost : UserControl
{
    private bool _registered;

    public ToastHost()
    {
        InitializeComponent();
        Loaded += (_, _) => Register(true);
        Unloaded += (_, _) => Register(false);
    }

    private void Register(bool loaded)
    {
        if (_registered == loaded) return;
        _registered = loaded;
        AppToast.HostCount += loaded ? 1 : -1;
    }

    private void Toast_MouseEnter(object sender, MouseEventArgs e) => ((sender as FrameworkElement)?.DataContext as ToastItem)?.Pause();

    private void Toast_MouseLeave(object sender, MouseEventArgs e)
    {
        // Fechado pelo X: o item já saiu da lista e o relógio não pode voltar
        if ((sender as FrameworkElement)?.DataContext is ToastItem item && AppToast.Items.Contains(item)) item.Resume();
    }
}
