using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace FlightCareer.UI.Views;

/// <summary>Modal da carreira por cima da tela atual: ao abrir recebe o foco e, ao fechar, devolve ao elemento anterior.</summary>
public partial class CareerView : UserControl
{
    private IInputElement? _previousFocus;

    public CareerView()
    {
        InitializeComponent();
        IsVisibleChanged += CareerView_IsVisibleChanged;
    }

    private void CareerView_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            _previousFocus = Keyboard.FocusedElement;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => CloseButton.Focus());
        }
        else
        {
            _previousFocus?.Focus();
            _previousFocus = null;
        }
    }
}
